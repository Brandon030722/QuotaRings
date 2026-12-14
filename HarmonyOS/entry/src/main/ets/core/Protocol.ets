import { openCombined } from './ChaCha20Poly1305';

const LINK_PREFIX = 'scriptable:///run/QuotaRingsGo?link=';
const PAIR_PATTERN = /^([0-9a-f]{32})\.([0-9a-f]{64})(?:\.([0-9a-f]{32}))?$/;
const MESSAGE_PATTERN = /^qrg1\.[A-Za-z0-9+/]{38,3990}={0,2}$/;
const ALLOWED_ICONS: string[] = [
  'codex',
  'gemini',
  'partner',
  'claude',
  'gateway',
  'deepseek',
  'openRouter'
];
const BASE64_CHARS = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';

export class ParsedLink {
  channel: string;
  key: Uint8Array;
  pairing: string;
  challenge: string | null;

  constructor(channel: string, key: Uint8Array, pairing: string, challenge: string | null) {
    this.channel = channel;
    this.key = key;
    this.pairing = pairing;
    this.challenge = challenge;
  }

  topic(): string {
    return 'qrg_' + this.channel;
  }

  joinTopic(): string {
    return 'qrg_join_' + this.channel;
  }
}

export class RingReading {
  icon: string;
  level: number | null;
  time: number | null;
  reset: number | null;
  amount: number | null;
  unit: string | null;

  constructor(
    icon: string,
    level: number | null,
    time: number | null,
    reset: number | null,
    amount: number | null,
    unit: string | null
  ) {
    this.icon = icon;
    this.level = level;
    this.time = time;
    this.reset = reset;
    this.amount = amount;
    this.unit = unit;
  }
}

export class QuotaSnapshot {
  version: number;
  sent: number;
  rings: RingReading[];

  constructor(version: number, sent: number, rings: RingReading[]) {
    this.version = version;
    this.sent = sent;
    this.rings = rings;
  }
}

// Keep the authenticated ciphertext for offline use. The pairing never belongs in a card record.
export class StoredRecord {
  message: string;
  pollStartedMs: number;
  offline: boolean;
  snapshot: QuotaSnapshot;

  constructor(message: string, pollStartedMs: number, offline: boolean, snapshot: QuotaSnapshot) {
    this.message = message;
    this.pollStartedMs = pollStartedMs;
    this.offline = offline;
    this.snapshot = snapshot;
  }
}

class SealedCache {
  message: string;
  pollStartedMs: number;
  offline: boolean;

  constructor(record: StoredRecord) {
    this.message = record.message;
    this.pollStartedMs = record.pollStartedMs;
    this.offline = record.offline;
  }
}

export class CardRingItem {
  icon: string;
  sourceLabel: string;
  valueText: string;
  percent: number;
  color: string;
  stale: boolean;
  hasReading: boolean;
  timeText: string;
  resetText: string;

  constructor(
    icon: string,
    sourceLabel: string,
    valueText: string,
    percent: number,
    color: string,
    stale: boolean,
    hasReading: boolean,
    timeText: string,
    resetText: string
  ) {
    this.icon = icon;
    this.sourceLabel = sourceLabel;
    this.valueText = valueText;
    this.percent = percent;
    this.color = color;
    this.stale = stale;
    this.hasReading = hasReading;
    this.timeText = timeText;
    this.resetText = resetText;
  }
}

export class CardViewData {
  linked: boolean;
  offline: boolean;
  statusText: string;
  rings: CardRingItem[];

  constructor(linked: boolean, offline: boolean, statusText: string, rings: CardRingItem[]) {
    this.linked = linked;
    this.offline = offline;
    this.statusText = statusText;
    this.rings = rings;
  }
}

export function hexToBytes(hex: string): Uint8Array {
  const len = hex.length / 2;
  const out = new Uint8Array(len);
  for (let i = 0; i < len; i++) {
    out[i] = parseInt(hex.slice(i * 2, i * 2 + 2), 16);
  }
  return out;
}

