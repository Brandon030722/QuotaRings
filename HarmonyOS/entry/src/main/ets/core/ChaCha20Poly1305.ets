// RFC 8439 ChaCha20-Poly1305 AEAD 纯 ArkTS 实现（兼容 API 12–20+ 全系 HarmonyOS NEXT）

const CHACHA_CONST_0 = 0x61707865;
const CHACHA_CONST_1 = 0x3320646e;
const CHACHA_CONST_2 = 0x79622d32;
const CHACHA_CONST_3 = 0x6b206574;

function load32Le(data: Uint8Array, offset: number): number {
  return (
    (data[offset] |
      (data[offset + 1] << 8) |
      (data[offset + 2] << 16) |
      (data[offset + 3] << 24)) >>> 0
  );
}

function store32Le(data: Uint8Array, offset: number, value: number): void {
  data[offset] = value & 0xff;
  data[offset + 1] = (value >>> 8) & 0xff;
  data[offset + 2] = (value >>> 16) & 0xff;
  data[offset + 3] = (value >>> 24) & 0xff;
}

function rotl32(value: number, bits: number): number {
  return ((value << bits) | (value >>> (32 - bits))) >>> 0;
}

function quarterRound(s: Uint32Array, a: number, b: number, c: number, d: number): void {
  s[a] = (s[a] + s[b]) >>> 0;
  s[d] = rotl32((s[d] ^ s[a]) >>> 0, 16);
  s[c] = (s[c] + s[d]) >>> 0;
  s[b] = rotl32((s[b] ^ s[c]) >>> 0, 12);
  s[a] = (s[a] + s[b]) >>> 0;
  s[d] = rotl32((s[d] ^ s[a]) >>> 0, 8);
  s[c] = (s[c] + s[d]) >>> 0;
  s[b] = rotl32((s[b] ^ s[c]) >>> 0, 7);
}

function chacha20Block(key: Uint8Array, counter: number, nonce: Uint8Array): Uint8Array {
  const initial = new Uint32Array(16);
  initial[0] = CHACHA_CONST_0;
  initial[1] = CHACHA_CONST_1;
  initial[2] = CHACHA_CONST_2;
  initial[3] = CHACHA_CONST_3;
  for (let i = 0; i < 8; i++) {
    initial[4 + i] = load32Le(key, i * 4);
  }
  initial[12] = counter >>> 0;
  for (let i = 0; i < 3; i++) {
    initial[13 + i] = load32Le(nonce, i * 4);
  }

  const state = new Uint32Array(16);
  for (let i = 0; i < 16; i++) {
    state[i] = initial[i];
  }

  for (let i = 0; i < 10; i++) {
    quarterRound(state, 0, 4, 8, 12);
    quarterRound(state, 1, 5, 9, 13);
    quarterRound(state, 2, 6, 10, 14);
    quarterRound(state, 3, 7, 11, 15);
    quarterRound(state, 0, 5, 10, 15);
    quarterRound(state, 1, 6, 11, 12);
    quarterRound(state, 2, 7, 8, 13);
    quarterRound(state, 3, 4, 9, 14);
  }

  const out = new Uint8Array(64);
  for (let i = 0; i < 16; i++) {
    store32Le(out, i * 4, (state[i] + initial[i]) >>> 0);
  }
  return out;
}

function xorKeystream(
  key: Uint8Array,
  initialCounter: number,
  nonce: Uint8Array,
  input: Uint8Array,
  inputOffset: number,
  length: number
): Uint8Array {
  const output = new Uint8Array(length);
  let counter = initialCounter >>> 0;
  let offset = 0;
  while (offset < length) {
    const block = chacha20Block(key, counter, nonce);
    counter = (counter + 1) >>> 0;
    const chunk = Math.min(64, length - offset);
    for (let i = 0; i < chunk; i++) {
      output[offset + i] = input[inputOffset + offset + i] ^ block[i];
    }
    offset += chunk;
  }
  return output;
}

function bytesLeToBigInt(bytes: Uint8Array, offset: number, length: number): bigint {
  let result = BigInt(0);
  for (let i = length - 1; i >= 0; i--) {
    result = (result << BigInt(8)) | BigInt(bytes[offset + i]);
  }
  return result;
}

