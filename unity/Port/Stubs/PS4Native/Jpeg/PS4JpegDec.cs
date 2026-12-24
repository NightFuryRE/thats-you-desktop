// Managed stand-in for the PS4 hardware JPEG decoder plugin ("PS4JpegDec").
//
// Decodes the phones' baseline JPEG photos. These methods are called from
// JpegDecode's worker thread, so they must not touch the Unity API.

using System;
using System.Runtime.InteropServices;

public class PS4JpegDec
{
    // Field order and types are kept so Marshal.SizeOf / StructureToPtr /
    // PtrToStructure on these structs behave as the caller expects.
    public struct SceJpegDecCreateParam
    {
        public uint thisSize;
        public uint attribute;
        public uint maxImageWidth;
    }

    public struct SceJpegDecDecodeParam
    {
        public IntPtr jpegMemAddr;
        public IntPtr imageMemAddr;
        public IntPtr coefficientMemAddr;
        public uint jpegMemSize;
        public uint imageMemSize;
        public uint coefficientMemSize;
        public ushort decodeMode;
        public ushort downScale;
        public ushort pixelFormat;
        public ushort alphaValue;
        public uint imagePitch;
    }

    public struct SceJpegDecImageInfo
    {
        public uint imageWidth;
        public uint imageHeight;
        public ushort colorSpace;
        public ushort componentNumber;
        public byte componentId_0;
        public byte componentId_1;
        public byte componentId_2;
        public byte componentId_3;
        public byte samplingFactor_0;
        public byte samplingFactor_1;
        public byte samplingFactor_2;
        public byte samplingFactor_3;
        public uint coefficientMemSize;
        public uint suitableCscAttribute;
        public uint outputImageWidth;
        public uint outputImageHeight;
    }

    public struct SceJpegDecParseParam
    {
        public IntPtr jpegMemAddr;
        public uint jpegMemSize;
        public ushort decodeMode;
        public ushort downScale;
    }

    public enum SceJpegDecAttribute
    {
        SCE_JPEG_DEC_ATTRIBUTE_CSC_STD_SAMPLING = 1,
        SCE_JPEG_DEC_ATTRIBUTE_CSC_FULL_SAMPLING = 2
    }

    public enum SceJpegDecDecodeMode
    {
        SCE_JPEG_DEC_DECODE_MODE_NORMAL = 0,
        SCE_JPEG_DEC_DECODE_MODE_MJPEG = 1
    }

    public enum SceJpegDecColorSpace
    {
        SCE_JPEG_DEC_COLOR_SPACE_UNKNOWN = 0,
        SCE_JPEG_DEC_COLOR_SPACE_YCC = 1,
        SCE_JPEG_DEC_COLOR_SPACE_GRAYSCALE = 2
    }

    public enum SceJpegDecPixelFormat
    {
        SCE_JPEG_DEC_PIXEL_FORMAT_R8G8B8A8 = 0,
        SCE_JPEG_DEC_PIXEL_FORMAT_B8G8R8A8 = 1,
        SCE_JPEG_DEC_PIXEL_FORMAT_Y8U8Y8V8 = 10,
        SCE_JPEG_DEC_PIXEL_FORMAT_Y8 = 11
    }

    // Returned for a picture that cannot be decoded.
    private const int ErrorNotAvailable = unchecked((int)0x80650101);

    // Size the caller allocates as decoder work memory. Kept small; the
    // stand-in never touches it.
    private const int WorkMemorySize = 64;

    // Placeholder handle so the caller sees a non-null handle and calls
    // Delete during its cleanup.
    private static readonly IntPtr DummyHandle = new IntPtr(1);

    public static int LoadModule()
    {
        return 0;
    }

    public static int UnloadModule()
    {
        return 0;
    }

    public static int QueryMemorySize(IntPtr param)
    {
        return WorkMemorySize;
    }

    public static int Create(IntPtr param, IntPtr memoryAddress, uint memorySize, ref IntPtr handle)
    {
        handle = DummyHandle;
        return 0;
    }

    public static int Delete(IntPtr handle)
    {
        return 0;
    }

    public static int ParseHeader(IntPtr param, IntPtr imageInfo, byte[] jpegMemAddr, uint jpegMemSize)
    {
        ClearImageInfo(imageInfo);
        try
        {
            var p = (SceJpegDecParseParam)Marshal.PtrToStructure(param, typeof(SceJpegDecParseParam));
            var j = new Jpeg(jpegMemAddr, (int)jpegMemSize);
            j.Read(true);
            int d = Math.Max(1, (int)p.downScale);
            var info = default(SceJpegDecImageInfo);
            info.imageWidth = (uint)j.W;
            info.imageHeight = (uint)j.H;
            info.outputImageWidth = (uint)((j.W + d - 1) / d);
            info.outputImageHeight = (uint)((j.H + d - 1) / d);
            info.coefficientMemSize = 1;
            Marshal.StructureToPtr(info, imageInfo, false);
            return 0;
        }
        catch (Exception) { return ErrorNotAvailable; }
    }

