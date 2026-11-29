using System;
using System.Collections.Generic;
using System.Text;

namespace XMatrix.Desktop.Services;

/// <summary>
/// A small, dependency-free QR Code encoder (ISO/IEC 18004).
///
/// Scope: QR Code symbols only (no Micro QR), Byte mode with UTF-8 payload,
/// error-correction level selectable (default M), version chosen automatically
/// as the smallest one that fits, mask chosen by the four penalty rules.
///
/// The output is the module matrix WITHOUT the quiet zone; the UI adds the
/// standard 4-module light border when it paints the symbol.
///
/// The structure mirrors the reference algorithm step by step:
///   pick version → build the data bit stream → split into blocks and append
///   Reed–Solomon error codewords → interleave → lay down the function patterns
///   → zig-zag the data bits over the symbol → try all eight masks, score each
///   with the four penalty rules and keep the lowest → write format/version info.
/// The exact penalty arithmetic is kept identical to the well-known reference
/// implementation, so the chosen mask is deterministic and reproducible.
/// </summary>
public static class QrCode
{
    /// <summary>Error-correction levels, ordered L, M, Q, H (also the table order below).</summary>
    public enum Ecc
    {
        L = 0,
        M = 1,
        Q = 2,
        H = 3,
    }

    /// <summary>A finished symbol. <see cref="Modules"/> is [row, column]; true = dark.</summary>
    public sealed class QrMatrix
    {
        public QrMatrix(int version, bool[,] modules)
        {
            Version = version;
            Size = modules.GetLength(0);
            Modules = modules;
        }

        public int Version { get; }

        public int Size { get; }

        public bool[,] Modules { get; }
    }

    /// <summary>Encode <paramref name="text"/> as UTF-8 bytes in Byte mode.</summary>
    /// <exception cref="ArgumentException">The payload does not fit version 40 at this ECC level.</exception>
    public static QrMatrix Encode(string text, Ecc ecc = Ecc.M)
    {
        ArgumentNullException.ThrowIfNull(text);
        byte[] payload = Encoding.UTF8.GetBytes(text);

        int version = ChooseVersion(payload.Length, ecc);
        if (version == 0)
        {
            throw new ArgumentException("内容太长，ECC M 的版本 40 也装不下。", nameof(text));
        }

        byte[] dataCodewords = BuildDataCodewords(payload, version, ecc);
        byte[] allCodewords = AddErrorCorrectionAndInterleave(dataCodewords, version, ecc);
        bool[] messageBits = AppendRemainderBits(allCodewords, version);
        bool[,] modules = BuildMatrix(messageBits, version, ecc);
        return new QrMatrix(version, modules);
    }

    // ------------------------------------------------------------------
    // Step 1: version selection
    // ------------------------------------------------------------------

    /// <summary>Number of bits in the character-count indicator for Byte mode.</summary>
    private static int CharCountBits(int version) => version <= 9 ? 8 : 16;

    /// <summary>Total data codewords for a version/level (sum of every block's data part).</summary>
    private static int DataCodewords(int version, Ecc ecc)
    {
        int total = 0;
        foreach ((int blocks, _, int data) in EccGroups[(int)ecc][version])
        {
            total += blocks * data;
        }
        return total;
    }

    /// <summary>Smallest version whose data capacity holds the payload (0 = none).</summary>
    private static int ChooseVersion(int payloadBytes, Ecc ecc)
    {
        for (int version = 1; version <= 40; version++)
        {
            int capacityBits = DataCodewords(version, ecc) * 8;
            // 4-bit mode indicator + character count + 8 bits per byte.
            int neededBits = 4 + CharCountBits(version) + payloadBytes * 8;
            if (neededBits <= capacityBits)
            {
                return version;
            }
        }
        return 0;
    }

    // ------------------------------------------------------------------
    // Step 2: the data bit stream (mode + count + bytes + terminator + pad)
    // ------------------------------------------------------------------

