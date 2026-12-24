using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.IO;

// ============================================================================
// V11.10.0 · LayeredSurface.cs
// 分层窗口逐像素 alpha 表面封装：GDI+ 先画到 Format32bppPArgb 后台位图，
// 每帧把 32bpp 预乘 alpha DIB 经 UpdateLayeredWindow 提交给窗口。
// 全局命名空间，C# 6 / net48 BCL；不使用 Math.Clamp / System.Text.Json / unsafe。
// ============================================================================

/// <summary>
/// 分层窗口 ULW 表面。一个实例绑定一个顶层窗口；<see cref="BeginFrame"/> 取回
/// GDI+ 绘图表面，<see cref="Present"/> 把后台位图拷入 DIB 并调用 UpdateLayeredWindow。
/// 同时缓存本帧逐像素 alpha 掩码，供 WM_NCHITTEST 做透明区点击穿透。
/// </summary>
public sealed class LayeredSurface : IDisposable
{
    private const int ULW_ALPHA = 0x00000002;
    private const int AC_SRC_OVER = 0x00;
    private const int AC_SRC_ALPHA = 0x01;
    private const int BI_RGB = 0;
    private const int DIB_RGB_COLORS = 0;

    private readonly IntPtr _hWnd;
    private IntPtr _hdst;   // 屏幕 DC（UpdateLayeredWindow 目标）
    private IntPtr _hmem;   // 兼容内存 DC
    private IntPtr _hbmp;   // 32bpp DIB 段
    private IntPtr _oldBmp; // 内存 DC 原选入位图
    private IntPtr _bits;   // DIB 位图像素指针
    private Bitmap _back;   // GDI+ 后台位图（预乘 alpha）
    private byte[] _alpha;  // 本帧 alpha 掩码（命中测试用）
    private byte[] _rowBuf; // 逐行拷贝缓冲
    private int _w;
    private int _h;
    private bool _disposed;

    /// <summary>表面宽（物理像素）。</summary>
    public int Width { get { return _w; } }
    /// <summary>表面高（物理像素）。</summary>
    public int Height { get { return _h; } }
    /// <summary>alpha 掩码是否已就绪（首帧 Present 后为 true）。</summary>
    public bool HitMaskReady { get { return _alpha != null; } }

    /// <summary>绑定目标窗口句柄。</summary>
    public LayeredSurface(IntPtr hWnd)
    {
        _hWnd = hWnd;
    }

    /// <summary>
    /// 开始一帧：确保后台位图 / DIB 尺寸与请求一致，返回 GDI+ 表面（调用方负责 Dispose）。
    /// 后台位图已清空为透明，绘制结果直接叠在透明底上。
    /// </summary>
    public Graphics BeginFrame(int width, int height)
    {
        EnsureSize(width, height);
        Graphics g = Graphics.FromImage(_back);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }

    /// <summary>
    /// 提交本帧到分层窗口：后台位图拷入 DIB，UpdateLayeredWindow 以 ULW_ALPHA +
    /// AC_SRC_ALPHA 上屏；pptDst 为窗口屏幕坐标，pptSrc 为源 DIB 的左上角。
    /// </summary>
    /// <param name="alpha01">整窗恒定不透明度 0..1（经 BLENDFUNCTION.SourceConstantAlpha 施加）。</param>
    public void Present(double alpha01)
    {
        if (_disposed || _back == null || _w <= 0 || _h <= 0) return;

        BitmapData bd = _back.LockBits(new Rectangle(0, 0, _w, _h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int stride = bd.Stride;
            if (_alpha == null || _alpha.Length != _w * _h) _alpha = new byte[_w * _h];
            int rowBytes = _w * 4;
            for (int y = 0; y < _h; y++)
            {
                IntPtr srcRow = IntPtr.Add(bd.Scan0, y * stride);
                IntPtr dstRow = IntPtr.Add(_bits, y * rowBytes);
                Marshal.Copy(srcRow, _rowBuf, 0, rowBytes);
                Marshal.Copy(_rowBuf, 0, dstRow, rowBytes);
                int baseIdx = y * _w;
                for (int x = 0; x < _w; x++) _alpha[baseIdx + x] = _rowBuf[x * 4 + 3];
            }
        }
        finally
        {
            _back.UnlockBits(bd);
        }

        byte constAlpha = (byte)(255.0 * Clamp01(alpha01));
        var size = new SIZE { cx = _w, cy = _h };
        var blend = new BLENDFUNCTION
        {
            BlendOp = AC_SRC_OVER,
            BlendFlags = 0,
            SourceConstantAlpha = constAlpha,
            AlphaFormat = AC_SRC_ALPHA
        };
        RECT wr;
        GetWindowRect(_hWnd, out wr);
        POINT dst = new POINT { x = wr.Left, y = wr.Top };
        // 显式传入源原点。本机传 NULL 时 ULW 返回成功，但窗口为空且无法命中。
        POINT src = new POINT { x = 0, y = 0 };
        UpdateLayeredWindow(_hWnd, _hdst, ref dst, ref size, _hmem, ref src,
            0, ref blend, ULW_ALPHA);
    }

    /// <summary>
    /// 命中测试：客户区坐标 (x, y) 处本帧 alpha 是否达到阈值。越界返回 false。
    /// </summary>
    public bool HitTest(int x, int y, byte threshold)
    {
        if (_alpha == null || x < 0 || y < 0 || x >= _w || y >= _h) return false;
        return _alpha[y * _w + x] >= threshold;
    }

    private void EnsureSize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == _w && height == _h && _back != null && _hbmp != IntPtr.Zero) return;

        FreeDib();
        _w = width;
        _h = height;
        _back = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb);
        _rowBuf = new byte[_w * 4];

        _hdst = GetDC(IntPtr.Zero);
        _hmem = CreateCompatibleDC(_hdst);
        var bmi = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
            biWidth = _w,
            biHeight = -_h, // 负值 = 自上而下 DIB 行序，与 GDI+ 后台位图一致
            biPlanes = 1,
            biBitCount = 32,
            biCompression = BI_RGB,
            biSizeImage = 0,
            biXPelsPerMeter = 0,
            biYPelsPerMeter = 0,
            biClrUsed = 0,
            biClrImportant = 0
        };
        _hbmp = CreateDIBSection(_hmem, ref bmi, DIB_RGB_COLORS, out _bits, IntPtr.Zero, 0);
        _oldBmp = SelectObject(_hmem, _hbmp);
        _alpha = null;
    }

    private void FreeDib()
    {
        if (_hmem != IntPtr.Zero)
        {
            if (_oldBmp != IntPtr.Zero) SelectObject(_hmem, _oldBmp);
            DeleteDC(_hmem);
            _hmem = IntPtr.Zero;
        }
        if (_hbmp != IntPtr.Zero) { DeleteObject(_hbmp); _hbmp = IntPtr.Zero; }
        if (_hdst != IntPtr.Zero) { ReleaseDC(IntPtr.Zero, _hdst); _hdst = IntPtr.Zero; }
        _bits = IntPtr.Zero;
        _oldBmp = IntPtr.Zero;
        if (_back != null) { try { _back.Dispose(); } catch { } _back = null; }
    }

    private static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

    /// <summary>释放 DIB / DC / 后台位图。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        FreeDib();
        _alpha = null;
        _rowBuf = null;
    }

    // ---------------------------------------------------------------- Win32

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hDC, ref BITMAPINFOHEADER bmi,
        uint dwUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hDC);
    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst,
        ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx; public int cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x, y; }
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }
}
