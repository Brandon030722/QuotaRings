using System;
using System.Security.Cryptography;

namespace QuotaRings
{
    // RFC 8439 ChaCha20-Poly1305 AEAD 纯托管实现（适配 .NET Framework 4.8 零第三方依赖构建）
    internal static class ChaCha20Poly1305
    {
        public const int KeySize = 32;
        public const int NonceSize = 12;
        public const int TagSize = 16;

        public static byte[] SealCombined(byte[] key, byte[] nonce, byte[] plaintext, byte[] aad = null)
        {
            if (key == null || key.Length != KeySize) throw new ArgumentException("密钥长度必须为 32 字节", nameof(key));
            if (nonce == null || nonce.Length != NonceSize) throw new ArgumentException("Nonce 长度必须为 12 字节", nameof(nonce));
            if (plaintext == null) throw new ArgumentNullException(nameof(plaintext));

            byte[] encrypted = Encrypt(key, nonce, plaintext, aad);
            byte[] combined = new byte[NonceSize + encrypted.Length];
            Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
            Buffer.BlockCopy(encrypted, 0, combined, NonceSize, encrypted.Length);
            return combined;
        }

        public static byte[] OpenCombined(byte[] key, byte[] combined, byte[] aad = null)
        {
            if (key == null || key.Length != KeySize) throw new ArgumentException("密钥长度必须为 32 字节", nameof(key));
            if (combined == null || combined.Length < NonceSize + TagSize)
                throw new CryptographicException("密文封装格式无效");

            byte[] nonce = new byte[NonceSize];
            Buffer.BlockCopy(combined, 0, nonce, 0, NonceSize);
            int payloadLength = combined.Length - NonceSize;
            byte[] ciphertextAndTag = new byte[payloadLength];
            Buffer.BlockCopy(combined, NonceSize, ciphertextAndTag, 0, payloadLength);
            return Decrypt(key, nonce, ciphertextAndTag, aad);
        }

        public static byte[] Encrypt(byte[] key, byte[] nonce, byte[] plaintext, byte[] aad = null)
        {
            if (key == null || key.Length != KeySize) throw new ArgumentException("密钥长度必须为 32 字节", nameof(key));
            if (nonce == null || nonce.Length != NonceSize) throw new ArgumentException("Nonce 长度必须为 12 字节", nameof(nonce));
            if (plaintext == null) throw new ArgumentNullException(nameof(plaintext));

            byte[] polyKey = new byte[64];
            ChaCha20Block(key, 0, nonce, polyKey);

            byte[] output = new byte[plaintext.Length + TagSize];
            XorKeystream(key, 1, nonce, plaintext, 0, plaintext.Length, output, 0);

            byte[] tag = ComputeAeadTag(polyKey, aad, output, 0, plaintext.Length);
            Buffer.BlockCopy(tag, 0, output, plaintext.Length, TagSize);
            Array.Clear(polyKey, 0, polyKey.Length);
            return output;
        }

        public static byte[] Decrypt(byte[] key, byte[] nonce, byte[] ciphertextAndTag, byte[] aad = null)
        {
            if (key == null || key.Length != KeySize) throw new ArgumentException("密钥长度必须为 32 字节", nameof(key));
            if (nonce == null || nonce.Length != NonceSize) throw new ArgumentException("Nonce 长度必须为 12 字节", nameof(nonce));
            if (ciphertextAndTag == null || ciphertextAndTag.Length < TagSize)
                throw new CryptographicException("密文长度无效");

            int cipherLength = ciphertextAndTag.Length - TagSize;
            byte[] polyKey = new byte[64];
            ChaCha20Block(key, 0, nonce, polyKey);

            byte[] expectedTag = ComputeAeadTag(polyKey, aad, ciphertextAndTag, 0, cipherLength);
            Array.Clear(polyKey, 0, polyKey.Length);

            int diff = 0;
            for (int i = 0; i < TagSize; i++)
            {
                diff |= expectedTag[i] ^ ciphertextAndTag[cipherLength + i];
            }
            if (diff != 0) throw new CryptographicException("认证标签校验失败");

            byte[] plaintext = new byte[cipherLength];
            XorKeystream(key, 1, nonce, ciphertextAndTag, 0, cipherLength, plaintext, 0);
            return plaintext;
        }

        private static uint Load32Le(byte[] data, int offset)
        {
            return (uint)data[offset]
                | ((uint)data[offset + 1] << 8)
                | ((uint)data[offset + 2] << 16)
                | ((uint)data[offset + 3] << 24);
        }

        private static void Store32Le(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
            data[offset + 2] = (byte)(value >> 16);
            data[offset + 3] = (byte)(value >> 24);
        }

        private static uint Rotl(uint value, int bits)
        {
            return (value << bits) | (value >> (32 - bits));
        }

        private static void QuarterRound(uint[] s, int a, int b, int c, int d)
        {
            s[a] += s[b]; s[d] ^= s[a]; s[d] = Rotl(s[d], 16);
            s[c] += s[d]; s[b] ^= s[c]; s[b] = Rotl(s[b], 12);
            s[a] += s[b]; s[d] ^= s[a]; s[d] = Rotl(s[d], 8);
            s[c] += s[d]; s[b] ^= s[c]; s[b] = Rotl(s[b], 7);
        }