export function base64Decode(b64: string): Uint8Array {
  const clean = b64.replace(/=+$/, '');
  if (b64.length % 4 !== 0) {
    throw new Error('Base64 长度无效');
  }
  const pad = b64.endsWith('==') ? 2 : b64.endsWith('=') ? 1 : 0;
  const outLen = Math.floor((b64.length * 3) / 4) - pad;
  const out = new Uint8Array(outLen);
  let outPos = 0;

  for (let i = 0; i < clean.length; i += 4) {
    const c0 = BASE64_CHARS.indexOf(clean.charAt(i));
    const c1 = BASE64_CHARS.indexOf(clean.charAt(i + 1));
    const c2 = i + 2 < clean.length ? BASE64_CHARS.indexOf(clean.charAt(i + 2)) : 0;
    const c3 = i + 3 < clean.length ? BASE64_CHARS.indexOf(clean.charAt(i + 3)) : 0;
    if (c0 < 0 || c1 < 0 || c2 < 0 || c3 < 0) {
      throw new Error('Base64 包含非法字符');
    }
    const triple = (c0 << 18) | (c1 << 12) | (c2 << 6) | c3;
    if (outPos < outLen) out[outPos++] = (triple >> 16) & 0xff;
    if (outPos < outLen) out[outPos++] = (triple >> 8) & 0xff;
    if (outPos < outLen) out[outPos++] = triple & 0xff;
  }
  return out;
}

export function base64Encode(bytes: Uint8Array): string {
  let out = '';
  for (let i = 0; i < bytes.length; i += 3) {
    const b0 = bytes[i];
    const has1 = i + 1 < bytes.length;
    const has2 = i + 2 < bytes.length;
    const b1 = has1 ? bytes[i + 1] : 0;
    const b2 = has2 ? bytes[i + 2] : 0;
    const triple = (b0 << 16) | (b1 << 8) | b2;
    out += BASE64_CHARS.charAt((triple >> 18) & 0x3f);
    out += BASE64_CHARS.charAt((triple >> 12) & 0x3f);
    out += has1 ? BASE64_CHARS.charAt((triple >> 6) & 0x3f) : '=';
    out += has2 ? BASE64_CHARS.charAt(triple & 0x3f) : '=';
  }
  return out;
}

export function utf8Decode(bytes: Uint8Array): string {
  let out = '';
  let i = 0;
  while (i < bytes.length) {
    const b0 = bytes[i++];
    if (b0 < 0x80) {
      out += String.fromCharCode(b0);
    } else if ((b0 & 0xe0) === 0xc0 && i < bytes.length) {
      const b1 = bytes[i++] & 0x3f;
      out += String.fromCharCode(((b0 & 0x1f) << 6) | b1);
    } else if ((b0 & 0xf0) === 0xe0 && i + 1 < bytes.length) {
      const b1 = bytes[i++] & 0x3f;
      const b2 = bytes[i++] & 0x3f;
      out += String.fromCharCode(((b0 & 0x0f) << 12) | (b1 << 6) | b2);
    } else if ((b0 & 0xf8) === 0xf0 && i + 2 < bytes.length) {
      const b1 = bytes[i++] & 0x3f;
      const b2 = bytes[i++] & 0x3f;
      const b3 = bytes[i++] & 0x3f;
      let cp = ((b0 & 0x07) << 18) | (b1 << 12) | (b2 << 6) | b3;
      cp -= 0x10000;
      out += String.fromCharCode(0xd800 + (cp >> 10), 0xdc00 + (cp & 0x3ff));
    } else {
      throw new Error('UTF-8 编码无效');
    }
  }
  return out;
}

