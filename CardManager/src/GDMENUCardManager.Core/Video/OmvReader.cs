using System;
using System.IO;
using System.Text;

namespace GDMENUCardManager.Core.Video
{
    /// <summary>
    /// Decodes a converted clip (.OMV) back into pictures and sound, the same way
    /// the Dreamcast does (PowerVR VQ textures and AICA ADPCM), so the preview in
    /// the Card Manager shows exactly what openMenu will play.
    /// Layout: docs/OMV_FORMAT.md
    /// </summary>
    public sealed class OmvReader
    {
        private const int Sector = 2048;
        private const int CodebookBytes = 2048;

        private readonly byte[] _data;
        private readonly int[] _twiddle;
        private readonly int _chunkBytes;

        public int Size { get; }
        public int FrameCount { get; }
        public double Fps { get; }
        public int AudioRate { get; }
        public int AudioChannels { get; }
        public int DisplayWidth { get; }
        public int DisplayHeight { get; }
        public int VideoBytes { get; }

        public TimeSpan Duration => TimeSpan.FromSeconds(FrameCount / Fps);

        public OmvReader(string path)
        {
            _data = File.ReadAllBytes(path);
            if (_data.Length < Sector || Encoding.ASCII.GetString(_data, 0, 4) != "OMV1")
                throw new InvalidDataException("Not an OMV clip: " + path);

            Size = BitConverter.ToUInt16(_data, 4);
            int fpsNum = BitConverter.ToUInt16(_data, 8);
            int fpsDen = Math.Max(1, (int)BitConverter.ToUInt16(_data, 10));
            FrameCount = (int)BitConverter.ToUInt32(_data, 12);
            AudioRate = (int)BitConverter.ToUInt32(_data, 16);
            AudioChannels = BitConverter.ToUInt16(_data, 20);
            int chunkSectors = BitConverter.ToUInt16(_data, 22);
            VideoBytes = (int)BitConverter.ToUInt32(_data, 24);
            DisplayWidth = Math.Max(1, (int)BitConverter.ToUInt16(_data, 28));
            DisplayHeight = Math.Max(1, (int)BitConverter.ToUInt16(_data, 30));
            Fps = fpsNum > 0 ? (double)fpsNum / fpsDen : 20;
            _chunkBytes = chunkSectors * Sector;

            if (Size < 8 || Size > 1024 || VideoBytes != CodebookBytes + (Size / 2) * (Size / 2) || _chunkBytes < VideoBytes)
                throw new InvalidDataException("Unsupported OMV clip: " + path);
            // a clip cut short (e.g. partly written) still plays what it has
            FrameCount = Math.Min(FrameCount, (_data.Length - Sector) / _chunkBytes);
            _twiddle = BuildTwiddle(Size / 2);
        }

        private static int[] BuildTwiddle(int n)
        {
            static int Spread(int v)
            {
                int r = 0;
                for (int b = 0; b < 16; b++)
                    r |= ((v >> b) & 1) << (2 * b);
                return r;
            }
            var t = new int[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    t[y * n + x] = Spread(y) | (Spread(x) << 1);
            return t;
        }

        private static int Rgb565ToBgra(int v)
        {
            int r = (v >> 11) & 31, g = (v >> 5) & 63, b = v & 31;
            r = (r << 3) | (r >> 2);
            g = (g << 2) | (g >> 4);
            b = (b << 3) | (b >> 2);
            return unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
        }

        /// <summary>Decodes frame <paramref name="index"/> into <paramref name="bgra"/> (Size × Size pixels, BGRA32).</summary>
        public void DecodeFrame(int index, int[] bgra)
        {
            if (index < 0 || index >= FrameCount)
                throw new ArgumentOutOfRangeException(nameof(index));
            int off = Sector + index * _chunkBytes;
            var cb = new int[1024];
            for (int i = 0; i < 1024; i++)
                cb[i] = Rgb565ToBgra(_data[off + i * 2] | (_data[off + i * 2 + 1] << 8));

            int bn = Size / 2;
            int idx = off + CodebookBytes;
            for (int by = 0; by < bn; by++)
            {
                for (int bx = 0; bx < bn; bx++)
                {
                    int e = _data[idx + _twiddle[by * bn + bx]] * 4;
                    int p = by * 2 * Size + bx * 2;
                    bgra[p] = cb[e];                 // (x0,y0)
                    bgra[p + Size] = cb[e + 1];      // (x0,y1)
                    bgra[p + 1] = cb[e + 2];         // (x1,y0)
                    bgra[p + Size + 1] = cb[e + 3];  // (x1,y1)
                }
            }
        }

        // ------------------------------------------------------------------
        // Audio (Yamaha / AICA 4-bit ADPCM)
        // ------------------------------------------------------------------

        private static readonly int[] IScale = { 230, 230, 230, 230, 307, 409, 512, 614, 230, 230, 230, 230, 307, 409, 512, 614 };
        private static readonly int[] Diff = { 1, 3, 5, 7, 9, 11, 13, 15, -1, -3, -5, -7, -9, -11, -13, -15 };

        private struct Adpcm
        {
            public int P, S;
            public short Next(int n)
            {
                if (S == 0) S = 127;
                P += S * Diff[n] / 8;
                P = Math.Clamp(P, -32768, 32767);
                S = Math.Clamp((S * IScale[n]) >> 8, 127, 24576);
                return (short)P;
            }
        }

        /// <summary>Whole clip's sound as a 16-bit PCM WAV file in memory, or null when the clip has none.</summary>
        public byte[] BuildWav()
        {
            if (AudioRate == 0 || (AudioChannels != 1 && AudioChannels != 2))
                return null;

            int audioOff = (VideoBytes + Sector - 1) / Sector * Sector;
            using var pcm = new MemoryStream();
            using (var w = new BinaryWriter(pcm, Encoding.ASCII, true))
            {
                var left = new Adpcm();
                var right = new Adpcm();
                for (int i = 0; i < FrameCount; i++)
                {
                    int a = Sector + i * _chunkBytes + audioOff;
                    if (a + 4 > _data.Length)
                        break;
                    int n = (int)BitConverter.ToUInt32(_data, a);
                    if (n > Sector - 4)
                        continue;
                    for (int k = 0; k < n; k++)
                    {
                        int b = _data[a + 4 + k];
                        if (AudioChannels == 2)
                        {
                            w.Write(left.Next(b >> 4));    // left in the high nibble
                            w.Write(right.Next(b & 15));
                        }
                        else
                        {
                            w.Write(left.Next(b & 15));    // low nibble first
                            w.Write(left.Next(b >> 4));
                        }
                    }
                }
            }

            int dataLen = (int)pcm.Length;
            using var wav = new MemoryStream(44 + dataLen);
            using (var w = new BinaryWriter(wav, Encoding.ASCII, true))
            {
                int blockAlign = AudioChannels * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + dataLen);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)AudioChannels);
                w.Write(AudioRate);
                w.Write(AudioRate * blockAlign);
                w.Write((short)blockAlign);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(dataLen);
                w.Write(pcm.GetBuffer(), 0, dataLen);
            }
            return wav.ToArray();
        }
    }
}
