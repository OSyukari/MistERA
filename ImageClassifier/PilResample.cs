/// <summary>
/// Pillow's Image.resize(..., Image.LANCZOS) for 8-bit RGB, ported from Pillow's src/libImaging/Resample.c (precompute_coeffs,
/// normalize_coeffs_8bpc, ImagingResampleHorizontal_8bpc / Vertical_8bpc): horizontal pass first, then vertical, each rounded to 8
/// bits with 22-bit fixed-point coefficients. Matching it keeps the scores in line with tags made by the ComfyUI WD14 node.
/// </summary>
static class PilResample
{
    const int PrecisionBits = 32 - 8 - 2;
    const double Support = 3.0;

    /// <summary>Packed RGB in, packed RGB out.</summary>
    public static byte[] Lanczos(byte[] rgb, int width, int height, int newWidth, int newHeight)
    {
        if (newWidth != width) rgb = Horizontal(rgb, width, height, newWidth);
        if (newHeight != height) rgb = Vertical(rgb, newWidth, height, newHeight);
        return rgb;
    }

    static byte[] Horizontal(byte[] src, int width, int height, int newWidth)
    {
        var (bounds, kk, ksize) = Coefficients(width, newWidth);
        var dst = new byte[newWidth * height * 3];
        for (int y = 0; y < height; y++)
        {
            int row = y * width * 3;
            for (int xx = 0; xx < newWidth; xx++)
            {
                int xmin = bounds[xx * 2], xmax = bounds[xx * 2 + 1], k = xx * ksize;
                int ss0 = 1 << (PrecisionBits - 1), ss1 = ss0, ss2 = ss0;
                for (int x = 0; x < xmax; x++)
                {
                    int i = row + (x + xmin) * 3, c = kk[k + x];
                    ss0 += src[i] * c;
                    ss1 += src[i + 1] * c;
                    ss2 += src[i + 2] * c;
                }
                int o = (y * newWidth + xx) * 3;
                dst[o] = Clip8(ss0);
                dst[o + 1] = Clip8(ss1);
                dst[o + 2] = Clip8(ss2);
            }
        }
        return dst;
    }

    static byte[] Vertical(byte[] src, int width, int height, int newHeight)
    {
        var (bounds, kk, ksize) = Coefficients(height, newHeight);
        var dst = new byte[width * newHeight * 3];
        for (int yy = 0; yy < newHeight; yy++)
        {
            int ymin = bounds[yy * 2], ymax = bounds[yy * 2 + 1], k = yy * ksize;
            for (int xx = 0; xx < width; xx++)
            {
                int ss0 = 1 << (PrecisionBits - 1), ss1 = ss0, ss2 = ss0;
                for (int y = 0; y < ymax; y++)
                {
                    int i = ((y + ymin) * width + xx) * 3, c = kk[k + y];
                    ss0 += src[i] * c;
                    ss1 += src[i + 1] * c;
                    ss2 += src[i + 2] * c;
                }
                int o = (yy * width + xx) * 3;
                dst[o] = Clip8(ss0);
                dst[o + 1] = Clip8(ss1);
                dst[o + 2] = Clip8(ss2);
            }
        }
        return dst;
    }

    /// <summary>precompute_coeffs + normalize_coeffs_8bpc for the box (0, inSize).</summary>
    static (int[] bounds, int[] kk, int ksize) Coefficients(int inSize, int outSize)
    {
        double scale = (double)inSize / outSize;
        double filterScale = Math.Max(scale, 1.0);
        double support = Support * filterScale;
        int ksize = (int)Math.Ceiling(support) * 2 + 1;
        double ss = 1.0 / filterScale;
        var bounds = new int[outSize * 2];
        var kk = new int[outSize * ksize];
        var k = new double[ksize];
        for (int xx = 0; xx < outSize; xx++)
        {
            double center = (xx + 0.5) * scale;
            int xmin = (int)(center - support + 0.5);
            if (xmin < 0) xmin = 0;
            int xmax = (int)(center + support + 0.5);
            if (xmax > inSize) xmax = inSize;
            xmax -= xmin;
            double ww = 0.0;
            for (int x = 0; x < xmax; x++)
            {
                double w = Filter((x + xmin - center + 0.5) * ss);
                k[x] = w;
                ww += w;
            }
            for (int x = 0; x < xmax; x++)
            {
                double w = ww != 0.0 ? k[x] / ww : k[x];
                kk[xx * ksize + x] = w < 0 ? (int)(-0.5 + w * (1 << PrecisionBits)) : (int)(0.5 + w * (1 << PrecisionBits));
            }
            bounds[xx * 2] = xmin;
            bounds[xx * 2 + 1] = xmax;
        }
        return (bounds, kk, ksize);
    }

    static double Filter(double x) => -Support <= x && x < Support ? Sinc(x) * Sinc(x / Support) : 0.0;

    static double Sinc(double x)
    {
        if (x == 0.0) return 1.0;
        x *= Math.PI;
        return Math.Sin(x) / x;
    }

    static byte Clip8(int value)
    {
        if (value >= 1 << PrecisionBits << 8) return 255;
        if (value <= 0) return 0;
        return (byte)(value >> PrecisionBits);
    }
}