        private static void ChaCha20Block(byte[] key, uint counter, byte[] nonce, byte[] output64)
        {
            uint[] initial = new uint[16];
            initial[0] = 0x61707865;
            initial[1] = 0x3320646e;
            initial[2] = 0x79622d32;
            initial[3] = 0x6b206574;
            for (int i = 0; i < 8; i++) initial[4 + i] = Load32Le(key, i * 4);
            initial[12] = counter;
            for (int i = 0; i < 3; i++) initial[13 + i] = Load32Le(nonce, i * 4);

            uint[] state = new uint[16];
            Array.Copy(initial, state, 16);

            for (int i = 0; i < 10; i++)
            {
                QuarterRound(state, 0, 4, 8, 12);
                QuarterRound(state, 1, 5, 9, 13);
                QuarterRound(state, 2, 6, 10, 14);
                QuarterRound(state, 3, 7, 11, 15);
                QuarterRound(state, 0, 5, 10, 15);
                QuarterRound(state, 1, 6, 11, 12);
                QuarterRound(state, 2, 7, 8, 13);
                QuarterRound(state, 3, 4, 9, 14);
            }

            for (int i = 0; i < 16; i++)
            {
                Store32Le(output64, i * 4, state[i] + initial[i]);
            }
            Array.Clear(state, 0, state.Length);
            Array.Clear(initial, 0, initial.Length);
        }

        private static void XorKeystream(byte[] key, uint initialCounter, byte[] nonce,
            byte[] input, int inputOffset, int length, byte[] output, int outputOffset)
        {
            byte[] block = new byte[64];
            uint counter = initialCounter;
            int offset = 0;
            while (offset < length)
            {
                ChaCha20Block(key, counter++, nonce, block);
                int chunk = Math.Min(64, length - offset);
                for (int i = 0; i < chunk; i++)
                {
                    output[outputOffset + offset + i] = (byte)(input[inputOffset + offset + i] ^ block[i]);
                }
                offset += chunk;
            }
            Array.Clear(block, 0, block.Length);
        }

        private static byte[] ComputeAeadTag(byte[] oneTimeKey64, byte[] aad, byte[] cipher, int cipherOffset, int cipherLength)
        {
            var mac = new Poly1305(oneTimeKey64);
            byte[] zeros = new byte[16];

            if (aad != null && aad.Length > 0)
            {
                mac.Update(aad, 0, aad.Length);
                int rem = aad.Length & 15;
                if (rem != 0) mac.Update(zeros, 0, 16 - rem);
            }

            if (cipherLength > 0)
            {
                mac.Update(cipher, cipherOffset, cipherLength);
                int rem = cipherLength & 15;
                if (rem != 0) mac.Update(zeros, 0, 16 - rem);
            }

            byte[] lengths = new byte[16];
            ulong aadLen = (ulong)(aad == null ? 0 : aad.Length);
            ulong cipherLen = (ulong)cipherLength;
            Store32Le(lengths, 0, (uint)aadLen);
            Store32Le(lengths, 4, (uint)(aadLen >> 32));
            Store32Le(lengths, 8, (uint)cipherLen);
            Store32Le(lengths, 12, (uint)(cipherLen >> 32));
            mac.Update(lengths, 0, 16);

            return mac.Finish();
        }

        // Poly1305-donna-32 实现（使用 26-bit limb，避免大整数分配与侧信道分支）
        private struct Poly1305
        {
            private readonly uint r0, r1, r2, r3, r4;
            private readonly uint s1, s2, s3, s4;
            private readonly uint pad0, pad1, pad2, pad3;
            private uint h0, h1, h2, h3, h4;
            private readonly byte[] buffer;
            private int leftover;

            public Poly1305(byte[] key32)
            {
                r0 = Load32Le(key32, 0) & 0x3ffffffu;
                r1 = (Load32Le(key32, 3) >> 2) & 0x3ffff03u;
                r2 = (Load32Le(key32, 6) >> 4) & 0x3ffc0ffu;
                r3 = (Load32Le(key32, 9) >> 6) & 0x3f03fffu;
                r4 = (Load32Le(key32, 12) >> 8) & 0x00fffffu;

                s1 = r1 * 5;
                s2 = r2 * 5;
                s3 = r3 * 5;
                s4 = r4 * 5;

                pad0 = Load32Le(key32, 16);
                pad1 = Load32Le(key32, 20);
                pad2 = Load32Le(key32, 24);
                pad3 = Load32Le(key32, 28);

                h0 = h1 = h2 = h3 = h4 = 0;
                buffer = new byte[16];
                leftover = 0;
            }