export function utf8Encode(text: string): Uint8Array {
  const bytes: number[] = [];
  for (let i = 0; i < text.length; i++) {
    let cp = text.charCodeAt(i);
    if (cp >= 0xd800 && cp <= 0xdbff && i + 1 < text.length) {
      const low = text.charCodeAt(++i);
      cp = 0x10000 + ((cp - 0xd800) << 10) + (low - 0xdc00);
    }
    if (cp < 0x80) {
      bytes.push(cp);
    } else if (cp < 0x800) {
      bytes.push(0xc0 | (cp >> 6), 0x80 | (cp & 0x3f));
    } else if (cp < 0x10000) {
      bytes.push(0xe0 | (cp >> 12), 0x80 | ((cp >> 6) & 0x3f), 0x80 | (cp & 0x3f));
    } else {
      bytes.push(
        0xf0 | (cp >> 18),
        0x80 | ((cp >> 12) & 0x3f),
        0x80 | ((cp >> 6) & 0x3f),
        0x80 | (cp & 0x3f)
      );
    }
  }
  return new Uint8Array(bytes);
}

export function parsePairingLink(rawInput: string): ParsedLink {
  let text = rawInput.trim();
  if (text.startsWith(LINK_PREFIX)) {
    text = text.slice(LINK_PREFIX.length);
  }
  const match = PAIR_PATTERN.exec(text);
  if (match === null) {
    throw new Error('无法识别配对链接');
  }
  const channel = match[1];
  const hexKey = match[2];
  const challenge = match.length > 3 && match[3] !== undefined && match[3].length > 0 ? match[3] : null;
  const pairing = channel + '.' + hexKey;
  return new ParsedLink(channel, hexToBytes(hexKey), pairing, challenge);
}

function toObjectMap(raw: Object | null): Map<string, Object> | null {
  if (raw === null || typeof raw !== 'object' || Array.isArray(raw)) {
    return null;
  }
  const map = new Map<string, Object>();
  const rec: Record<string, Object> = raw as Record<string, Object>;
  const keys: string[] = Object.keys(rec);
  for (let i = 0; i < keys.length; i++) {
    const k: string = keys[i];
    map.set(k, rec[k]);
  }
  return map;
}

function readString(map: Map<string, Object>, key: string): string | null {
  const val = map.get(key);
  return typeof val === 'string' ? val : null;
}

function readNumber(map: Map<string, Object>, key: string): number | null {
  const val = map.get(key);
  return typeof val === 'number' && Number.isFinite(val) ? val : null;
}

function readInt(map: Map<string, Object>, key: string): number | null {
  const val = map.get(key);
  return typeof val === 'number' && Number.isSafeInteger(val) ? val : null;
}

export function parseSnapshotObject(rawObj: Object, previousSent: number, nowSec: number, checkTimeWindow: boolean): QuotaSnapshot {
  const map = toObjectMap(rawObj);
  if (map === null) {
    throw new Error('快照对象无效');
  }
  const version = readInt(map, 'version');
  const sent = readInt(map, 'sent');
  const rawRings = map.get('rings');

  if (version !== 1 || sent === null || sent <= 0 || !Array.isArray(rawRings) || rawRings.length !== 4) {
    throw new Error('快照头信息无效');
  }
  if (checkTimeWindow && (sent < previousSent || sent > nowSec + 300)) {
    throw new Error('快照时间戳已过期或超前');
  }

  const rings: RingReading[] = [];
  let hasAnyReading = false;
  for (let i = 0; i < 4; i++) {
    const ringMap = toObjectMap(rawRings[i] as Object);
    if (ringMap === null) {
      throw new Error('环条目无效');
    }
    const icon = readString(ringMap, 'icon');
    if (icon === null || ALLOWED_ICONS.indexOf(icon) < 0) {
      throw new Error('不支持的图标标识');
    }
    const level = readNumber(ringMap, 'level');
    const time = readInt(ringMap, 'time');
    const reset = readInt(ringMap, 'reset');
    const amount = readNumber(ringMap, 'amount');
    const unit = readString(ringMap, 'unit');

    if (ringMap.has('level')) {
      if (level === null || level < 0 || level > 1 || time === null || time < 1) {
        throw new Error('额度读数或时间戳无效');
      }
      hasAnyReading = true;
    }
    if (ringMap.has('amount')) {
      if (amount === null || (unit !== 'USD' && unit !== 'CNY')) {
        throw new Error('余额数值或币种无效');
      }
    }
    rings.push(new RingReading(icon, level, time, reset, amount, unit));
  }

  if (!hasAnyReading) {
    throw new Error('没有任何有效圆环读数');
  }

  return new QuotaSnapshot(version, sent, rings);
}

