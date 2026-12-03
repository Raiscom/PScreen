using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace PScreen
{
    // RGB PNG. The slider changes DEFLATE effort and how densely we sample each row
    // when choosing one of the five reversible PNG predictors. Neither operation changes pixels.
    internal static class PngOutput
    {
        static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        static readonly uint[] CrcTable = MakeCrcTable();

        public static void Write(Bitmap image, Stream output, int effort)
        {
            effort = Math.Max(0, Math.Min(effort, 100));
            output.Write(Signature, 0, Signature.Length);
            var header = new byte[13];
            PutInt(header, 0, (uint)image.Width);
            PutInt(header, 4, (uint)image.Height);
            header[8] = 8; header[9] = 2;  // 8 bits per channel, RGB.
            Chunk(output, "IHDR", header, header.Length);

            using (var data = new MemoryStream())
            {
                data.WriteByte(0x78); data.WriteByte(0x01);  // RFC 1950, 32 KiB window.
                uint a = 1, b = 0;
                var level = effort == 0 ? CompressionLevel.NoCompression :
                    effort < 45 ? CompressionLevel.Fastest : CompressionLevel.Optimal;
                using (var deflate = new DeflateStream(data, level, true))
                    WriteRows(image, deflate, effort, ref a, ref b);
                WriteInt(data, (b << 16) | a);
                Chunk(output, "IDAT", data.GetBuffer(), checked((int)data.Length));
            }
            Chunk(output, "IEND", new byte[0], 0);
        }

        static void WriteRows(Bitmap image, Stream deflate, int effort, ref uint a, ref uint b)
        {
            int length = checked(image.Width * 3);
            byte[] current = new byte[length], previous = new byte[length], row = new byte[length+1];
            int[] scores = new int[5];
            var bits = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                for (int y = 0; y < image.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0, checked(y * bits.Stride)), current, 0, length);
                    for (int i = 0; i < length; i += 3)
                    { byte t = current[i]; current[i] = current[i+2]; current[i+2] = t; }
                    int filter = effort == 0 ? 0 : ChooseFilter(current, previous, effort, scores);
                    row[0] = (byte)filter;
                    if (filter == 0) Buffer.BlockCopy(current, 0, row, 1, length);
                    else
                        for (int i = 0; i < length; i++)
                            row[i+1] = unchecked((byte)(current[i] - Predict(filter, current, previous, i)));
                    deflate.Write(row, 0, row.Length);
                    for (int start = 0; start < row.Length; start += 5552)
                    {
                        int end = Math.Min(start + 5552, row.Length);
                        for (int i = start; i < end; i++) { a += row[i]; b += a; }
                        a %= 65521; b %= 65521;
                    }
                    byte[] temp = previous; previous = current; current = temp;
                }
            }
            finally { image.UnlockBits(bits); }
        }

        // PNG filter types: 0 None, 1 Sub, 2 Up, 3 Average, 4 Paeth (ISO/IEC 15948, section 9).
        static int Predict(int filter, byte[] row, byte[] prev, int i)
        {
            int left = i >= 3 ? row[i-3] : 0, up = prev[i];
            switch (filter)
            {
                case 1: return left;
                case 2: return up;
                case 3: return (left + up) >> 1;
                case 4: return Paeth(left, up, i >= 3 ? prev[i-3] : 0);
                default: return 0;
            }
        }

        static int Paeth(int left, int up, int upLeft)
        {
            int p = left + up - upLeft;
            int pa = Math.Abs(p - left), pb = Math.Abs(p - up), pc = Math.Abs(p - upLeft);
            return pa <= pb && pa <= pc ? left : pb <= pc ? up : upLeft;
        }

        static int ChooseFilter(byte[] row, byte[] prev, int effort, int[] scores)
        {
            Array.Clear(scores, 0, scores.Length);
            int step = 3 * (1 + (100-effort)/4);
            for (int x = 0; x < row.Length; x += step)
                for (int i = x; i < x+3; i++)
                    for (int f = 0; f < scores.Length; f++)
                        scores[f] += Cost(row[i] - Predict(f, row, prev, i));
            int best = 0;
            for (int f = 1; f < scores.Length; f++) if (scores[f] < scores[best]) best = f;
            return best;
        }

        static int Cost(int difference)
        { int v = difference & 255; return Math.Min(v, 256-v); }

        static void PutInt(byte[] target, int offset, uint value)
        {
            for (int n = 3; n >= 0; n--) { target[offset+n] = (byte)value; value >>= 8; }
        }

        static void WriteInt(Stream stream, uint value)
        { var bytes = new byte[4]; PutInt(bytes, 0, value); stream.Write(bytes, 0, 4); }

        static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < table.Length; i++)
            {
                uint c = i;
                for (int bit = 0; bit < 8; bit++) c = (c >> 1) ^ ((c & 1) == 0 ? 0 : 0xedb88320u);
                table[i] = c;
            }
            return table;
        }

        static uint Crc(uint c, byte[] data, int length)
        { for (int i = 0; i < length; i++) c = CrcTable[(c ^ data[i]) & 255] ^ (c >> 8); return c; }

        static void Chunk(Stream stream, string name, byte[] bytes, int length)
        {
            byte[] type = Encoding.ASCII.GetBytes(name);
            WriteInt(stream, (uint)length);
            stream.Write(type, 0, 4); stream.Write(bytes, 0, length);
            WriteInt(stream, ~Crc(Crc(0xffffffffu, type, 4), bytes, length));
        }
    }
}

