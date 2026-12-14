import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import crypto from 'node:crypto';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import vm from 'node:vm';

function loadArkTsModule(filePath, injectedDeps = {}) {
  const raw = readFileSync(filePath, 'utf8');
  let js = stripTypeScriptTypes(raw, { mode: 'strip' });
  js = js.replace(/import\s+\{([^}]+)\}\s+from/g, (_, names) => 'import {' + names.replace(/\s+/g, ' ') + '} from');
  const exportsObj = {};
  const lines = [];
  for (const line of js.split(/\r?\n/)) {
    const importMatch = line.match(/^\s*import\s+\{([^}]+)\}\s+from\s+['"]([^'"]+)['"]\s*;?\s*$/);
    if (importMatch) {
      const names = importMatch[1];
      const spec = importMatch[2];
      lines.push(`const {${names}} = __require(${JSON.stringify(spec)});`);
      continue;
    }
    if (/^\s*import\s+/.test(line)) {
      continue;
    }
    const cleaned = line
      .replace(/\bexport\s+async\s+function\s+([A-Za-z0-9_]+)/g, 'async function $1')
      .replace(/\bexport\s+function\s+([A-Za-z0-9_]+)/g, 'function $1')
      .replace(/\bexport\s+class\s+([A-Za-z0-9_]+)/g, 'class $1')
      .replace(/\bexport\s+const\s+([A-Za-z0-9_]+)/g, 'const $1');
    lines.push(cleaned);
  }
  const exportedSymbols = [
    ...raw.matchAll(/\bexport\s+(?:async\s+function|function|class|const)\s+([A-Za-z0-9_]+)/g)
  ].map(m => m[1]);
  for (const sym of exportedSymbols) {
    lines.push(`exports.${sym} = ${sym};`);
  }
  const wrapped = `(function(exports, __require) {\n${lines.join('\n')}\n})`;
  const fn = vm.runInNewContext(wrapped, {
    BigInt,
    Uint8Array,
    Uint32Array,
    Math,
    Number,
    String,
    Array,
    Object,
    Map,
    JSON,
    Date,
    Error,
    RegExp,
    parseInt
  });
  fn(exportsObj, spec => {
    if (spec in injectedDeps) return injectedDeps[spec];
    throw new Error(`未提供的测试依赖模块: ${spec}`);
  });
  return exportsObj;
}

const harmonyChaCha = loadArkTsModule('HarmonyOS/entry/src/main/ets/core/ChaCha20Poly1305.ets');
const harmonyProtocol = loadArkTsModule('HarmonyOS/entry/src/main/ets/core/Protocol.ets', {
  './ChaCha20Poly1305': harmonyChaCha
});

// 1. 验证鸿蒙 ChaCha20-Poly1305 与 RFC 8439 官方向量及 Node.js 原生加密完全一致
{
  const key = Buffer.from('808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f', 'hex');
  const nonce = Buffer.from('070000004041424344454647', 'hex');
  const aad = Buffer.from('50515253c0c1c2c3c4c5c6c7', 'hex');
  const plain = Buffer.from(
    "Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.",
    'ascii'
  );
  const expectedCipher =
    'd31a8d34648e60db7b86afbc53ef7ec2a4aded51296e08fea9e2b5a736ee62d63dbea45e8ca9671282fafb69da92728b1a71de0a9e060b2905d6a5b67ecd3b3692ddbd7f2d778b8c9803aee328091b58fab324e4fad675945585808b4831d7bc3ff4def08e4b7a9de576d26586cec64b6116';
  const expectedTag = '1ae10b594f09e26a7e902ecbd0600691';

  const sealed = Buffer.from(harmonyChaCha.encrypt(key, nonce, plain, aad));
  assert.equal(sealed.subarray(0, plain.length).toString('hex'), expectedCipher, '鸿蒙密文必须匹配 RFC 8439');
  assert.equal(sealed.subarray(plain.length).toString('hex'), expectedTag, '鸿蒙认证标签必须匹配 RFC 8439');
  const opened = Buffer.from(harmonyChaCha.decrypt(key, nonce, sealed, aad));
  assert.deepEqual(opened, plain, '鸿蒙解密还原明文');
}