function poly1305Tag(
  oneTimeKey: Uint8Array,
  aad: Uint8Array,
  ciphertext: Uint8Array,
  cipherOffset: number,
  cipherLength: number
): Uint8Array {
  const rBytes = new Uint8Array(16);
  for (let i = 0; i < 16; i++) {
    rBytes[i] = oneTimeKey[i];
  }
  rBytes[3] &= 15;
  rBytes[7] &= 15;
  rBytes[11] &= 15;
  rBytes[15] &= 15;
  rBytes[4] &= 252;
  rBytes[8] &= 252;
  rBytes[12] &= 252;

  const r = bytesLeToBigInt(rBytes, 0, 16);
  const s = bytesLeToBigInt(oneTimeKey, 16, 16);
  const p = (BigInt(1) << BigInt(130)) - BigInt(5);

  const aadPad = (16 - (aad.length % 16)) % 16;
  const cipherPad = (16 - (cipherLength % 16)) % 16;
  const macInputLen = aad.length + aadPad + cipherLength + cipherPad + 16;
  const macData = new Uint8Array(macInputLen);

  let pos = 0;
  for (let i = 0; i < aad.length; i++) {
    macData[pos + i] = aad[i];
  }
  pos += aad.length + aadPad;

  for (let i = 0; i < cipherLength; i++) {
    macData[pos + i] = ciphertext[cipherOffset + i];
  }
  pos += cipherLength + cipherPad;

  store32Le(macData, pos, aad.length >>> 0);
  store32Le(macData, pos + 4, Math.floor(aad.length / 0x100000000) >>> 0);
  store32Le(macData, pos + 8, cipherLength >>> 0);
  store32Le(macData, pos + 12, Math.floor(cipherLength / 0x100000000) >>> 0);

  let acc = BigInt(0);
  const hibit = BigInt(1) << BigInt(128);
  for (let offset = 0; offset < macData.length; offset += 16) {
    const blockVal = bytesLeToBigInt(macData, offset, 16) | hibit;
    acc = ((acc + blockVal) * r) % p;
  }

  acc = acc + s;
  const tag = new Uint8Array(16);
  const maskByte = BigInt(0xff);
  const shift8 = BigInt(8);
  let cur = acc;
  for (let i = 0; i < 16; i++) {
    tag[i] = Number(cur & maskByte);
    cur = cur >> shift8;
  }
  return tag;
}

export function encrypt(
  key: Uint8Array,
  nonce: Uint8Array,
  plaintext: Uint8Array,
  aad?: Uint8Array
): Uint8Array {
  if (key.length !== 32) {
    throw new Error('密钥长度必须为 32 字节');
  }
  if (nonce.length !== 12) {
    throw new Error('Nonce 长度必须为 12 字节');
  }
  const aadBytes = aad !== undefined ? aad : new Uint8Array(0);
  const polyKey = chacha20Block(key, 0, nonce);
  const ciphertext = xorKeystream(key, 1, nonce, plaintext, 0, plaintext.length);
  const tag = poly1305Tag(polyKey, aadBytes, ciphertext, 0, ciphertext.length);

  const result = new Uint8Array(ciphertext.length + 16);
  result.set(ciphertext, 0);
  result.set(tag, ciphertext.length);
  return result;
}

export function decrypt(
  key: Uint8Array,
  nonce: Uint8Array,
  ciphertextAndTag: Uint8Array,
  aad?: Uint8Array
): Uint8Array {
  if (key.length !== 32) {
    throw new Error('密钥长度必须为 32 字节');
  }
  if (nonce.length !== 12) {
    throw new Error('Nonce 长度必须为 12 字节');
  }
  if (ciphertextAndTag.length < 16) {
    throw new Error('密文长度无效');
  }

  const cipherLen = ciphertextAndTag.length - 16;
  const aadBytes = aad !== undefined ? aad : new Uint8Array(0);
  const polyKey = chacha20Block(key, 0, nonce);
  const expectedTag = poly1305Tag(polyKey, aadBytes, ciphertextAndTag, 0, cipherLen);

  let diff = 0;
  for (let i = 0; i < 16; i++) {
    diff |= expectedTag[i] ^ ciphertextAndTag[cipherLen + i];
  }
  if (diff !== 0) {
    throw new Error('认证标签校验失败');
  }

  return xorKeystream(key, 1, nonce, ciphertextAndTag, 0, cipherLen);
}

export function sealCombined(
  key: Uint8Array,
  nonce: Uint8Array,
  plaintext: Uint8Array,
  aad?: Uint8Array
): Uint8Array {
  const body = encrypt(key, nonce, plaintext, aad);
  const combined = new Uint8Array(12 + body.length);
  combined.set(nonce, 0);
  combined.set(body, 12);
  return combined;
}

export function openCombined(key: Uint8Array, combined: Uint8Array, aad?: Uint8Array): Uint8Array {
  if (combined.length < 28) {
    throw new Error('密文封装格式无效');
  }
  const nonce = combined.slice(0, 12);
  const payload = combined.slice(12);
  return decrypt(key, nonce, payload, aad);
}