export function decryptEnvelope(
  rawBody: string,
  link: ParsedLink,
  previousSent: number,
  nowSec: number
): QuotaSnapshot {
  return openRecord(rawBody, link, previousSent, nowSec).snapshot;
}

export function openRecord(
  rawBody: string,
  link: ParsedLink,
  previousSent: number,
  nowSec: number
): StoredRecord {
  if (rawBody.length > 8192) {
    throw new Error('信封体积超限');
  }
  const trimmed = rawBody.trim();
  if (trimmed.length === 0) {
    throw new Error('missing');
  }

  const parsed = JSON.parse(trimmed) as Object;
  const envelope = toObjectMap(parsed);
  if (envelope === null) {
    throw new Error('信封格式无效');
  }
  if (readString(envelope, 'event') !== 'message' || readString(envelope, 'topic') !== link.topic()) {
    throw new Error('信封主题不匹配');
  }
  const message = readString(envelope, 'message');
  if (message === null || message.length > 4000 || !MESSAGE_PATTERN.test(message)) {
    throw new Error('密文负载格式无效');
  }

  return new StoredRecord(message, nowSec * 1000, false, openMessage(message, link, previousSent, nowSec));
}

function openMessage(message: string, link: ParsedLink, previousSent: number, nowSec: number): QuotaSnapshot {
  const combined = base64Decode(message.slice(5));
  const plainBytes = openCombined(link.key, combined);
  const plainJson = JSON.parse(utf8Decode(plainBytes)) as Object;
  return parseSnapshotObject(plainJson, previousSent, nowSec, true);
}

export function parseJoinConfirmation(rawBody: string, link: ParsedLink, challenge: string): boolean {
  if (rawBody.length > 8192) {
    return false;
  }
  const trimmed = rawBody.trim();
  if (trimmed.length === 0) {
    return false;
  }
  const parsed = JSON.parse(trimmed) as Object;
  const envelope = toObjectMap(parsed);
  if (envelope === null) {
    return false;
  }
  return (
    readString(envelope, 'event') === 'message' &&
    readString(envelope, 'topic') === link.joinTopic() &&
    readString(envelope, 'message') === 'join1.' + challenge
  );
}

export function serializeRecord(record: StoredRecord): string {
  if (!MESSAGE_PATTERN.test(record.message)) {
    throw new Error('缓存密文无效');
  }
  return JSON.stringify(new SealedCache(record));
}

export function deserializeRecord(rawJson: string, link: ParsedLink): StoredRecord {
  const map = toObjectMap(JSON.parse(rawJson) as Object);
  if (map === null || map.size !== 3) {
    throw new Error('缓存格式无效');
  }
  const message = readString(map, 'message');
  const pollStartedMs = readInt(map, 'pollStartedMs');
  const offlineVal = map.get('offline');
  if (message === null || message.length > 4000 || !MESSAGE_PATTERN.test(message) ||
    pollStartedMs === null || typeof offlineVal !== 'boolean') {
    throw new Error('缓存字段缺失');
  }
  const snapshot = openMessage(message, link, 0, Math.floor(Date.now() / 1000));
  return new StoredRecord(message, pollStartedMs, offlineVal, snapshot);
}

export function sourceDisplayName(icon: string): string {
  switch (icon) {
    case 'codex':
      return 'Codex';
    case 'gemini':
      return 'Antigravity · Gemini';
    case 'partner':
      return 'Antigravity · Claude';
    case 'claude':
      return 'Claude Code';
    case 'deepseek':
      return 'DeepSeek';
    case 'openRouter':
      return 'OpenRouter';
    default:
      return 'API 网关';
  }
}

