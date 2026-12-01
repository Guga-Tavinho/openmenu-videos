using System;
using System.Threading.Tasks;

namespace GDMENUCardManager.Core.Video
{
    /// <summary>
    /// PowerVR VQ texture encoder: 256 codewords of 2x2 RGB565 texels found with
    /// k-means, indices in twiddled order. Output is exactly what the PVR reads
    /// from VRAM for a non-mipmapped, twiddled RGB565 VQ texture:
    /// 2048 bytes of codebook followed by one index byte per 2x2 block.
    /// The codebook of the previous frame seeds the next one, which keeps the
    /// colours stable from frame to frame and makes k-means converge fast.
    /// </summary>
    public class VqEncoder
    {
        private const int K = 256;
        private const int Dim = 12; // 4 texels x RGB

        private readonly int _size;
        private readonly int _blocks;
        private readonly int[] _twiddle; // linear block index -> twiddled index
        private float[] _codebook;       // K * Dim, kept between frames
        private readonly Random _rng = new Random(1);

        public VqEncoder(int size)
        {
            _size = size;
            int bn = size / 2;
            _blocks = bn * bn;
            _twiddle = new int[_blocks];
            for (int y = 0; y < bn; y++)
                for (int x = 0; x < bn; x++)
                    _twiddle[y * bn + x] = Spread(y) | (Spread(x) << 1);
        }

        /// <summary>PVR twiddle: bit 0 = y, bit 1 = x, bit 2 = y ...</summary>
        private static int Spread(int v)
        {
            int r = 0;
            for (int b = 0; b < 16; b++)
                r |= ((v >> b) & 1) << (2 * b);
            return r;
        }

        /// <summary>
        /// Encodes one rgb24 frame (size x size) into dst[0 .. 2048 + blocks).
        /// </summary>
        public void Encode(byte[] rgb, int iterations, byte[] dst)
        {
            var x = ToVectors(rgb);
            var labels = new int[_blocks];

            float[] c;
            if (_codebook == null)
            {
                c = new float[K * Dim];
                for (int k = 0; k < K; k++)
                    Array.Copy(x, _rng.Next(_blocks) * Dim, c, k * Dim, Dim);
                iterations = Math.Max(iterations, 16);
            }
            else
            {
                c = (float[])_codebook.Clone();
            }

            var err = new float[_blocks];
            var sums = new double[K * Dim];
            var counts = new int[K];
            for (int it = 0; it < iterations; it++)
            {
                Assign(x, c, labels, err);
                Array.Clear(sums, 0, sums.Length);
                Array.Clear(counts, 0, counts.Length);
                for (int i = 0; i < _blocks; i++)
                {
                    int l = labels[i];
                    counts[l]++;
                    int xo = i * Dim, so = l * Dim;
                    for (int d = 0; d < Dim; d++)
                        sums[so + d] += x[xo + d];
                }
                // empty clusters take the worst fitting blocks
                int[] worst = null;
                int nextWorst = 0;
                for (int k = 0; k < K; k++)
                {
                    if (counts[k] > 0)
                    {
                        for (int d = 0; d < Dim; d++)
                            c[k * Dim + d] = (float)(sums[k * Dim + d] / counts[k]);
                    }
                    else
                    {
                        if (worst == null)
                        {
                            worst = new int[_blocks];
                            for (int i = 0; i < _blocks; i++) worst[i] = i;
                            var keys = (float[])err.Clone();
                            Array.Sort(keys, worst);
                            Array.Reverse(worst);
                        }
                        Array.Copy(x, worst[nextWorst++ % _blocks] * Dim, c, k * Dim, Dim);
                    }
                }
            }
            _codebook = c;

            // final assignment against the codebook as the hardware will see it (RGB565)
            var c565 = new ushort[K * 4];
            var cq = new float[K * Dim];
            for (int k = 0; k < K; k++)
            {
                for (int t = 0; t < 4; t++)
                {
                    int o = k * Dim + t * 3;
                    int r = Clamp8(c[o]), g = Clamp8(c[o + 1]), b = Clamp8(c[o + 2]);
                    ushort v = (ushort)(((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3));
                    c565[k * 4 + t] = v;
                    int r5 = (v >> 11) & 31, g6 = (v >> 5) & 63, b5 = v & 31;
                    cq[o] = (r5 << 3) | (r5 >> 2);
                    cq[o + 1] = (g6 << 2) | (g6 >> 4);
                    cq[o + 2] = (b5 << 3) | (b5 >> 2);
                }
            }
            Assign(x, cq, labels, err);

            for (int i = 0; i < K * 4; i++)
            {
                dst[i * 2] = (byte)(c565[i] & 0xFF);
                dst[i * 2 + 1] = (byte)(c565[i] >> 8);
            }
            for (int i = 0; i < _blocks; i++)
                dst[2048 + _twiddle[i]] = (byte)labels[i];
        }

        private static int Clamp8(float v) => v < 0 ? 0 : v > 255 ? 255 : (int)(v + 0.5f);

        /// <summary>
        /// One vector per 2x2 block, texels in the order the PVR stores them in a
        /// codeword: (x0,y0), (x0,y1), (x1,y0), (x1,y1).
        /// </summary>
        private float[] ToVectors(byte[] rgb)
        {
            int bn = _size / 2;
            var v = new float[_blocks * Dim];
            for (int by = 0; by < bn; by++)
            {
                for (int bx = 0; bx < bn; bx++)
                {
                    int o = (by * bn + bx) * Dim;
                    int t = 0;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        for (int dy = 0; dy < 2; dy++)
                        {
                            int p = ((by * 2 + dy) * _size + (bx * 2 + dx)) * 3;
                            v[o + t * 3] = rgb[p];
                            v[o + t * 3 + 1] = rgb[p + 1];
                            v[o + t * 3 + 2] = rgb[p + 2];
                            t++;
                        }
                    }
                }
            }
            return v;
        }

        private void Assign(float[] x, float[] c, int[] labels, float[] err)
        {
            Parallel.For(0, _blocks, i =>
            {
                int xo = i * Dim;
                float best = float.MaxValue;
                int bestK = 0;
                for (int k = 0; k < K; k++)
                {
                    int co = k * Dim;
                    float d = 0;
                    for (int j = 0; j < Dim; j++)
                    {
                        float diff = x[xo + j] - c[co + j];
                        d += diff * diff;
                        if (d >= best)
                            break; // partial distance search
                    }
                    if (d < best)
                    {
                        best = d;
                        bestK = k;
                    }
                }
                labels[i] = bestK;
                err[i] = best;
            });
        }
    }
}
