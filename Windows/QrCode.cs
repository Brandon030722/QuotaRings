using System;
using System.Collections.Generic;
using System.Text;

namespace QuotaRings
{
    // 精简零依赖 QR 码编码器（UTF-8 Byte 模式 + ECC Level M，支持 Version 1–16，最高 450 字节）
    internal sealed class QrCode
    {
        private const int MinVersion = 1;
        private const int MaxVersion = 16;

        // 纠错等级 M（格式位值 0b00）在 Version 1–16 的每块 ECC 码字数与块数
        private static readonly int[] EccCodewordsPerBlock =
            { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28 };
        private static readonly int[] NumErrorCorrectionBlocks =
            { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10 };

        private readonly bool[,] modules;
        private readonly bool[,] isFunction;

        public int Version { get; }
        public int Size { get; }

        private QrCode(int version, byte[] rawCodewords)
        {
            Version = version;
            Size = version * 4 + 17;
            modules = new bool[Size, Size];
            isFunction = new bool[Size, Size];

            DrawFunctionPatterns();
            byte[] allCodewords = AddEccAndInterleave(rawCodewords);
            DrawCodewords(allCodewords);

            int bestMask = 0;
            long minPenalty = long.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                ApplyMask(mask);
                DrawFormatBits(mask);
                long penalty = GetPenaltyScore();
                if (penalty < minPenalty)
                {
                    bestMask = mask;
                    minPenalty = penalty;
                }
                ApplyMask(mask);
            }

            ApplyMask(bestMask);
            DrawFormatBits(bestMask);
        }

        public bool GetModule(int x, int y)
        {
            return x >= 0 && x < Size && y >= 0 && y < Size && modules[y, x];
        }