// 2. Windows -> Node.js -> HarmonyOS 加密互通测试
const tempDir = mkdtempSync(join(tmpdir(), 'qr-cross-sync-'));
try {
  const exePath = '.build/QuotaRings-Windows.exe';
  const channel = '0123456789abcdef0123456789abcdef';
  const secretHex = 'a0a1a2a3a4a5a6a7a8a9aaabacadaeafb0b1b2b3b4b5b6b7b8b9babbbcbdbebf';
  const nonceHex = '101112131415161718191a1b';
  const nowSec = Math.floor(Date.now() / 1000);
  const winOutPath = join(tempDir, 'win-fixture.json');

  execFileSync(exePath, ['--relay-fixture', 'encrypt', channel, secretHex, nonceHex, String(nowSec), winOutPath], {
    stdio: 'inherit'
  });
  const fixture = JSON.parse(readFileSync(winOutPath, 'utf8'));
  assert.equal(fixture.topic, `qrg_${channel}`);
  assert.ok(fixture.message.startsWith('qrg1.'));

  // 使用 Node.js 原生 crypto 解密 Windows 生成的报文，验证无多余 null 字段与 openRouter 驼峰
  const winCombined = Buffer.from(fixture.message.slice(5), 'base64');
  const decipher = crypto.createDecipheriv('chacha20-poly1305', Buffer.from(secretHex, 'hex'), winCombined.subarray(0, 12), {
    authTagLength: 16
  });
  decipher.setAuthTag(winCombined.subarray(winCombined.length - 16));
  const nodePlain = Buffer.concat([decipher.update(winCombined.subarray(12, winCombined.length - 16)), decipher.final()]).toString('utf8');
  assert.ok(!nodePlain.includes('null'), 'Windows 快照不能包含 null 键');
  assert.ok(nodePlain.includes('"openRouter"'), 'Windows 快照必须使用 openRouter 驼峰标识');

  // 使用鸿蒙 Protocol.ets 解密 Windows 信封并渲染卡片模型
  const parsedLink = harmonyProtocol.parsePairingLink(`scriptable:///run/QuotaRingsGo?link=${fixture.link}`);
  const harmonySnapshot = harmonyProtocol.decryptEnvelope(JSON.stringify(fixture.envelope), parsedLink, nowSec - 60, nowSec);
  assert.equal(harmonySnapshot.version, 1);
  assert.equal(harmonySnapshot.sent, nowSec);
  assert.equal(harmonySnapshot.rings.length, 4);

  const record = harmonyProtocol.openRecord(JSON.stringify(fixture.envelope), parsedLink, 0, nowSec);
  record.offline = true;
  const cached = harmonyProtocol.serializeRecord(record);
  assert.deepEqual(Object.keys(JSON.parse(cached)).sort(), ['message', 'offline', 'pollStartedMs']);
  assert.equal(JSON.parse(cached).message, fixture.message);
  assert.ok(!cached.includes(secretHex) && !cached.includes(channel) && !cached.includes('openRouter'));
  const otherKey = harmonyProtocol.parsePairingLink(channel + '.' + '1'.repeat(64));
  assert.throws(() => harmonyProtocol.deserializeRecord(cached, otherKey));
  assert.throws(() => harmonyProtocol.deserializeRecord(JSON.stringify({ pairing: parsedLink.pairing }), parsedLink));
  const restored = harmonyProtocol.deserializeRecord(cached, parsedLink);
  assert.equal(restored.offline, true);
  assert.deepEqual(restored.snapshot, harmonySnapshot);
  const cardView = harmonyProtocol.buildCardViewData(
    restored,
    nowSec
  );
  assert.equal(cardView.linked, true);
  assert.equal(cardView.rings[0].valueText, '84%');
  assert.equal(cardView.rings[1].valueText, '96%');
  assert.equal(cardView.rings[2].icon, 'openRouter');
  assert.equal(cardView.rings[2].valueText, '$12.34');
  assert.equal(cardView.rings[3].valueText, '¥56.78');

  // 3. 篡改、防回滚与错主题防御验证（鸿蒙端）
  const tamperedBuf = Buffer.from(fixture.message.slice(5), 'base64');
  tamperedBuf[18] ^= 1;
  const tamperedEnvelope = JSON.stringify({ event: 'message', topic: fixture.topic, message: 'qrg1.' + tamperedBuf.toString('base64') });
  assert.throws(() => harmonyProtocol.decryptEnvelope(tamperedEnvelope, parsedLink, 0, nowSec), '密文 1-bit 篡改必须被鸿蒙端拒绝');

  const wrongTopicEnvelope = JSON.stringify({ event: 'message', topic: 'qrg_' + 'f'.repeat(32), message: fixture.message });
  assert.throws(() => harmonyProtocol.decryptEnvelope(wrongTopicEnvelope, parsedLink, 0, nowSec), '不匹配的频道主题必须被鸿蒙端拒绝');

  assert.throws(
    () => harmonyProtocol.decryptEnvelope(JSON.stringify(fixture.envelope), parsedLink, nowSec + 10, nowSec + 20),
    '旧时间戳回滚重放必须被鸿蒙端拒绝'
  );
  assert.throws(
    () => harmonyProtocol.decryptEnvelope(JSON.stringify(fixture.envelope), parsedLink, 0, nowSec - 301),
    '超前未来时间戳必须被鸿蒙端拒绝'
  );

  // 4. HarmonyOS -> Windows 反向加密解密验证
  const reversePayload = JSON.stringify({
    version: 1,
    sent: nowSec,
    rings: [
      { icon: 'codex', level: 0.72, time: nowSec - 5, reset: nowSec + 7200 },
      { icon: 'claude', level: 0.55, time: nowSec - 5 },
      { icon: 'deepseek', level: 1, time: nowSec - 5, amount: 88.5, unit: 'CNY' },
      { icon: 'gateway' }
    ]
  });
  const reverseNonce = crypto.randomBytes(12);
  const reverseCombined = Buffer.from(harmonyChaCha.sealCombined(Buffer.from(secretHex, 'hex'), reverseNonce, Buffer.from(reversePayload, 'utf8')));
  const reverseEnvelopePath = join(tempDir, 'harmony-envelope.json');
  writeFileSync(
    reverseEnvelopePath,
    JSON.stringify({ event: 'message', topic: `qrg_${channel}`, message: 'qrg1.' + reverseCombined.toString('base64') }),
    'utf8'
  );
  const mixed = harmonyProtocol.openRecord(readFileSync(reverseEnvelopePath, 'utf8'), parsedLink, 0, nowSec);
  const mixedCache = harmonyProtocol.serializeRecord(mixed);
  const recovered = harmonyProtocol.deserializeRecord(mixedCache, parsedLink);
  assert.equal(recovered.snapshot.rings[3].level, null);
  assert.equal(recovered.snapshot.rings[2].amount, 88.5);
  assert.throws(() => harmonyProtocol.deserializeRecord(
    JSON.stringify({ ...JSON.parse(mixedCache), message: JSON.parse(tamperedEnvelope).message }), parsedLink));
  // Exercise production sync control flow offline, including a request that outlives disconnect.
  let current = parsedLink.pairing;
  let saved = recovered;
  let rejectDeletion = true;
  let failRequest;
  let notify;
  const started = new Promise(resolve => { notify = resolve; });
  const service = loadArkTsModule('HarmonyOS/entry/src/main/ets/core/SyncService.ets', {
    '@kit.AbilityKit': {}, '@kit.FormKit': {}, '@kit.PerformanceAnalysisKit': { hilog: { warn() {} } },
    './Protocol': harmonyProtocol,
    './VaultStore': {
      loadPairingSecret: async () => current,
      loadCachedRecord: () => saved,
      saveCachedRecord: (_, item) => { saved = item; },
      loadFormIds: () => [],
      clearPairingSecret: async () => {
        if (rejectDeletion) throw new Error('test storage error');
        current = null;
      },
      clearCachedRecord: () => { saved = null; }
    },
    './RelayClient': {
      describeRelayError: () => 'offline',
      fetchFromRelay: () => new Promise((_, reject) => { failRequest = reject; notify(); })
    }
  });
  await assert.rejects(service.disconnectPairing({}));
  assert.ok(current && saved);
  rejectDeletion = false;
  const pending = service.syncWithRelay({}, null, 0);
  await started;
  assert.equal((await service.disconnectPairing({})).ok, true);
  failRequest(new Error('offline'));
  assert.equal((await pending).record, null);
  assert.equal(saved, null);
  assert.equal(current, null);
  console.log('PASS failed key deletion and late network failure after disconnect');
  console.log('PASS encrypted cache, mixed readings, wrong key, old cache and tamper rejection');
  execFileSync(exePath, ['--relay-fixture', 'decrypt', channel, secretHex, reverseEnvelopePath, String(nowSec)], {
    stdio: 'inherit'
  });

  // 5. Windows 端拒绝篡改后的信封
  const winTamperedPath = join(tempDir, 'win-tampered.json');
  writeFileSync(winTamperedPath, tamperedEnvelope, 'utf8');
  let winRejected = false;
  try {
    execFileSync(exePath, ['--relay-fixture', 'decrypt', channel, secretHex, winTamperedPath, String(nowSec)]);
  } catch {
    winRejected = true;
  }
  assert.ok(winRejected, '篡改信封必须被 Windows 解密器拒绝');

  console.log('跨端同步互通测试全部通过: RFC 8439, Windows <-> HarmonyOS <-> Node.js 加密往返、卡片视图格式化与防篡改校验。');
} finally {
  rmSync(tempDir, { recursive: true, force: true });
}