    public static int Decode(IntPtr handle, IntPtr param, IntPtr imageInfo, byte[] jpegMemAddr, uint jpegMemSize, byte[] imageMemAddr, uint imageMemSize)
    {
        try
        {
            var p = (SceJpegDecDecodeParam)Marshal.PtrToStructure(param, typeof(SceJpegDecDecodeParam));
            var j = new Jpeg(jpegMemAddr, (int)jpegMemSize);
            j.Read(false);
            int d = Math.Max(1, (int)p.downScale);
            int w = (j.W + d - 1) / d, h = (j.H + d - 1) / d, o = 0;
            bool gray = p.pixelFormat == (ushort)SceJpegDecPixelFormat.SCE_JPEG_DEC_PIXEL_FORMAT_Y8;
            bool bgra = p.pixelFormat == (ushort)SceJpegDecPixelFormat.SCE_JPEG_DEC_PIXEL_FORMAT_B8G8R8A8;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int Y = j.Sample(0, x * d, y * d);
                    if (gray) { imageMemAddr[o++] = (byte)Y; continue; }
                    int cb = j.N > 1 ? j.Sample(1, x * d, y * d) - 128 : 0;
                    int cr = j.N > 2 ? j.Sample(2, x * d, y * d) - 128 : 0;
                    byte r = Clamp(Y + 1.402 * cr);
                    byte g = Clamp(Y - 0.344136 * cb - 0.714136 * cr);
                    byte b = Clamp(Y + 1.772 * cb);
                    imageMemAddr[o++] = bgra ? b : r;
                    imageMemAddr[o++] = g;
                    imageMemAddr[o++] = bgra ? r : b;
                    imageMemAddr[o++] = (byte)p.alphaValue;
                }
            return 0;
        }
        catch (Exception) { return ErrorNotAvailable; }
    }

    private static byte Clamp(double v)
    {
        return (byte)(v < 0 ? 0 : v > 255 ? 255 : (int)(v + 0.5));
    }

    // Small managed decoder for baseline JPEG, which is what browsers produce.
    private sealed class Jpeg
    {
        private sealed class Comp
        {
            public int Id, H, V, Q, Dc, Ac, Pred, Stride;
            public byte[] Pix;
        }

        private sealed class Huff
        {
            public int[] Count = new int[17];
            public byte[] Values;
        }

        private static readonly int[] Zig = {
            0,1,8,16,9,2,3,10,17,24,32,25,18,11,4,5,12,19,26,33,40,48,41,34,27,20,13,6,7,14,21,28,
            35,42,49,56,57,50,43,36,29,22,15,23,30,37,44,51,58,59,52,45,38,31,39,46,53,60,61,54,47,55,62,63 };
        private static readonly double[] Cos = BuildCos();

        private readonly byte[] data;
        private readonly int len;
        private int pos, bits, bitCount, restart, hmax = 1, vmax = 1;
        private readonly int[][] quant = new int[4][];
        private readonly Huff[] dc = new Huff[4], ac = new Huff[4];
        private Comp[] comps;
        public int W, H, N;

        public Jpeg(byte[] d, int size)
        {
            data = d;
            len = Math.Min(size, d.Length);
        }

        private static double[] BuildCos()
        {
            var t = new double[64];
            for (int x = 0; x < 8; x++)
                for (int u = 0; u < 8; u++)
                    t[x * 8 + u] = (u == 0 ? Math.Sqrt(0.125) : 0.5) * Math.Cos((2 * x + 1) * u * Math.PI / 16);
            return t;
        }

        private int Byte()
        {
            if (pos >= len) throw new InvalidOperationException("truncated JPEG");
            return data[pos++];
        }

        private int Word()
        {
            int hi = Byte();
            return (hi << 8) | Byte();
        }

        public void Read(bool headerOnly)
        {
            if (Word() != 0xFFD8) throw new InvalidOperationException("not a JPEG");
            while (true)
            {
                if (Byte() != 0xFF) continue;
                int m = Byte();
                while (m == 0xFF) m = Byte();
                if (m == 0xD9) throw new InvalidOperationException("no image data");
                int end = Word() + pos - 2;
                if (m == 0xC0 || m == 0xC1)
                {
                    Byte();
                    H = Word();
                    W = Word();
                    N = Byte();
                    if (W <= 0 || H <= 0 || W > 4096 || H > 4096 || (N != 1 && N != 3))
                        throw new InvalidOperationException("unsupported size or colors");
                    comps = new Comp[N];
                    for (int i = 0; i < N; i++)
                    {
                        var c = comps[i] = new Comp();
                        c.Id = Byte();
                        int s = Byte();
                        c.H = N == 1 ? 1 : s >> 4;
                        c.V = N == 1 ? 1 : s & 15;
                        c.Q = Byte();
                        hmax = Math.Max(hmax, c.H);
                        vmax = Math.Max(vmax, c.V);
                    }
                    if (headerOnly) return;
                }
                else if (m >= 0xC2 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC)
                    throw new InvalidOperationException("only baseline JPEG is supported");
                else if (m == 0xDB)
                {
                    while (pos < end)
                    {
                        int t = Byte();
                        var q = quant[t & 3] = new int[64];
                        for (int i = 0; i < 64; i++) q[i] = (t >> 4) != 0 ? Word() : Byte();
                    }
                }
                else if (m == 0xC4)
                {
                    while (pos < end)
                    {
                        int t = Byte();
                        var h = new Huff();
                        int total = 0;
                        for (int i = 1; i <= 16; i++) total += h.Count[i] = Byte();
                        h.Values = new byte[total];
                        for (int i = 0; i < total; i++) h.Values[i] = (byte)Byte();
                        if ((t >> 4) == 0) dc[t & 3] = h; else ac[t & 3] = h;
                    }
                }
                else if (m == 0xDD) restart = Word();
                else if (m == 0xDA)
                {
                    int count = Byte();
                    if (comps == null || count != N) throw new InvalidOperationException("unsupported scan");
                    for (int i = 0; i < count; i++)
                    {
                        int id = Byte(), t = Byte();
                        foreach (var c in comps)
                            if (c.Id == id) { c.Dc = t >> 4; c.Ac = t & 15; }
                    }
                    pos = end;
                    Scan();
                    return;
                }
                pos = end;
            }
        }

        private int Bit()
        {
            if (bitCount == 0)
            {
                bits = Byte();
                if (bits == 0xFF && Byte() != 0) throw new InvalidOperationException("unexpected marker");
                bitCount = 8;
            }
            return (bits >> --bitCount) & 1;
        }

        private int Symbol(Huff h)
        {
            int code = 0, first = 0, index = 0;
            for (int l = 1; l <= 16; l++)
            {
                code |= Bit();
                if (code - first < h.Count[l]) return h.Values[index + code - first];
                index += h.Count[l];
                first = (first + h.Count[l]) << 1;
                code <<= 1;
            }
            throw new InvalidOperationException("bad Huffman code");
        }

        private int Value(int size)
        {
            int v = 0;
            for (int i = 0; i < size; i++) v = (v << 1) | Bit();
            return size > 0 && v < (1 << (size - 1)) ? v - (1 << size) + 1 : v;
        }

        private void Scan()
        {
            int mx = (W + 8 * hmax - 1) / (8 * hmax), my = (H + 8 * vmax - 1) / (8 * vmax), done = 0;
            foreach (var c in comps)
            {
                c.Stride = mx * c.H * 8;
                c.Pix = new byte[c.Stride * my * c.V * 8];
            }
            var block = new int[64];
            var tmp = new double[64];
            for (int y = 0; y < my; y++)
                for (int x = 0; x < mx; x++, done++)
                {
                    if (restart > 0 && done > 0 && done % restart == 0)
                    {
                        bitCount = 0;
                        pos += 2;
                        foreach (var c in comps) c.Pred = 0;
                    }
                    foreach (var c in comps)
                        for (int v = 0; v < c.V; v++)
                            for (int h = 0; h < c.H; h++)
                            {
                                Array.Clear(block, 0, 64);
                                var q = quant[c.Q];
                                c.Pred += Value(Symbol(dc[c.Dc]));
                                block[0] = c.Pred * q[0];
                                for (int k = 1; k < 64; k++)
                                {
                                    int rs = Symbol(ac[c.Ac]), size = rs & 15;
                                    if (size == 0)
                                    {
                                        if (rs != 0xF0) break;
                                        k += 15;
                                        continue;
                                    }
                                    k += rs >> 4;
                                    block[Zig[k]] = Value(size) * q[k];
                                }
                                Idct(block, tmp, c.Pix, (y * c.V + v) * 8 * c.Stride + (x * c.H + h) * 8, c.Stride);
                            }
                }
        }

        private static void Idct(int[] block, double[] tmp, byte[] pix, int at, int stride)
        {
            for (int v = 0; v < 8; v++)
                for (int x = 0; x < 8; x++)
                {
                    double s = 0;
                    for (int u = 0; u < 8; u++) s += Cos[x * 8 + u] * block[v * 8 + u];
                    tmp[v * 8 + x] = s;
                }
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    double s = 128;
                    for (int v = 0; v < 8; v++) s += Cos[y * 8 + v] * tmp[v * 8 + x];
                    pix[at + y * stride + x] = Clamp(s);
                }
        }

        public int Sample(int i, int x, int y)
        {
            var c = comps[i];
            return c.Pix[(y * c.V / vmax) * c.Stride + x * c.H / hmax];
        }
    }

    private static void ClearImageInfo(IntPtr imageInfo)
    {
        if (imageInfo != IntPtr.Zero)
        {
            Marshal.StructureToPtr(default(SceJpegDecImageInfo), imageInfo, false);
        }
    }
}