function pad2(n: number): string {
  return n < 10 ? '0' + n.toString() : n.toString();
}

export function formatClock(epochSeconds: number, withDate: boolean): string {
  const d = new Date(epochSeconds * 1000);
  const timePart = pad2(d.getHours()) + ':' + pad2(d.getMinutes());
  if (!withDate) {
    return timePart;
  }
  return pad2(d.getMonth() + 1) + '-' + pad2(d.getDate()) + ' ' + timePart;
}

/**
 * 格式化带秒数的本地时间（HH:mm:ss），用于展示手机端每次主动或自动检查的精确时刻。
 */
export function formatClockWithSeconds(epochMs: number): string {
  const d = new Date(epochMs);
  return pad2(d.getHours()) + ':' + pad2(d.getMinutes()) + ':' + pad2(d.getSeconds());
}

function formatRingValue(ring: RingReading): string {
  if (ring.amount !== null && ring.unit !== null) {
    const symbol = ring.unit === 'CNY' ? '¥' : '$';
    if (Math.abs(ring.amount) >= 10000) {
      return symbol + (ring.amount / 1000).toFixed(1) + 'k';
    }
    return symbol + ring.amount.toFixed(2);
  }
  const level = ring.level !== null ? ring.level : 0;
  if (level > 0.99 && level < 1) {
    return '>99%';
  }
  if (level > 0 && level < 0.01) {
    return '<1%';
  }
  return Math.round(level * 100).toString() + '%';
}

function formatResetHint(reset: number | null, nowSec: number): string {
  if (reset === null) {
    return '';
  }
  const diff = reset - nowSec;
  if (diff <= 0) {
    return '待更新';
  }
  if (diff >= 86400) {
    const days = Math.floor(diff / 86400);
    const hours = Math.floor((diff % 86400) / 3600);
    return days.toString() + '天' + hours.toString() + '时后重置';
  }
  if (diff >= 3600) {
    const hours = Math.floor(diff / 3600);
    const mins = Math.floor((diff % 3600) / 60);
    return hours.toString() + '时' + mins.toString() + '分后重置';
  }
  const mins = Math.max(1, Math.floor(diff / 60));
  return mins.toString() + '分后重置';
}

export function buildCardViewData(record: StoredRecord | null, nowSec: number): CardViewData {
  const items: CardRingItem[] = [];
  if (record === null) {
    for (let i = 0; i < 4; i++) {
      items.push(new CardRingItem('gateway', '未配置', '—', 0, '#40DE70', true, false, '等待连接', ''));
    }
    return new CardViewData(false, false, '打开 Quota Rings 连接电脑', items);
  }

  const snapshot = record.snapshot;
  for (let i = 0; i < 4; i++) {
    const r = snapshot.rings[i];
    if (r.level === null || r.time === null) {
      items.push(new CardRingItem(r.icon, sourceDisplayName(r.icon), '—', 0, '#40DE70', true, false, '等待读数', ''));
      continue;
    }
    const expired = r.reset !== null && r.reset <= nowSec;
    const stale = record.offline || expired || nowSec - r.time > 1200;
    const color = r.level > 0.2 ? '#40DE70' : r.level > 0.1 ? '#FFCC30' : '#FF534B';
    const valueText = expired ? '待更新' : formatRingValue(r);
    const percent = Math.max(0, Math.min(100, r.level * 100));
    items.push(
      new CardRingItem(
        r.icon,
        sourceDisplayName(r.icon),
        valueText,
        percent,
        color,
        stale,
        true,
        formatClock(r.time, true),
        formatResetHint(r.reset, nowSec)
      )
    );
  }

  const when = formatClock(snapshot.sent, nowSec - snapshot.sent > 86400);
  const prefix = record.offline ? '离线缓存' : nowSec - snapshot.sent > 1800 ? '上次同步' : '电脑同步';
  return new CardViewData(true, record.offline, prefix + ' · ' + when, items);
}