    private static byte[] BuildDataCodewords(byte[] payload, int version, Ecc ecc)
    {
        int capacityBits = DataCodewords(version, ecc) * 8;
        var bits = new List<bool>(capacityBits + 32);

        AppendBits(bits, 0b0100, 4);                 // Byte-mode indicator
        AppendBits(bits, payload.Length, CharCountBits(version));
        foreach (byte octet in payload)
        {
            AppendBits(bits, octet, 8);
        }

        // Terminator: up to four zero bits, as many as the capacity leaves room for.
        AppendBits(bits, 0, Math.Min(4, capacityBits - bits.Count));
        // Pad with zero bits up to the next codeword (byte) boundary. Note: when
        // the stream is already byte-aligned this still appends a whole zero byte
        // (8 - 0 = 8 bits). This matches the reference implementation's
        // write_padding_bits exactly; reproducing its output bit-for-bit is a
        // requirement here.
        AppendBits(bits, 0, 8 - bits.Count % 8);
        // Fill the rest with the alternating pad codewords 0xEC / 0x11.
        int padCount = capacityBits / 8 - bits.Count / 8;
        for (int i = 0; i < padCount; i++)
        {
            AppendBits(bits, i % 2 == 0 ? 0xEC : 0x11, 8);
        }

        // Take exactly the symbol's data codewords (ignore any overflow bits, as
        // the reference's fixed-width codeword reader does).
        int codewordCount = capacityBits / 8;
        var codewords = new byte[codewordCount];
        for (int i = 0; i < codewordCount * 8; i++)
        {
            if (bits[i])
            {
                codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));
            }
        }
        return codewords;
    }

    /// <summary>Append the low <paramref name="length"/> bits of <paramref name="value"/>, most significant first.</summary>
    private static void AppendBits(List<bool> bits, int value, int length)
    {
        for (int i = length - 1; i >= 0; i--)
        {
            bits.Add(((value >> i) & 1) != 0);
        }
    }

    // ------------------------------------------------------------------
    // Step 3: Reed–Solomon error correction, split into blocks, interleave
    // ------------------------------------------------------------------

    private static byte[] AddErrorCorrectionAndInterleave(byte[] data, int version, Ecc ecc)
    {
        var groups = EccGroups[(int)ecc][version];
        var dataBlocks = new List<byte[]>();
        var errorBlocks = new List<byte[]>();
        int cursor = 0;

        foreach ((int blockCount, int totalPerBlock, int dataPerBlock) in groups)
        {
            int eccPerBlock = totalPerBlock - dataPerBlock;
            byte[] divisor = ReedSolomonDivisor(eccPerBlock);
            for (int b = 0; b < blockCount; b++)
            {
                var block = new byte[dataPerBlock];
                Array.Copy(data, cursor, block, 0, dataPerBlock);
                cursor += dataPerBlock;
                dataBlocks.Add(block);
                errorBlocks.Add(ReedSolomonRemainder(block, divisor));
            }
        }

        // Interleave: all data codewords are read column-wise across blocks, then
        // all error codewords are read the same way. Short blocks simply run out
        // earlier and contribute nothing to the tail columns.
        var result = new List<byte>(data.Length + 32);
        result.AddRange(Interleave(dataBlocks));
        result.AddRange(Interleave(errorBlocks));
        return result.ToArray();
    }

    private static IEnumerable<byte> Interleave(List<byte[]> blocks)
    {
        int longest = 0;
        foreach (byte[] block in blocks)
        {
            longest = Math.Max(longest, block.Length);
        }
        for (int column = 0; column < longest; column++)
        {
            foreach (byte[] block in blocks)
            {
                if (column < block.Length)
                {
                    yield return block[column];
                }
            }
        }
    }

    /// <summary>Generator polynomial of the given degree, as coefficients (highest power first).</summary>
    private static byte[] ReedSolomonDivisor(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1; // Start with the monomial x^0.
        byte root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < result.Length; j++)
            {
                result[j] = (byte)GfMultiply(result[j], root);
                if (j + 1 < result.Length)
                {
                    result[j] ^= result[j + 1];
                }
            }
            root = (byte)GfMultiply(root, 0x02);
        }
        return result;
    }

    /// <summary>Remainder of <paramref name="data"/> divided by the generator polynomial.</summary>
    private static byte[] ReedSolomonRemainder(byte[] data, byte[] divisor)
    {
        var result = new byte[divisor.Length];
        foreach (byte octet in data)
        {
            byte factor = (byte)(octet ^ result[0]);
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (int i = 0; i < result.Length; i++)
            {
                result[i] ^= (byte)GfMultiply(divisor[i], factor);
            }
        }
        return result;
    }

    /// <summary>Multiply two GF(256) elements modulo x^8 + x^4 + x^3 + x^2 + 1 (0x11D).</summary>
    private static int GfMultiply(byte x, byte y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return z & 0xFF;
    }

    /// <summary>The number of remainder bits some versions need to fill the last modules.</summary>
    private static bool[] AppendRemainderBits(byte[] codewords, int version)
    {
        int remainder = version switch
        {
            2 or 3 or 4 or 5 or 6 => 7,
            14 or 15 or 16 or 17 or 18 or 19 or 20 or 28 or 29 or 30 or 31 or 32 or 33 or 34 => 3,
            21 or 22 or 23 or 24 or 25 or 26 or 27 => 4,
            _ => 0,
        };

        var bits = new bool[codewords.Length * 8 + remainder];
        for (int i = 0; i < codewords.Length; i++)
        {
            for (int b = 0; b < 8; b++)
            {
                bits[i * 8 + b] = ((codewords[i] >> (7 - b)) & 1) != 0;
            }
        }
        // The trailing remainder bits are already false (zero).
        return bits;
    }

    // ------------------------------------------------------------------
    // Step 4: build the matrix — function patterns, then data, then mask
    // ------------------------------------------------------------------

    private static bool[,] BuildMatrix(bool[] messageBits, int version, Ecc ecc)
    {
        int size = version * 4 + 17;
        // Matrix cell value: 0 = light, 1 = dark, 2 = "not yet filled" (data region).
        var matrix = new int[size, size];
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++)
            {
                matrix[r, c] = 2;
            }
        }

        ReserveFunctionAreas(matrix, version, size);
        AddTimingPattern(matrix, size);
        AddFinderPatterns(matrix, size);
        AddAlignmentPatterns(matrix, version, size);

        // Snapshot which cells are still "empty" (value 2) right before the data
        // bits go in. Only these are the encoding region, and only these may be
        // XORed by a data mask — the function patterns and the reserved
        // format/version cells must never be masked. (The reference implementation
        // derives the same set from its function-pattern matrix.)
        var dataRegion = new bool[size, size];
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++)
            {
                dataRegion[r, c] = matrix[r, c] == 2;
            }
        }

        AddCodewords(matrix, messageBits, size);

        // Try all eight masks on a copy of the data region and keep the best.
        int bestMask = -1;
        int bestPenalty = int.MaxValue;
        int[,] bestMatrix = matrix;
        for (int mask = 0; mask < 8; mask++)
        {
            int[,] trial = (int[,])matrix.Clone();
            ApplyMask(trial, mask, size, dataRegion);
            int penalty = PenaltyScore(trial, size);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestMask = mask;
                bestMatrix = trial;
            }
        }

        AddFormatInfo(bestMatrix, ecc, bestMask, size);
        AddVersionInfo(bestMatrix, version, size);

        var modules = new bool[size, size];
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++)
            {
                modules[r, c] = bestMatrix[r, c] == 1;
            }
        }
        return modules;
    }

    /// <summary>
    /// Initialise the reserved (non-data) areas to light: the format-information
    /// strip and, from version 7, the two version-information blocks. Timing and
    /// finder patterns are drawn separately afterwards.
    /// </summary>
    private static void ReserveFunctionAreas(int[,] matrix, int version, int size)
    {
        if (version >= 7)
        {
            for (int i = 0; i < 6; i++)
            {
                matrix[i, size - 11] = 0;
                matrix[i, size - 10] = 0;
                matrix[i, size - 9] = 0;
                matrix[size - 11, i] = 0;
                matrix[size - 10, i] = 0;
                matrix[size - 9, i] = 0;
            }
        }

        // The format-information strip runs along column 8 and row 8. The cells
        // covered are rows/cols 0..8 on the top-left side and rows/cols
        // size-8..size-1 on the bottom-left / top-right side (note: exactly nine
        // cells on each arm, including the shared corner, matching the reference
        // implementation's negative-index loop where -0 == 0).
        for (int i = 0; i < 9; i++)
        {
            matrix[i, 8] = 0; // vertical strip, upper-left (rows 0..8)
            matrix[8, i] = 0; // horizontal strip, upper-left (cols 0..8)
        }
        for (int i = 1; i <= 8; i++)
        {
            matrix[size - i, 8] = 0; // vertical strip, lower-left (rows size-1..size-8)
            matrix[8, size - i] = 0; // horizontal strip, upper-right (cols size-1..size-8)
        }
    }

    private static void AddTimingPattern(int[,] matrix, int size)
    {
        bool bit = true;
        for (int i = 8; i < size - 8; i++)
        {
            matrix[i, 6] = bit ? 1 : 0;
            matrix[6, i] = bit ? 1 : 0;
            bit = !bit;
        }
    }

    private static void AddFinderPatterns(int[,] matrix, int size)
    {
        DrawFinder(matrix, 0, 0, size);
        DrawFinder(matrix, 0, size - 7, size);
        DrawFinder(matrix, size - 7, 0, size);
    }

    /// <summary>Draw one 7×7 finder pattern at (top,fleft) plus its one-module light separator.</summary>
    private static void DrawFinder(int[,] matrix, int top, int left, int size)
    {
        for (int dy = -1; dy <= 7; dy++)
        {
            for (int dx = -1; dx <= 7; dx++)
            {
                int r = top + dy;
                int c = left + dx;
                if (r < 0 || r >= size || c < 0 || c >= size)
                {
                    continue;
                }
                bool inFinder = dy >= 0 && dy <= 6 && dx >= 0 && dx <= 6;
                if (!inFinder)
                {
                    matrix[r, c] = 0; // separator ring
                    continue;
                }
                bool dark = dy == 0 || dy == 6 || dx == 0 || dx == 6
                    || (dy >= 2 && dy <= 4 && dx >= 2 && dx <= 4);
                matrix[r, c] = dark ? 1 : 0;
            }
        }
    }

    private static void AddAlignmentPatterns(int[,] matrix, int version, int size)
    {
        int[] positions = AlignmentPositions[version];
        if (positions.Length == 0)
        {
            return;
        }
        int min = positions[0];
        int max = positions[^1];
        foreach (int rowCenter in positions)
        {
            foreach (int colCenter in positions)
            {
                // Skip the three centres that would collide with a finder pattern.
                if ((rowCenter == min && colCenter == min)
                    || (rowCenter == min && colCenter == max)
                    || (rowCenter == max && colCenter == min))
                {
                    continue;
                }
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        bool dark = Math.Max(Math.Abs(dy), Math.Abs(dx)) != 1;
                        matrix[rowCenter + dy, colCenter + dx] = dark ? 1 : 0;
                    }
                }
            }
        }
    }

    /// <summary>Zig-zag the message bits into the remaining "not yet filled" cells.</summary>
    private static void AddCodewords(int[,] matrix, bool[] bits, int size)
    {
        int index = 0;
        // The set of starting columns is fixed up front (size-1, size-3, ... 1).
        // The "skip the timing column" adjustment below must apply only to the
        // current pair, not shift the whole sequence of future columns.
        var startColumns = new List<int>();
        for (int start = size - 1; start >= 1; start -= 2)
        {
            startColumns.Add(start);
        }

        foreach (int candidate in startColumns)
        {
            int right = candidate <= 6 ? candidate - 1 : candidate;
            for (int vertical = 0; vertical < size; vertical++)
            {
                for (int z = 0; z < 2; z++)
                {
                    int col = right - z;
                    bool upward = ((right & 2) == 0) ^ (col < 6);
                    int row = upward ? size - 1 - vertical : vertical;
                    if (matrix[row, col] == 2 && index < bits.Length)
                    {
                        matrix[row, col] = bits[index] ? 1 : 0;
                        index++;
                    }
                }
            }
        }
    }

    private static void ApplyMask(int[,] matrix, int mask, int size, bool[,] dataRegion)
    {
        for (int row = 0; row < size; row++)
        {
            for (int col = 0; col < size; col++)
            {
                if (!dataRegion[row, col])
                {
                    continue; // function pattern / reserved cell: never masked
                }
                if (MaskCondition(mask, row, col))
                {
                    matrix[row, col] ^= 1;
                }
            }
        }
    }

    /// <summary>ISO/IEC 18004 data-mask conditions (row i, column j).</summary>
    private static bool MaskCondition(int mask, int i, int j) => mask switch
    {
        0 => (i + j) % 2 == 0,
        1 => i % 2 == 0,
        2 => j % 3 == 0,
        3 => (i + j) % 3 == 0,
        4 => (i / 2 + j / 3) % 2 == 0,
        5 => i * j % 2 + i * j % 3 == 0,
        6 => (i * j % 2 + i * j % 3) % 2 == 0,
        _ => ((i + j) % 2 + i * j % 3) % 2 == 0,
    };

    // ------------------------------------------------------------------
    // Step 5: the four penalty rules (N1..N4)
    // ------------------------------------------------------------------

    private const int PenaltyN1 = 3;
    private const int PenaltyN2 = 3;
    private const int PenaltyN3 = 40;
    private const int PenaltyN4 = 10;

    private static int PenaltyScore(int[,] matrix, int size)
    {
        int score = 0;
        int darkModules = 0;

        var n3Column = new int[size];
        int[]? lastRow = null;

        for (int i = 0; i < size; i++)
        {
            int rowPrev = -1;
            int colPrev = -1;
            int n1Row = 0;
            int n1Col = 0;

            for (int j = 0; j < size; j++)
            {
                int rowBit = matrix[i, j];
                int colBit = matrix[j, i];
                n3Column[j] = colBit;
                darkModules += rowBit;

                // N1 (runs of five or more same-colour modules), row-wise.
                if (rowBit == rowPrev)
                {
                    n1Row++;
                }
                else
                {
                    if (n1Row >= 5)
                    {
                        score += n1Row - 2;
                    }
                    n1Row = 1;
                }

                // N1, column-wise.
                if (colBit == colPrev)
                {
                    n1Col++;
                }
                else
                {
                    if (n1Col >= 5)
                    {
                        score += n1Col - 2;
                    }
                    n1Col = 1;
                }

                // N2 (2×2 blocks of one colour).
                if (lastRow != null && j > 0
                    && rowBit == rowPrev && rowBit == lastRow[j] && rowBit == lastRow[j - 1])
                {
                    score += PenaltyN2;
                }

                rowPrev = rowBit;
                colPrev = colBit;
            }

            lastRow = new int[size];
            for (int j = 0; j < size; j++)
            {
                lastRow[j] = matrix[i, j];
            }

            // N3 (1:1:3:1:1 finder-like ratio surrounded by light), row and column.
            score += PenaltyN3 * N3Occurrences(matrix, i, true, size);
            score += PenaltyN3 * N3Occurrences(n3Column, 0, false, size);

            if (n1Row >= 5)
            {
                score += n1Row - 2;
            }
            if (n1Col >= 5)
            {
                score += n1Col - 2;
            }
        }

        // N4 (deviation of the dark-module proportion from 50%, in 5% steps).
        int total = size * size;
        int k = Math.Abs(darkModules * 20 - total * 10) / total;
        score += PenaltyN4 * k;
        return score;
    }

    private static readonly int[] N3Pattern = { 1, 0, 1, 1, 1, 0, 1 };

    /// <summary>Count finder-like 1:1:3:1:1 patterns with a 4-module light margin.</summary>
    private static int N3Occurrences(int[,] matrix, int line, bool isRow, int size)
    {
        var sequence = new int[size];
        for (int i = 0; i < size; i++)
        {
            sequence[i] = isRow ? matrix[line, i] : matrix[i, line];
        }
        return N3Occurrences(sequence, 0, false, size);
    }

    private static int N3Occurrences(int[] sequence, int _, bool __, int size)
    {
        int count = 0;
        int from = 0;
        while (true)
        {
            int idx = FindPattern(sequence, N3Pattern, from, size);
            if (idx < 0)
            {
                break;
            }
            int after = idx + 7;
            bool lightBefore = idx == 0 || IsAllLight(sequence, Math.Max(idx - 4, 0), Math.Min(idx, size));
            bool lightAfter = after >= size || IsAllLight(sequence, Math.Max(after, 0), Math.Min(after + 4, size));
            if (lightBefore || lightAfter)
            {
                count++;
                from = after;
            }
            else
            {
                // Not enough light margin: resume looking just past the core.
                from = idx + 4;
            }
        }
        return count;
    }

    private static int FindPattern(int[] sequence, int[] pattern, int from, int size)
    {
        for (int start = from; start + pattern.Length <= size; start++)
        {
            int k = 0;
            while (k < pattern.Length && sequence[start + k] == pattern[k])
            {
                k++;
            }
            if (k == pattern.Length)
            {
                return start;
            }
        }
        return -1;
    }

    private static bool IsAllLight(int[] sequence, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            if (sequence[i] != 0)
            {
                return false;
            }
        }
        return true;
    }

    // ------------------------------------------------------------------
    // Step 6: format information (ECC level + mask) and version information
    // ------------------------------------------------------------------

    private static void AddFormatInfo(int[,] matrix, Ecc ecc, int mask, int size)
    {
        // 2-bit ECC indicator: L=01, M=00, Q=11, H=10.
        int eccBits = ecc switch
        {
            Ecc.L => 0b01,
            Ecc.Q => 0b11,
            Ecc.H => 0b10,
            _ => 0b00,
        };
        int data = (eccBits << 3) | mask;

        // BCH(15,5) with generator 0x537, then XOR with the 0x5412 mask.
        int remainder = data;
        for (int i = 0; i < 10; i++)
        {
            remainder = (remainder << 1) ^ ((remainder >> 9) * 0x537);
        }
        int format = ((data << 10) | remainder) ^ 0x5412;

        int voffset = 0;
        int hoffset = 0;
        for (int i = 0; i < 8; i++)
        {
            int vbit = (format >> i) & 1;
            int hbit = (format >> (14 - i)) & 1;
            if (i == 6)
            {
                voffset += 1;
                hoffset = 1;
            }
            matrix[i + voffset, 8] = vbit;       // vertical strip, upper-left
            matrix[8, i + hoffset] = hbit;       // horizontal strip, upper-left
            matrix[8, size - 1 - i] = vbit;      // horizontal strip, upper-right
            matrix[size - 1 - i, 8] = hbit;      // vertical strip, lower-left
        }
        matrix[size - 8, 8] = 1;                 // always-dark module
    }

    private static void AddVersionInfo(int[,] matrix, int version, int size)
    {
        if (version < 7)
        {
            return;
        }
        int info = VersionInfo[version];
        for (int i = 0; i < 6; i++)
        {
            int bit1 = (info >> (i * 3)) & 1;
            int bit2 = (info >> (i * 3 + 1)) & 1;
            int bit3 = (info >> (i * 3 + 2)) & 1;
            matrix[size - 11, i] = bit1; // lower-left block
            matrix[size - 10, i] = bit2;
            matrix[size - 9, i] = bit3;
            matrix[i, size - 11] = bit1; // upper-right block
            matrix[i, size - 10] = bit2;
            matrix[i, size - 9] = bit3;
        }
    }

    // ------------------------------------------------------------------
    // Static tables (ISO/IEC 18004 Annex E, Table 9, Table 13 and D.1)
    // ------------------------------------------------------------------

    /// <summary>Alignment-pattern centre coordinates per version (index = version).</summary>
    private static readonly int[][] AlignmentPositions =
    {
        Array.Empty<int>(), // version 0 (unused)
        Array.Empty<int>(), // v1
        new[] { 6, 18 }, // v2
        new[] { 6, 22 }, // v3
        new[] { 6, 26 }, // v4
        new[] { 6, 30 }, // v5
        new[] { 6, 34 }, // v6
        new[] { 6, 22, 38 }, // v7
        new[] { 6, 24, 42 }, // v8
        new[] { 6, 26, 46 }, // v9
        new[] { 6, 28, 50 }, // v10
        new[] { 6, 30, 54 }, // v11
        new[] { 6, 32, 58 }, // v12
        new[] { 6, 34, 62 }, // v13
        new[] { 6, 26, 46, 66 }, // v14
        new[] { 6, 26, 48, 70 }, // v15
        new[] { 6, 26, 50, 74 }, // v16
        new[] { 6, 30, 54, 78 }, // v17
        new[] { 6, 30, 56, 82 }, // v18
        new[] { 6, 30, 58, 86 }, // v19
        new[] { 6, 34, 62, 90 }, // v20
        new[] { 6, 28, 50, 72, 94 }, // v21
        new[] { 6, 26, 50, 74, 98 }, // v22
        new[] { 6, 30, 54, 78, 102 }, // v23
        new[] { 6, 28, 54, 80, 106 }, // v24
        new[] { 6, 32, 58, 84, 110 }, // v25
        new[] { 6, 30, 58, 86, 114 }, // v26
        new[] { 6, 34, 62, 90, 118 }, // v27
        new[] { 6, 26, 50, 74, 98, 122 }, // v28
        new[] { 6, 30, 54, 78, 102, 126 }, // v29
        new[] { 6, 26, 52, 78, 104, 130 }, // v30
        new[] { 6, 30, 56, 82, 108, 134 }, // v31
        new[] { 6, 34, 60, 86, 112, 138 }, // v32
        new[] { 6, 30, 58, 86, 114, 142 }, // v33
        new[] { 6, 34, 62, 90, 118, 146 }, // v34
        new[] { 6, 30, 54, 78, 102, 126, 150 }, // v35
        new[] { 6, 24, 50, 76, 102, 128, 154 }, // v36
        new[] { 6, 28, 54, 80, 106, 132, 158 }, // v37
        new[] { 6, 32, 58, 84, 110, 136, 162 }, // v38
        new[] { 6, 26, 54, 82, 110, 138, 166 }, // v39
        new[] { 6, 30, 58, 86, 114, 142, 170 }, // v40
    };

    /// <summary>18-bit version information for versions 7..40 (index = version).</summary>
    private static readonly int[] VersionInfo =
    {
        0, 0, 0, 0, 0, 0, 0, // v0..v6 unused
        0x07C94, // v7
        0x085BC, // v8
        0x09A99, // v9
        0x0A4D3, // v10
        0x0BBF6, // v11
        0x0C762, // v12
        0x0D847, // v13
        0x0E60D, // v14
        0x0F928, // v15
        0x10B78, // v16
        0x1145D, // v17
        0x12A17, // v18
        0x13532, // v19
        0x149A6, // v20
        0x15683, // v21
        0x168C9, // v22
        0x177EC, // v23
        0x18EC4, // v24
        0x191E1, // v25
        0x1AFAB, // v26
        0x1B08E, // v27
        0x1CC1A, // v28
        0x1D33F, // v29
        0x1ED75, // v30
        0x1F250, // v31
        0x209D5, // v32
        0x216F0, // v33
        0x228BA, // v34
        0x2379F, // v35
        0x24B0B, // v36
        0x2542E, // v37
        0x26A64, // v38
        0x27541, // v39
        0x28C69, // v40
    };

    /// <summary>
    /// ECC block layout: [level][version] → one or two groups of
    /// (numberOfBlocks, totalCodewordsPerBlock, dataCodewordsPerBlock).
    /// </summary>
    private static readonly (int Blocks, int Total, int Data)[][][] EccGroups =
    {
        // L
        new (int, int, int)[][]
        {
            Array.Empty<(int, int, int)>(), // v0
            new (int, int, int)[] { (1, 26, 19) }, // v1
            new (int, int, int)[] { (1, 44, 34) }, // v2
            new (int, int, int)[] { (1, 70, 55) }, // v3
            new (int, int, int)[] { (1, 100, 80) }, // v4
            new (int, int, int)[] { (1, 134, 108) }, // v5
            new (int, int, int)[] { (2, 86, 68) }, // v6
            new (int, int, int)[] { (2, 98, 78) }, // v7
            new (int, int, int)[] { (2, 121, 97) }, // v8
            new (int, int, int)[] { (2, 146, 116) }, // v9
            new (int, int, int)[] { (2, 86, 68), (2, 87, 69) }, // v10
            new (int, int, int)[] { (4, 101, 81) }, // v11
            new (int, int, int)[] { (2, 116, 92), (2, 117, 93) }, // v12
            new (int, int, int)[] { (4, 133, 107) }, // v13
            new (int, int, int)[] { (3, 145, 115), (1, 146, 116) }, // v14
            new (int, int, int)[] { (5, 109, 87), (1, 110, 88) }, // v15
            new (int, int, int)[] { (5, 122, 98), (1, 123, 99) }, // v16
            new (int, int, int)[] { (1, 135, 107), (5, 136, 108) }, // v17
            new (int, int, int)[] { (5, 150, 120), (1, 151, 121) }, // v18
            new (int, int, int)[] { (3, 141, 113), (4, 142, 114) }, // v19
            new (int, int, int)[] { (3, 135, 107), (5, 136, 108) }, // v20
            new (int, int, int)[] { (4, 144, 116), (4, 145, 117) }, // v21
            new (int, int, int)[] { (2, 139, 111), (7, 140, 112) }, // v22
            new (int, int, int)[] { (4, 151, 121), (5, 152, 122) }, // v23
            new (int, int, int)[] { (6, 147, 117), (4, 148, 118) }, // v24
            new (int, int, int)[] { (8, 132, 106), (4, 133, 107) }, // v25
            new (int, int, int)[] { (10, 142, 114), (2, 143, 115) }, // v26
            new (int, int, int)[] { (8, 152, 122), (4, 153, 123) }, // v27
            new (int, int, int)[] { (3, 147, 117), (10, 148, 118) }, // v28
            new (int, int, int)[] { (7, 146, 116), (7, 147, 117) }, // v29
            new (int, int, int)[] { (5, 145, 115), (10, 146, 116) }, // v30
            new (int, int, int)[] { (13, 145, 115), (3, 146, 116) }, // v31
            new (int, int, int)[] { (17, 145, 115) }, // v32
            new (int, int, int)[] { (17, 145, 115), (1, 146, 116) }, // v33
            new (int, int, int)[] { (13, 145, 115), (6, 146, 116) }, // v34
            new (int, int, int)[] { (12, 151, 121), (7, 152, 122) }, // v35
            new (int, int, int)[] { (6, 151, 121), (14, 152, 122) }, // v36
            new (int, int, int)[] { (17, 152, 122), (4, 153, 123) }, // v37
            new (int, int, int)[] { (4, 152, 122), (18, 153, 123) }, // v38
            new (int, int, int)[] { (20, 147, 117), (4, 148, 118) }, // v39
            new (int, int, int)[] { (19, 148, 118), (6, 149, 119) }, // v40
        },
        // M
        new (int, int, int)[][]
        {
            Array.Empty<(int, int, int)>(), // v0
            new (int, int, int)[] { (1, 26, 16) }, // v1
            new (int, int, int)[] { (1, 44, 28) }, // v2
            new (int, int, int)[] { (1, 70, 44) }, // v3
            new (int, int, int)[] { (2, 50, 32) }, // v4
            new (int, int, int)[] { (2, 67, 43) }, // v5
            new (int, int, int)[] { (4, 43, 27) }, // v6
            new (int, int, int)[] { (4, 49, 31) }, // v7
            new (int, int, int)[] { (2, 60, 38), (2, 61, 39) }, // v8
            new (int, int, int)[] { (3, 58, 36), (2, 59, 37) }, // v9
            new (int, int, int)[] { (4, 69, 43), (1, 70, 44) }, // v10
            new (int, int, int)[] { (1, 80, 50), (4, 81, 51) }, // v11
            new (int, int, int)[] { (6, 58, 36), (2, 59, 37) }, // v12
            new (int, int, int)[] { (8, 59, 37), (1, 60, 38) }, // v13
            new (int, int, int)[] { (4, 64, 40), (5, 65, 41) }, // v14
            new (int, int, int)[] { (5, 65, 41), (5, 66, 42) }, // v15
            new (int, int, int)[] { (7, 73, 45), (3, 74, 46) }, // v16
            new (int, int, int)[] { (10, 74, 46), (1, 75, 47) }, // v17
            new (int, int, int)[] { (9, 69, 43), (4, 70, 44) }, // v18
            new (int, int, int)[] { (3, 70, 44), (11, 71, 45) }, // v19
            new (int, int, int)[] { (3, 67, 41), (13, 68, 42) }, // v20
            new (int, int, int)[] { (17, 68, 42) }, // v21
            new (int, int, int)[] { (17, 74, 46) }, // v22
            new (int, int, int)[] { (4, 75, 47), (14, 76, 48) }, // v23
            new (int, int, int)[] { (6, 73, 45), (14, 74, 46) }, // v24
            new (int, int, int)[] { (8, 75, 47), (13, 76, 48) }, // v25
            new (int, int, int)[] { (19, 74, 46), (4, 75, 47) }, // v26
            new (int, int, int)[] { (22, 73, 45), (3, 74, 46) }, // v27
            new (int, int, int)[] { (3, 73, 45), (23, 74, 46) }, // v28
            new (int, int, int)[] { (21, 73, 45), (7, 74, 46) }, // v29
            new (int, int, int)[] { (19, 75, 47), (10, 76, 48) }, // v30
            new (int, int, int)[] { (2, 74, 46), (29, 75, 47) }, // v31
            new (int, int, int)[] { (10, 74, 46), (23, 75, 47) }, // v32
            new (int, int, int)[] { (14, 74, 46), (21, 75, 47) }, // v33
            new (int, int, int)[] { (14, 74, 46), (23, 75, 47) }, // v34
            new (int, int, int)[] { (12, 75, 47), (26, 76, 48) }, // v35
            new (int, int, int)[] { (6, 75, 47), (34, 76, 48) }, // v36
            new (int, int, int)[] { (29, 74, 46), (14, 75, 47) }, // v37
            new (int, int, int)[] { (13, 74, 46), (32, 75, 47) }, // v38
            new (int, int, int)[] { (40, 75, 47), (7, 76, 48) }, // v39
            new (int, int, int)[] { (18, 75, 47), (31, 76, 48) }, // v40
        },
        // Q
        new (int, int, int)[][]
        {
            Array.Empty<(int, int, int)>(), // v0
            new (int, int, int)[] { (1, 26, 13) }, // v1
            new (int, int, int)[] { (1, 44, 22) }, // v2
            new (int, int, int)[] { (2, 35, 17) }, // v3
            new (int, int, int)[] { (2, 50, 24) }, // v4
            new (int, int, int)[] { (2, 33, 15), (2, 34, 16) }, // v5
            new (int, int, int)[] { (4, 43, 19) }, // v6
            new (int, int, int)[] { (2, 32, 14), (4, 33, 15) }, // v7
            new (int, int, int)[] { (4, 40, 18), (2, 41, 19) }, // v8
            new (int, int, int)[] { (4, 36, 16), (4, 37, 17) }, // v9
            new (int, int, int)[] { (6, 43, 19), (2, 44, 20) }, // v10
            new (int, int, int)[] { (4, 50, 22), (4, 51, 23) }, // v11
            new (int, int, int)[] { (4, 46, 20), (6, 47, 21) }, // v12
            new (int, int, int)[] { (8, 44, 20), (4, 45, 21) }, // v13
            new (int, int, int)[] { (11, 36, 16), (5, 37, 17) }, // v14
            new (int, int, int)[] { (5, 54, 24), (7, 55, 25) }, // v15
            new (int, int, int)[] { (15, 43, 19), (2, 44, 20) }, // v16
            new (int, int, int)[] { (1, 50, 22), (15, 51, 23) }, // v17
            new (int, int, int)[] { (17, 50, 22), (1, 51, 23) }, // v18
            new (int, int, int)[] { (17, 47, 21), (4, 48, 22) }, // v19
            new (int, int, int)[] { (15, 54, 24), (5, 55, 25) }, // v20
            new (int, int, int)[] { (17, 50, 22), (6, 51, 23) }, // v21
            new (int, int, int)[] { (7, 54, 24), (16, 55, 25) }, // v22
            new (int, int, int)[] { (11, 54, 24), (14, 55, 25) }, // v23
            new (int, int, int)[] { (11, 54, 24), (16, 55, 25) }, // v24
            new (int, int, int)[] { (7, 54, 24), (22, 55, 25) }, // v25
            new (int, int, int)[] { (28, 50, 22), (6, 51, 23) }, // v26
            new (int, int, int)[] { (8, 53, 23), (26, 54, 24) }, // v27
            new (int, int, int)[] { (4, 54, 24), (31, 55, 25) }, // v28
            new (int, int, int)[] { (1, 53, 23), (37, 54, 24) }, // v29
            new (int, int, int)[] { (15, 54, 24), (25, 55, 25) }, // v30
            new (int, int, int)[] { (42, 54, 24), (1, 55, 25) }, // v31
            new (int, int, int)[] { (10, 54, 24), (35, 55, 25) }, // v32
            new (int, int, int)[] { (29, 54, 24), (19, 55, 25) }, // v33
            new (int, int, int)[] { (44, 54, 24), (7, 55, 25) }, // v34
            new (int, int, int)[] { (39, 54, 24), (14, 55, 25) }, // v35
            new (int, int, int)[] { (46, 54, 24), (10, 55, 25) }, // v36
            new (int, int, int)[] { (49, 54, 24), (10, 55, 25) }, // v37
            new (int, int, int)[] { (48, 54, 24), (14, 55, 25) }, // v38
            new (int, int, int)[] { (43, 54, 24), (22, 55, 25) }, // v39
            new (int, int, int)[] { (34, 54, 24), (34, 55, 25) }, // v40
        },
        // H
        new (int, int, int)[][]
        {
            Array.Empty<(int, int, int)>(), // v0
            new (int, int, int)[] { (1, 26, 9) }, // v1
            new (int, int, int)[] { (1, 44, 16) }, // v2
            new (int, int, int)[] { (2, 35, 13) }, // v3
            new (int, int, int)[] { (4, 25, 9) }, // v4
            new (int, int, int)[] { (2, 33, 11), (2, 34, 12) }, // v5
            new (int, int, int)[] { (4, 43, 15) }, // v6
            new (int, int, int)[] { (4, 39, 13), (1, 40, 14) }, // v7
            new (int, int, int)[] { (4, 40, 14), (2, 41, 15) }, // v8
            new (int, int, int)[] { (4, 36, 12), (4, 37, 13) }, // v9
            new (int, int, int)[] { (6, 43, 15), (2, 44, 16) }, // v10
            new (int, int, int)[] { (3, 36, 12), (8, 37, 13) }, // v11
            new (int, int, int)[] { (7, 42, 14), (4, 43, 15) }, // v12
            new (int, int, int)[] { (12, 33, 11), (4, 34, 12) }, // v13
            new (int, int, int)[] { (11, 36, 12), (5, 37, 13) }, // v14
            new (int, int, int)[] { (11, 36, 12), (7, 37, 13) }, // v15
            new (int, int, int)[] { (3, 45, 15), (13, 46, 16) }, // v16
            new (int, int, int)[] { (2, 42, 14), (17, 43, 15) }, // v17
            new (int, int, int)[] { (2, 42, 14), (19, 43, 15) }, // v18
            new (int, int, int)[] { (9, 39, 13), (16, 40, 14) }, // v19
            new (int, int, int)[] { (15, 43, 15), (10, 44, 16) }, // v20
            new (int, int, int)[] { (19, 46, 16), (6, 47, 17) }, // v21
            new (int, int, int)[] { (34, 37, 13) }, // v22
            new (int, int, int)[] { (16, 45, 15), (14, 46, 16) }, // v23
            new (int, int, int)[] { (30, 46, 16), (2, 47, 17) }, // v24
            new (int, int, int)[] { (22, 45, 15), (13, 46, 16) }, // v25
            new (int, int, int)[] { (33, 46, 16), (4, 47, 17) }, // v26
            new (int, int, int)[] { (12, 45, 15), (28, 46, 16) }, // v27
            new (int, int, int)[] { (11, 45, 15), (31, 46, 16) }, // v28
            new (int, int, int)[] { (19, 45, 15), (26, 46, 16) }, // v29
            new (int, int, int)[] { (23, 45, 15), (25, 46, 16) }, // v30
            new (int, int, int)[] { (23, 45, 15), (28, 46, 16) }, // v31
            new (int, int, int)[] { (19, 45, 15), (35, 46, 16) }, // v32
            new (int, int, int)[] { (11, 45, 15), (46, 46, 16) }, // v33
            new (int, int, int)[] { (59, 46, 16), (1, 47, 17) }, // v34
            new (int, int, int)[] { (22, 45, 15), (41, 46, 16) }, // v35
            new (int, int, int)[] { (2, 45, 15), (64, 46, 16) }, // v36
            new (int, int, int)[] { (24, 45, 15), (46, 46, 16) }, // v37
            new (int, int, int)[] { (42, 45, 15), (32, 46, 16) }, // v38
            new (int, int, int)[] { (10, 45, 15), (67, 46, 16) }, // v39
            new (int, int, int)[] { (20, 45, 15), (61, 46, 16) }, // v40
        },
    };
}
