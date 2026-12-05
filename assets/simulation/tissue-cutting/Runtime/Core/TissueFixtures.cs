using System;
using System.Numerics;

namespace Nych.Tissue
{
    public sealed partial class TissueSurface
    {
        public static TissueSurface CreateTube(TissueSettings settings = null) { return CreateGrid(true, settings); }
        public static TissueSurface CreateSheet(TissueSettings settings = null) { return CreateGrid(false, settings); }

        // Axial X; viewed from +X the tube winds from +Y toward +Z. No duplicate UV seam or end caps.
        static TissueSurface CreateGrid(bool tube, TissueSettings settings)
        {
            const int columns = 12;
            int cells = tube ? 16 : 8, stride = tube ? cells : cells + 1;
            var p = new Vector3[(columns + 1) * stride];
            var tri = new int[columns * cells * 6];
            var bank = new bool[tri.Length / 3];
            var pins = new int[stride];
            var seam = new int[stride];
            for (int j = 0; j < stride; ++j) { pins[j] = j; seam[j] = columns / 2 * stride + j; }
            for (int i = 0; i <= columns; ++i)
            {
                float x = (i - columns / 2) * 0.003f;
                for (int j = 0; j < stride; ++j)
                {
                    double a = 2.0 * Math.PI * j / cells;
                    p[i * stride + j] = tube ? new Vector3(x, 0.002f * (float)Math.Cos(a), 0.002f * (float)Math.Sin(a)) :
                                              new Vector3(x, (j - cells / 2) * 0.002f, 0f);
                }
            }
            int k = 0;
            for (int i = 0; i < columns; ++i)
            for (int j = 0; j < cells; ++j)
            {
                int j1 = (j + 1) % stride, a = i * stride + j, b = (i + 1) * stride + j,
                    c = (i + 1) * stride + j1, d = i * stride + j1;
                bank[k / 3] = bank[k / 3 + 1] = i >= columns / 2;
                // Alternate diagonal bias. Tube order is reversed to face radially OUT.
                if (((i + j) & 1) == 0) { WriteTri(tri, ref k, a,b,c,tube); WriteTri(tri, ref k,a,c,d,tube); }
                else { WriteTri(tri, ref k,a,b,d,tube); WriteTri(tri, ref k,b,c,d,tube); }
            }
            return FromBankedTriangles(p, tri, pins, bank, seam, settings);
        }

        static void WriteTri(int[] tri, ref int k, int a, int b, int c, bool reverse)
        { tri[k++] = a; tri[k++] = reverse ? c : b; tri[k++] = reverse ? b : c; }
    }
}
