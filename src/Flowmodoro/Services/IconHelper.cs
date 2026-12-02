using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Color = System.Drawing.Color;
using Pen = System.Drawing.Pen;

namespace Flowmodoro.Services;

public static class IconHelper
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static Icon? _cachedIcon;
    private static ImageSource? _cachedWindowIcon;

    public static Icon GetAppIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        using var bitmap = RenderLogoBitmap(64);
        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            _cachedIcon = (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
        return _cachedIcon;
    }

    public static ImageSource GetWindowIconSource()
    {
        if (_cachedWindowIcon != null) return _cachedWindowIcon;

        using var bitmap = RenderLogoBitmap(128);
        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Png);
        ms.Position = 0;

        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();

        _cachedWindowIcon = bi;
        return _cachedWindowIcon;
    }

    public static Bitmap RenderLogoBitmap(int size)
    {
        var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Color.Transparent);

        float scale = size / 40f;
        float center = 20f * scale;

        // 1. Warm Washi Paper circular disc (#F4EEE3) right inside the Enso ring so the icon silhouette is a clean circle
        float ensoRadius = 15.2f * scale;
        float ensoStroke = Math.Max(2.4f, 3.6f * scale);
        float discRadius = ensoRadius + (ensoStroke * 0.45f);

        using (var paperBrush = new SolidBrush(Color.FromArgb(255, 244, 238, 227))) // #F4EEE3 PaperColor
        {
            g.FillEllipse(
                paperBrush,
                center - discRadius,
                center - discRadius,
                discRadius * 2f,
                discRadius * 2f);
        }

        // 2. Outer Sumi Ink Enso open circle (#1D1A16) with gap at top-left (10:30 - 12:00)
        using (var inkPen = new Pen(Color.FromArgb(255, 29, 26, 22), ensoStroke)) // #1D1A16 InkColor
        {
            inkPen.StartCap = LineCap.Round;
            inkPen.EndCap = LineCap.Round;
            g.DrawArc(
                inkPen,
                center - ensoRadius,
                center - ensoRadius,
                ensoRadius * 2f,
                ensoRadius * 2f,
                -88f,
                302f);
        }

        // 3. Center tilted (-8 deg) Vermilion Hanko Seal (#D2482A) rounded square
        float sealSize = 12.0f * scale;
        float sealRadius = 3.0f * scale;

        var state = g.Save();
        g.TranslateTransform(center, center);
        g.RotateTransform(-8f);
        using (var sealPath = CreateRoundedRectPath(-sealSize / 2f, -sealSize / 2f, sealSize, sealSize, sealRadius))
        using (var sealBrush = new SolidBrush(Color.FromArgb(255, 210, 72, 42))) // #D2482A SealColor
        {
            g.FillPath(sealBrush, sealPath);
        }
        g.Restore(state);

        return bitmap;
    }

    public static void WriteMultiResIcoFile(string icoFilePath)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var frameBuffers = new byte[sizes.Length][];

        for (int i = 0; i < sizes.Length; i++)
        {
            using var bmp = RenderLogoBitmap(sizes[i]);
            if (sizes[i] >= 256)
            {
                using var ms = new MemoryStream();
                bmp.Save(ms, ImageFormat.Png);
                frameBuffers[i] = ms.ToArray();
            }
            else
            {
                frameBuffers[i] = ConvertBitmapToIcoDib(bmp);
            }
        }

        using var fs = new FileStream(icoFilePath, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);

        // ICONDIR header
        bw.Write((ushort)0); // Reserved
        bw.Write((ushort)1); // Type: 1 = ICO
        bw.Write((ushort)sizes.Length); // Image count

        int dataOffset = 6 + (sizes.Length * 16);
        for (int i = 0; i < sizes.Length; i++)
        {
            int s = sizes[i];
            byte dim = s >= 256 ? (byte)0 : (byte)s;
            bw.Write(dim); // Width
            bw.Write(dim); // Height
            bw.Write((byte)0); // Color palette
            bw.Write((byte)0); // Reserved
            bw.Write((ushort)1); // Color planes
            bw.Write((ushort)32); // Bits per pixel
            bw.Write(frameBuffers[i].Length); // Size of image data
            bw.Write(dataOffset); // Offset of image data
            dataOffset += frameBuffers[i].Length;
        }

        for (int i = 0; i < sizes.Length; i++)
        {
            bw.Write(frameBuffers[i]);
        }
    }

    private static byte[] ConvertBitmapToIcoDib(Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int xorStride = w * 4;
        int andStride = ((w + 31) / 32) * 4;

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // BITMAPINFOHEADER (40 bytes)
        bw.Write(40u); // biSize
        bw.Write(w); // biWidth
        bw.Write(h * 2); // biHeight (XOR + AND combined height)
        bw.Write((ushort)1); // biPlanes
        bw.Write((ushort)32); // biBitCount
        bw.Write(0u); // biCompression (BI_RGB)
        bw.Write((uint)(xorStride * h + andStride * h)); // biSizeImage
        bw.Write(0); // biXPelsPerMeter
        bw.Write(0); // biYPelsPerMeter
        bw.Write(0u); // biClrUsed
        bw.Write(0u); // biClrImportant

        // Write bottom-up BGRA XOR mask
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            byte[] row = new byte[xorStride];
            for (int y = h - 1; y >= 0; y--)
            {
                IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(rowPtr, row, 0, xorStride);
                bw.Write(row);
            }

            // Write bottom-up 1-bpp AND mask (1 = transparent when alpha == 0)
            byte[] andRow = new byte[andStride];
            for (int y = h - 1; y >= 0; y--)
            {
                Array.Clear(andRow, 0, andRow.Length);
                IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(rowPtr, row, 0, xorStride);
                for (int x = 0; x < w; x++)
                {
                    byte alpha = row[x * 4 + 3];
                    if (alpha == 0)
                    {
                        andRow[x / 8] |= (byte)(0x80 >> (x % 8));
                    }
                }
                bw.Write(andRow);
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }

        return ms.ToArray();
    }

    private static GraphicsPath CreateRoundedRectPath(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2f;
        if (d > width) d = width;
        if (d > height) d = height;

        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

