import { asset } from '@kit.AssetStoreKit';
import { common } from '@kit.AbilityKit';
import { fileIo } from '@kit.CoreFileKit';
import { hilog } from '@kit.PerformanceAnalysisKit';
import { BusinessError } from '@kit.BasicServicesKit';
import {
  deserializeRecord,
  ParsedLink,
  serializeRecord,
  StoredRecord,
  utf8Decode,
  utf8Encode
} from './Protocol';

const LOG_DOMAIN = 0x0000;
const LOG_TAG = 'QuotaRingsVault';
const ASSET_ALIAS = 'quota-rings.harmony.v1';
const CACHE_FILE = 'rings-cache.json';
const FORM_IDS_FILE = 'form-ids.json';

function cachePath(context: common.Context): string {
  return context.filesDir + '/' + CACHE_FILE;
}

function formsPath(context: common.Context): string {
  return context.filesDir + '/' + FORM_IDS_FILE;
}

function writeTextAtomic(path: string, content: string): void {
  const tmp = path + '.tmp';
  try {
    const file = fileIo.openSync(tmp, fileIo.OpenMode.CREATE | fileIo.OpenMode.TRUNC | fileIo.OpenMode.READ_WRITE);
    try {
      fileIo.writeSync(file.fd, content);
    } finally {
      fileIo.closeSync(file);
    }
    fileIo.renameSync(tmp, path);
  } catch (err) {
    hilog.error(LOG_DOMAIN, LOG_TAG, '原子写入文件失败: %{public}s', JSON.stringify(err));
    throw new Error('写入本机缓存失败');
  }
}

function removeIfExists(path: string): void {
  try {
    if (fileIo.accessSync(path)) {
      fileIo.unlinkSync(path);
    }
  } catch (err) {
    throw new Error('无法清除本机缓存');
  }
}

export async function savePairingSecret(pairing: string): Promise<void> {
  const attr: asset.AssetMap = new Map<asset.Tag, asset.Value>();
  attr.set(asset.Tag.ALIAS, utf8Encode(ASSET_ALIAS));
  attr.set(asset.Tag.SECRET, utf8Encode(pairing));
  attr.set(asset.Tag.ACCESSIBILITY, asset.Accessibility.DEVICE_FIRST_UNLOCKED);
  attr.set(asset.Tag.CONFLICT_RESOLUTION, asset.ConflictResolution.OVERWRITE);
  try {
    await asset.add(attr);
  } catch (err) {
    hilog.error(LOG_DOMAIN, LOG_TAG, '保存 Asset 失败: %{public}s', JSON.stringify(err));
    throw new Error('无法保存安全配对信息');
  }
}

export async function loadPairingSecret(): Promise<string | null> {
  const query: asset.AssetMap = new Map<asset.Tag, asset.Value>();
  query.set(asset.Tag.ALIAS, utf8Encode(ASSET_ALIAS));
  query.set(asset.Tag.RETURN_TYPE, asset.ReturnType.ALL);
  try {
    const items: Array<asset.AssetMap> = await asset.query(query);
    if (items.length === 0) {
      return null;
    }
    const secretVal = items[0].get(asset.Tag.SECRET);
    if (secretVal instanceof Uint8Array) {
      return utf8Decode(secretVal);
    }
    return null;
  } catch (err) {
    const biz = err as BusinessError;
    if (biz.code === 24000002) {
      return null;
    }
    hilog.error(LOG_DOMAIN, LOG_TAG, '读取 Asset 失败: %{public}s', JSON.stringify(err));
    throw new Error('无法读取安全配对信息');
  }
}

export async function clearPairingSecret(): Promise<void> {
  const query: asset.AssetMap = new Map<asset.Tag, asset.Value>();
  query.set(asset.Tag.ALIAS, utf8Encode(ASSET_ALIAS));
  try {
    await asset.remove(query);
  } catch (err) {
    const biz = err as BusinessError;
    if (biz.code !== 24000002) {
      throw new Error('无法清除安全配对信息');
    }
  }
}

export function loadCachedRecord(context: common.Context, link: ParsedLink): StoredRecord | null {
  const path = cachePath(context);
  try {
    if (!fileIo.accessSync(path)) {
      return null;
    }
    const raw = fileIo.readTextSync(path);
    if (raw.indexOf('"pairing"') >= 0) {
      clearCachedRecord(context);
      return null;
    }
    return deserializeRecord(raw, link);
  } catch (err) {
    hilog.warn(LOG_DOMAIN, LOG_TAG, '读取本地缓存失败: %{public}s', JSON.stringify(err));
    return null;
  }
}

export function saveCachedRecord(context: common.Context, record: StoredRecord): void {
  writeTextAtomic(cachePath(context), serializeRecord(record));
}

export function clearCachedRecord(context: common.Context): void {
  removeIfExists(cachePath(context));
  removeIfExists(cachePath(context) + '.tmp');
}

export function loadFormIds(context: common.Context): string[] {
  const path = formsPath(context);
  try {
    if (!fileIo.accessSync(path)) {
      return [];
    }
    const raw = fileIo.readTextSync(path);
    const list = JSON.parse(raw) as Object;
    if (!Array.isArray(list)) {
      return [];
    }
    const out: string[] = [];
    for (let i = 0; i < list.length; i++) {
      if (typeof list[i] === 'string' && list[i].length > 0) {
        out.push(list[i] as string);
      }
    }
    return out;
  } catch (err) {
    return [];
  }
}

export function saveFormIds(context: common.Context, ids: string[]): void {
  writeTextAtomic(formsPath(context), JSON.stringify(ids));
}

export function addFormId(context: common.Context, formId: string): string[] {
  const existing = loadFormIds(context);
  if (existing.indexOf(formId) < 0) {
    existing.push(formId);
    saveFormIds(context, existing);
  }
  return existing;
}

export function removeFormId(context: common.Context, formId: string): void {
  const existing = loadFormIds(context);
  const next: string[] = [];
  for (let i = 0; i < existing.length; i++) {
    if (existing[i] !== formId) {
      next.push(existing[i]);
    }
  }
  saveFormIds(context, next);
}