            public void Update(byte[] data, int offset, int count)
            {
                if (leftover > 0)
                {
                    int want = Math.Min(16 - leftover, count);
                    Buffer.BlockCopy(data, offset, buffer, leftover, want);
                    offset += want;
                    count -= want;
                    leftover += want;
                    if (leftover < 16) return;
                    Blocks(buffer, 0, 16, false);
                    leftover = 0;
                }

                if (count >= 16)
                {
                    int full = count & ~15;
                    Blocks(data, offset, full, false);
                    offset += full;
                    count -= full;
                }

                if (count > 0)
                {
                    Buffer.BlockCopy(data, offset, buffer, 0, count);
                    leftover = count;
                }
            }

            public byte[] Finish()
            {
                if (leftover > 0)
                {
                    buffer[leftover] = 1;
                    for (int i = leftover + 1; i < 16; i++) buffer[i] = 0;
                    Blocks(buffer, 0, 16, true);
                }

                uint c;
                c = h1 >> 26; h1 &= 0x3ffffffu; h2 += c;
                c = h2 >> 26; h2 &= 0x3ffffffu; h3 += c;
                c = h3 >> 26; h3 &= 0x3ffffffu; h4 += c;
                c = h4 >> 26; h4 &= 0x3ffffffu; h0 += c * 5;
                c = h0 >> 26; h0 &= 0x3ffffffu; h1 += c;

                uint g0 = h0 + 5; c = g0 >> 26; g0 &= 0x3ffffffu;
                uint g1 = h1 + c; c = g1 >> 26; g1 &= 0x3ffffffu;
                uint g2 = h2 + c; c = g2 >> 26; g2 &= 0x3ffffffu;
                uint g3 = h3 + c; c = g3 >> 26; g3 &= 0x3ffffffu;
                uint g4 = h4 + c - (1u << 26);

                uint mask = (g4 >> 31) - 1u;
                g0 &= mask; g1 &= mask; g2 &= mask; g3 &= mask; g4 &= mask;
                mask = ~mask;
                h0 = (h0 & mask) | g0;
                h1 = (h1 & mask) | g1;
                h2 = (h2 & mask) | g2;
                h3 = (h3 & mask) | g3;
                h4 = (h4 & mask) | g4;

                uint f0 = h0 | (h1 << 26);
                uint f1 = (h1 >> 6) | (h2 << 20);
                uint f2 = (h2 >> 12) | (h3 << 14);
                uint f3 = (h3 >> 18) | (h4 << 8);

                ulong acc = (ulong)f0 + pad0; f0 = (uint)acc;
                acc = (ulong)f1 + pad1 + (acc >> 32); f1 = (uint)acc;
                acc = (ulong)f2 + pad2 + (acc >> 32); f2 = (uint)acc;
                acc = (ulong)f3 + pad3 + (acc >> 32); f3 = (uint)acc;

                byte[] tag = new byte[16];
                Store32Le(tag, 0, f0);
                Store32Le(tag, 4, f1);
                Store32Le(tag, 8, f2);
                Store32Le(tag, 12, f3);
                return tag;
            }

            private void Blocks(byte[] data, int offset, int count, bool finalBlock)
            {
                uint hibit = finalBlock ? 0u : (1u << 24);
                int end = offset + count;
                while (offset < end)
                {
                    h0 += Load32Le(data, offset) & 0x3ffffffu;
                    h1 += (Load32Le(data, offset + 3) >> 2) & 0x3ffffffu;
                    h2 += (Load32Le(data, offset + 6) >> 4) & 0x3ffffffu;
                    h3 += (Load32Le(data, offset + 9) >> 6) & 0x3ffffffu;
                    h4 += (Load32Le(data, offset + 12) >> 8) | hibit;

                    ulong d0 = (ulong)h0 * r0 + (ulong)h1 * s4 + (ulong)h2 * s3 + (ulong)h3 * s2 + (ulong)h4 * s1;
                    ulong d1 = (ulong)h0 * r1 + (ulong)h1 * r0 + (ulong)h2 * s4 + (ulong)h3 * s3 + (ulong)h4 * s2;
                    ulong d2 = (ulong)h0 * r2 + (ulong)h1 * r1 + (ulong)h2 * r0 + (ulong)h3 * s4 + (ulong)h4 * s3;
                    ulong d3 = (ulong)h0 * r3 + (ulong)h1 * r2 + (ulong)h2 * r1 + (ulong)h3 * r0 + (ulong)h4 * s4;
                    ulong d4 = (ulong)h0 * r4 + (ulong)h1 * r3 + (ulong)h2 * r2 + (ulong)h3 * r1 + (ulong)h4 * r0;

                    uint c;
                    c = (uint)(d0 >> 26); h0 = (uint)d0 & 0x3ffffffu; d1 += c;
                    c = (uint)(d1 >> 26); h1 = (uint)d1 & 0x3ffffffu; d2 += c;
                    c = (uint)(d2 >> 26); h2 = (uint)d2 & 0x3ffffffu; d3 += c;
                    c = (uint)(d3 >> 26); h3 = (uint)d3 & 0x3ffffffu; d4 += c;
                    c = (uint)(d4 >> 26); h4 = (uint)d4 & 0x3ffffffu; h0 += c * 5;
                    c = h0 >> 26; h0 &= 0x3ffffffu; h1 += c;

                    offset += 16;
                }
            }
        }
    }
}