        public static QrCode EncodeText(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            byte[] data = Encoding.UTF8.GetBytes(text);

            int version = -1;
            int dataUsedBits = 0;
            for (int v = MinVersion; v <= MaxVersion; v++)
            {
                int ccBits = v <= 9 ? 8 : 16;
                int bits = 4 + ccBits + data.Length * 8;
                int capBits = GetNumDataCodewords(v) * 8;
                if (bits <= capBits)
                {
                    version = v;
                    dataUsedBits = bits;
                    break;
                }
            }
            if (version < 0) throw new ArgumentException("文本过长，超出当前 QR 容量限制", nameof(text));

            int dataCapacityBits = GetNumDataCodewords(version) * 8;
            var bitsList = new List<int>(dataCapacityBits);
            AppendBits(0x4, 4, bitsList); // Byte 模式指示符
            AppendBits(data.Length, version <= 9 ? 8 : 16, bitsList);
            for (int i = 0; i < data.Length; i++) AppendBits(data[i], 8, bitsList);

            // 终止符与字节对齐填充
            AppendBits(0, Math.Min(4, dataCapacityBits - dataUsedBits), bitsList);
            while (bitsList.Count % 8 != 0) bitsList.Add(0);
            for (int padByte = 0xEC; bitsList.Count < dataCapacityBits; padByte ^= 0xEC ^ 0x11)
            {
                AppendBits(padByte, 8, bitsList);
            }

            byte[] codewords = new byte[bitsList.Count / 8];
            for (int i = 0; i < bitsList.Count; i++)
            {
                if (bitsList[i] != 0) codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));
            }
            return new QrCode(version, codewords);
        }

        private static void AppendBits(int value, int length, List<int> list)
        {
            for (int i = length - 1; i >= 0; i--) list.Add((value >> i) & 1);
        }

        private static int GetNumRawDataModules(int ver)
        {
            int result = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int numAlign = ver / 7 + 2;
                result -= (25 * numAlign - 10) * numAlign - 55;
                if (ver >= 7) result -= 36;
            }
            return result;
        }

        private static int GetNumDataCodewords(int ver)
        {
            return GetNumRawDataModules(ver) / 8 - EccCodewordsPerBlock[ver] * NumErrorCorrectionBlocks[ver];
        }

        private int[] GetAlignmentPatternPositions()
        {
            if (Version == 1) return new int[0];
            int numAlign = Version / 7 + 2;
            int step = Version == 32 ? 26 : ((Version * 4 + numAlign * 2 + 1) / (numAlign * 2 - 2)) * 2;
            int[] result = new int[numAlign];
            result[0] = 6;
            for (int i = numAlign - 1, pos = Size - 7; i >= 1; i--, pos -= step) result[i] = pos;
            return result;
        }

        private void SetFunctionModule(int x, int y, bool dark)
        {
            modules[y, x] = dark;
            isFunction[y, x] = true;
        }

        private void DrawFunctionPatterns()
        {
            for (int i = 0; i < Size; i++)
            {
                SetFunctionModule(6, i, i % 2 == 0);
                SetFunctionModule(i, 6, i % 2 == 0);
            }

            DrawFinderPattern(3, 3);
            DrawFinderPattern(Size - 4, 3);
            DrawFinderPattern(3, Size - 4);

            int[] alignPos = GetAlignmentPatternPositions();
            int numAlign = alignPos.Length;
            for (int i = 0; i < numAlign; i++)
            {
                for (int j = 0; j < numAlign; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == numAlign - 1) || (i == numAlign - 1 && j == 0))
                        continue;
                    DrawAlignmentPattern(alignPos[i], alignPos[j]);
                }
            }

            DrawFormatBits(0);
            DrawVersion();
        }

        private void DrawFinderPattern(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    int xx = cx + dx;
                    int yy = cy + dy;
                    if (xx >= 0 && xx < Size && yy >= 0 && yy < Size)
                        SetFunctionModule(xx, yy, dist != 2 && dist != 4);
                }
            }
        }

        private void DrawAlignmentPattern(int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    SetFunctionModule(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            }
        }

        private void DrawFormatBits(int mask)
        {
            // ECC Level M 的格式位前缀为 0
            int data = (0 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) SetFunctionModule(8, i, GetBit(bits, i));
            SetFunctionModule(8, 7, GetBit(bits, 6));
            SetFunctionModule(8, 8, GetBit(bits, 7));
            SetFunctionModule(7, 8, GetBit(bits, 8));
            for (int i = 9; i < 15; i++) SetFunctionModule(14 - i, 8, GetBit(bits, i));

            for (int i = 0; i < 8; i++) SetFunctionModule(Size - 1 - i, 8, GetBit(bits, i));
            for (int i = 8; i < 15; i++) SetFunctionModule(8, Size - 15 + i, GetBit(bits, i));
            SetFunctionModule(8, Size - 8, true); // 固定暗模块
        }

        private void DrawVersion()
        {
            if (Version < 7) return;
            int rem = Version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = (Version << 12) | rem;

            for (int i = 0; i < 18; i++)
            {
                bool bit = GetBit(bits, i);
                int a = Size - 11 + i % 3;
                int b = i / 3;
                SetFunctionModule(a, b, bit);
                SetFunctionModule(b, a, bit);
            }
        }

        private static bool GetBit(int x, int i) => ((x >> i) & 1) != 0;

        private byte[] AddEccAndInterleave(byte[] data)
        {
            int numBlocks = NumErrorCorrectionBlocks[Version];
            int blockEccLen = EccCodewordsPerBlock[Version];
            int rawCodewords = GetNumRawDataModules(Version) / 8;
            int numShortBlocks = numBlocks - rawCodewords % numBlocks;
            int shortBlockLen = rawCodewords / numBlocks;

            byte[][] blocks = new byte[numBlocks][];
            byte[] rsDiv = ReedSolomonComputeDivisor(blockEccLen);
            int k = 0;
            for (int i = 0; i < numBlocks; i++)
            {
                int datLen = shortBlockLen - blockEccLen + (i < numShortBlocks ? 0 : 1);
                byte[] dat = new byte[datLen];
                Array.Copy(data, k, dat, 0, datLen);
                k += datLen;
                byte[] ecc = ReedSolomonComputeRemainder(dat, rsDiv);
                byte[] block = new byte[datLen + blockEccLen];
                Array.Copy(dat, 0, block, 0, datLen);
                Array.Copy(ecc, 0, block, datLen, blockEccLen);
                blocks[i] = block;
            }

            byte[] result = new byte[rawCodewords];
            int idx = 0;
            int maxDataLen = shortBlockLen - blockEccLen + (numShortBlocks < numBlocks ? 1 : 0);
            for (int i = 0; i < maxDataLen; i++)
            {
                for (int j = 0; j < numBlocks; j++)
                {
                    int datLen = blocks[j].Length - blockEccLen;
                    if (i < datLen) result[idx++] = blocks[j][i];
                }
            }
            for (int i = 0; i < blockEccLen; i++)
            {
                for (int j = 0; j < numBlocks; j++)
                {
                    int datLen = blocks[j].Length - blockEccLen;
                    result[idx++] = blocks[j][datLen + i];
                }
            }
            return result;
        }

        private static byte[] ReedSolomonComputeDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < result.Length; j++)
                {
                    result[j] = (byte)ReedSolomonMultiply(result[j], root);
                    if (j + 1 < result.Length) result[j] ^= result[j + 1];
                }
                root = ReedSolomonMultiply(root, 0x02);
            }
            return result;
        }

        private static byte[] ReedSolomonComputeRemainder(byte[] data, byte[] divisor)
        {
            byte[] result = new byte[divisor.Length];
            for (int i = 0; i < data.Length; i++)
            {
                byte factor = (byte)(data[i] ^ result[0]);
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int j = 0; j < divisor.Length; j++)
                {
                    result[j] ^= (byte)ReedSolomonMultiply(divisor[j], factor);
                }
            }
            return result;
        }

        private static int ReedSolomonMultiply(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return z;
        }

        private void DrawCodewords(byte[] data)
        {
            int bitIndex = 0;
            int totalBits = data.Length * 8;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? Size - 1 - vert : vert;
                        if (!isFunction[y, x] && bitIndex < totalBits)
                        {
                            modules[y, x] = ((data[bitIndex >> 3] >> (7 - (bitIndex & 7))) & 1) != 0;
                            bitIndex++;
                        }
                    }
                }
            }
        }

        private void ApplyMask(int mask)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    if (isFunction[y, x]) continue;
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert) modules[y, x] = !modules[y, x];
                }
            }
        }

        private long GetPenaltyScore()
        {
            long result = 0;

            for (int y = 0; y < Size; y++)
            {
                bool runColor = false;
                int runX = 0;
                int[] history = new int[7];
                for (int x = 0; x < Size; x++)
                {
                    if (modules[y, x] == runColor)
                    {
                        runX++;
                        if (runX == 5) result += 3;
                        else if (runX > 5) result++;
                    }
                    else
                    {
                        FinderPenaltyAddHistory(runX, history);
                        if (!runColor) result += FinderPenaltyCountPatterns(history) * 40;
                        runColor = modules[y, x];
                        runX = 1;
                    }
                }
                result += FinderPenaltyTerminateAndCount(runColor, runX, history) * 40;
            }

            for (int x = 0; x < Size; x++)
            {
                bool runColor = false;
                int runY = 0;
                int[] history = new int[7];
                for (int y = 0; y < Size; y++)
                {
                    if (modules[y, x] == runColor)
                    {
                        runY++;
                        if (runY == 5) result += 3;
                        else if (runY > 5) result++;
                    }
                    else
                    {
                        FinderPenaltyAddHistory(runY, history);
                        if (!runColor) result += FinderPenaltyCountPatterns(history) * 40;
                        runColor = modules[y, x];
                        runY = 1;
                    }
                }
                result += FinderPenaltyTerminateAndCount(runColor, runY, history) * 40;
            }

            for (int y = 0; y < Size - 1; y++)
            {
                for (int x = 0; x < Size - 1; x++)
                {
                    bool color = modules[y, x];
                    if (color == modules[y, x + 1] && color == modules[y + 1, x] && color == modules[y + 1, x + 1])
                        result += 3;
                }
            }

            int dark = 0;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    if (modules[y, x]) dark++;
                }
            }
            int total = Size * Size;
            int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            result += Math.Max(0, k) * 10;
            return result;
        }

        private void FinderPenaltyAddHistory(int currentRunLength, int[] history)
        {
            if (history[0] == 0) currentRunLength += Size;
            Array.Copy(history, 0, history, 1, history.Length - 1);
            history[0] = currentRunLength;
        }

        private int FinderPenaltyCountPatterns(int[] h)
        {
            int n = h[1];
            bool core = n > 0 && h[2] == n && h[3] == n * 3 && h[4] == n && h[5] == n;
            return (core && h[0] >= n * 4 && h[6] >= n ? 1 : 0)
                + (core && h[6] >= n * 4 && h[0] >= n ? 1 : 0);
        }

        private int FinderPenaltyTerminateAndCount(bool currentRunColor, int currentRunLength, int[] history)
        {
            if (currentRunColor)
            {
                FinderPenaltyAddHistory(currentRunLength, history);
                currentRunLength = 0;
            }
            currentRunLength += Size;
            FinderPenaltyAddHistory(currentRunLength, history);
            return FinderPenaltyCountPatterns(history);
        }
    }
}
