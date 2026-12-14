import { common } from '@kit.AbilityKit';
import { formBindingData, formProvider } from '@kit.FormKit';
import { hilog } from '@kit.PerformanceAnalysisKit';
import {
  buildCardViewData,
  CardViewData,
  formatClock,
  formatClockWithSeconds,
  ParsedLink,
  parsePairingLink,
  StoredRecord
} from './Protocol';
import { describeRelayError, fetchFromRelay } from './RelayClient';
import {
  clearCachedRecord,
  clearPairingSecret,
  loadCachedRecord,
  loadFormIds,
  loadPairingSecret,
  saveCachedRecord,
  saveFormIds,
  savePairingSecret
} from './VaultStore';

const LOG_DOMAIN = 0x0000;
const LOG_TAG = 'QuotaRingsSync';

export const SYNC_INTERVAL_MS = 5 * 60 * 1000;
export const SYNC_COALESCE_MS = 30 * 1000;

export class SyncResult {
  record: StoredRecord | null;
  message: string;
  ok: boolean;

  constructor(record: StoredRecord | null, message: string, ok: boolean) {
    this.record = record;
    this.message = message;
    this.ok = ok;
  }
}

class CardBindingPayload {
  cardJson: string;

  constructor(cardJson: string) {
    this.cardJson = cardJson;
  }
}

let inFlight: Promise<SyncResult> | null = null;

export function createCardBindingData(record: StoredRecord | null): formBindingData.FormBindingData {
  const nowSec = Math.floor(Date.now() / 1000);
  const viewData: CardViewData = buildCardViewData(record, nowSec);
  const payload = new CardBindingPayload(JSON.stringify(viewData));
  return formBindingData.createFormBindingData(payload);
}

export async function updateAllForms(context: common.Context, record: StoredRecord | null): Promise<void> {
  const ids = loadFormIds(context);
  if (ids.length === 0) {
    return;
  }
  const binding = createCardBindingData(record);
  const remaining: string[] = [];
  for (let i = 0; i < ids.length; i++) {
    const id = ids[i];
    try {
      await formProvider.updateForm(id, binding);
      remaining.push(id);
    } catch (err) {
      hilog.warn(LOG_DOMAIN, LOG_TAG, '刷新卡片 %{public}s 失败: %{public}s', id, JSON.stringify(err));
      // 仅当系统明确提示卡片 ID 不存在 (16501001) 时移除，否则保留
      const text = JSON.stringify(err);
      if (text.indexOf('16501001') < 0) {
        remaining.push(id);
      }
    }
  }
  if (remaining.length !== ids.length) {
    saveFormIds(context, remaining);
  }
}

export async function scheduleNextCardRefresh(formId: string): Promise<void> {
  try {
    await formProvider.setFormNextRefreshTime(formId, 5);
  } catch (err) {
    // 鸿蒙每日刷新配额受限或系统调度限制时静默忽略，依赖 30 分钟保底周期与轻触即时刷新
    hilog.info(LOG_DOMAIN, LOG_TAG, '申请 5 分钟卡片刷新受限: %{public}s', JSON.stringify(err));
  }
}

export async function loadCurrentState(context: common.Context): Promise<StoredRecord | null> {
  const pairing = await loadPairingSecret();
  if (pairing === null) {
    return null;
  }
  return loadCachedRecord(context, parsePairingLink(pairing));
}

function isDue(record: StoredRecord, nowMs: number, minAgeMs: number): boolean {
  const age = nowMs - record.pollStartedMs;
  return age < 0 || age >= minAgeMs;
}

export async function syncWithRelay(
  context: common.Context,
  incoming: ParsedLink | null,
  minAgeMs: number
): Promise<SyncResult> {
  if (inFlight !== null && incoming === null) {
    return await inFlight;
  }
  const task = performSync(context, incoming, minAgeMs);
  if (incoming === null) {
    inFlight = task;
  }
  try {
    return await task;
  } finally {
    if (inFlight === task) {
      inFlight = null;
    }
  }
}

async function performSync(
  context: common.Context,
  incoming: ParsedLink | null,
  minAgeMs: number
): Promise<SyncResult> {
  const nowMs = Date.now();
  let saved: StoredRecord | null = null;
  let existingPairing: string | null = null;

  try {
    existingPairing = await loadPairingSecret();
    if (existingPairing !== null) {
      saved = loadCachedRecord(context, parsePairingLink(existingPairing));
    }

    if (incoming === null) {
      if (existingPairing === null) {
        return new SyncResult(null, '', false);
      }
      if (saved !== null && !isDue(saved, nowMs, minAgeMs)) {
        await updateAllForms(context, saved);
        return new SyncResult(saved, '', true);
      }
    }

    const link = incoming !== null ? incoming : parsePairingLink(existingPairing as string);
    const prevSent = saved !== null && existingPairing === link.pairing ? saved.snapshot.sent : 0;
    const nextRecord = await fetchFromRelay(link, prevSent);
    const snapshot = nextRecord.snapshot;
    nextRecord.pollStartedMs = nowMs;

    if (incoming !== null) {
      await savePairingSecret(link.pairing);
    } else {
      const latestPairing = await loadPairingSecret();
      if (latestPairing !== link.pairing) {
        return new SyncResult(null, '配对已变更', false);
      }
    }

    saveCachedRecord(context, nextRecord);
    await updateAllForms(context, nextRecord);
    const checked = formatClockWithSeconds(nowMs);
    const sentClock = formatClock(snapshot.sent, false);
    const msg = incoming !== null
      ? '已成功连接这台电脑（' + checked + '）'
      : (prevSent > 0 && snapshot.sent === prevSent
        ? '已是最新 · ' + checked + ' 检查（电脑发送于 ' + sentClock + '）'
        : '已更新四环读数 · ' + checked + '（电脑发送于 ' + sentClock + '）');
    return new SyncResult(nextRecord, msg, true);
  } catch (err) {
    if (saved !== null && incoming === null) {
      const offlineRecord = new StoredRecord(saved.message, nowMs, true, saved.snapshot);
      try {
        if (await loadPairingSecret() !== existingPairing) {
          return new SyncResult(null, '配对已变更', false);
        }
        saveCachedRecord(context, offlineRecord);
        saved = offlineRecord;
        await updateAllForms(context, offlineRecord);
      } catch (saveErr) {
        hilog.warn(LOG_DOMAIN, LOG_TAG, '写入离线状态失败: %{public}s', JSON.stringify(saveErr));
      }
    }
    const message = describeRelayError(err as Object, incoming !== null);
    return new SyncResult(saved, message, false);
  }
}

export async function disconnectPairing(context: common.Context): Promise<SyncResult> {
  try {
    await clearPairingSecret();
  } catch (_err) {
    throw new Error('未能断开，请重试');
  }
  let cleared = true;
  try {
    clearCachedRecord(context);
  } catch (_err) {
    cleared = false;
  }
  await updateAllForms(context, null);
  if (!cleared) {
    return new SyncResult(null, '已断开，密文缓存清理失败', false);
  }
  return new SyncResult(null, '已断开连接并清除本机读数', true);
}
