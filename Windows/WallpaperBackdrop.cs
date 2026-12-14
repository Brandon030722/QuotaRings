using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace QuotaRings
{
    // 桌面壁纸实时降采样、多遍分离模糊与多屏缓存引擎（为超大圆角液态玻璃提供背景透光采样）
    internal static class WallpaperBackdrop
    {
        private const int SpiGetDeskWallpaper = 0x0073;
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, BitmapSource> Cache = new Dictionary<string, BitmapSource>();
        private static readonly List<WeakReference<GlassSurface>> Surfaces = new List<WeakReference<GlassSurface>>();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SystemParametersInfoW(int uiAction, int uiParam, StringBuilder pvParam, int fWinIni);

        static WallpaperBackdrop()
        {
            try
            {
                SystemEvents.UserPreferenceChanged += delegate (object sender, UserPreferenceChangedEventArgs e)
                {
                    if (e.Category == UserPreferenceCategory.Desktop ||
                        e.Category == UserPreferenceCategory.Color ||
                        e.Category == UserPreferenceCategory.General)
                    {
                        InvalidateAll();
                    }
                };
                SystemEvents.DisplaySettingsChanged += delegate { InvalidateAll(); };
            }
            catch (Exception) { }
        }

        public static void RegisterSurface(GlassSurface surface)
        {
            if (surface == null) return;
            lock (Gate)
            {
                CleanupDeadSurfaces();
                Surfaces.Add(new WeakReference<GlassSurface>(surface));
            }
        }

        public static void InvalidateAll()
        {
            List<GlassSurface> alive = new List<GlassSurface>();
            lock (Gate)
            {
                Cache.Clear();
                for (int i = Surfaces.Count - 1; i >= 0; i--)
                {
                    GlassSurface target;
                    if (Surfaces[i].TryGetTarget(out target)) alive.Add(target);
                    else Surfaces.RemoveAt(i);
                }
            }
            foreach (GlassSurface surface in alive)
            {
                try
                {
                    var dispatcher = surface.Dispatcher;
                    if (dispatcher != null && !dispatcher.HasShutdownStarted)
                        dispatcher.BeginInvoke(new Action(surface.InvalidateBackdrop));
                }
                catch (Exception) { }
            }
        }

        private static void CleanupDeadSurfaces()
        {
            for (int i = Surfaces.Count - 1; i >= 0; i--)
            {
                GlassSurface target;
                if (!Surfaces[i].TryGetTarget(out target)) Surfaces.RemoveAt(i);
            }
        }

        public static BitmapSource GetForScreen(System.Windows.Forms.Screen screen)
        {
            var actualScreen = screen ?? System.Windows.Forms.Screen.PrimaryScreen;
            Rectangle sb = actualScreen != null ? actualScreen.Bounds : new Rectangle(0, 0, 1920, 1080);
            int screenW = Math.Max(1, sb.Width);
            int screenH = Math.Max(1, sb.Height);

            string wallpaperPath = ResolveWallpaperPath();
            long writeTicks = 0;
            if (!string.IsNullOrEmpty(wallpaperPath))
            {
                try { writeTicks = File.GetLastWriteTimeUtc(wallpaperPath).Ticks; }
                catch (Exception) { writeTicks = 0; }
            }

            string style, tile;
            System.Drawing.Color bgColor;
            ReadDesktopSettings(out style, out tile, out bgColor);

            string key = string.Join("|",
                wallpaperPath ?? string.Empty,
                writeTicks.ToString(),
                style,
                tile,
                bgColor.ToArgb().ToString(),
                screenW.ToString(),
                screenH.ToString());

            lock (Gate)
            {
                BitmapSource cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
            }

            int targetW = Math.Max(240, Math.Min(480, screenW / 4));
            int targetH = Math.Max(135, (int)Math.Round(targetW * (double)screenH / screenW));
            byte[] pixels = RenderBlurredWallpaper(wallpaperPath, style, tile, bgColor, screenW, screenH, targetW, targetH);

            BitmapSource result = BitmapSource.Create(targetW, targetH, 96, 96, PixelFormats.Bgra32, null, pixels, targetW * 4);
            result.Freeze();

            lock (Gate)
            {
                if (Cache.Count >= 16) Cache.Clear();
                Cache[key] = result;
            }
            return result;
        }

        private static string ResolveWallpaperPath()
        {
            try
            {
                var buffer = new StringBuilder(520);
                if (SystemParametersInfoW(SpiGetDeskWallpaper, buffer.Capacity, buffer, 0))
                {
                    string candidate = buffer.ToString().TrimEnd('\0').Trim();
                    if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate)) return candidate;
                }
            }
            catch (Exception) { }

            try
            {
                string transcoded = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
                if (File.Exists(transcoded)) return transcoded;
            }
            catch (Exception) { }
            return null;
        }

        private static void ReadDesktopSettings(out string style, out string tile, out System.Drawing.Color bgColor)
        {
            style = "10";
            tile = "0";
            bgColor = System.Drawing.Color.FromArgb(255, 14, 24, 38);
            try
            {
                using (RegistryKey desktop = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    if (desktop != null)
                    {
                        object s = desktop.GetValue("WallpaperStyle");
                        object t = desktop.GetValue("TileWallpaper");
                        if (s != null) style = s.ToString().Trim();
                        if (t != null) tile = t.ToString().Trim();
                    }
                }
            }
            catch (Exception) { }

            try
            {
                using (RegistryKey colors = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors"))
                {
                    string raw = colors != null ? colors.GetValue("Background") as string : null;
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        string[] parts = raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        int r, g, b;
                        if (parts.Length >= 3 &&
                            int.TryParse(parts[0], out r) &&
                            int.TryParse(parts[1], out g) &&
                            int.TryParse(parts[2], out b))
                        {
                            bgColor = System.Drawing.Color.FromArgb(255, ClampByte(r), ClampByte(g), ClampByte(b));
                        }
                    }
                }
            }
            catch (Exception) { }
        }

        private static byte[] RenderBlurredWallpaper(
            string path, string style, string tile, System.Drawing.Color bg,
            int screenW, int screenH, int targetW, int targetH)
        {
            byte[] raw = new byte[targetW * targetH * 4];
            try
            {
                using (var canvas = new Bitmap(targetW, targetH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(canvas))
                    {
                        g.Clear(bg);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                        bool drewImage = false;
                        if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        {
                            try
                            {
                                byte[] bytes;
                                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                                {
                                    bytes = new byte[fs.Length];
                                    int offset = 0;
                                    while (offset < bytes.Length)
                                    {
                                        int read = fs.Read(bytes, offset, bytes.Length - offset);
                                        if (read <= 0) break;
                                        offset += read;
                                    }
                                    if (offset < bytes.Length) Array.Resize(ref bytes, offset);
                                }
                                using (var ms = new MemoryStream(bytes))
                                using (var img = Image.FromStream(ms))
                                {
                                    DrawWallpaperWithStyle(g, img, style, tile, screenW, screenH, targetW, targetH);
                                    drewImage = true;
                                }
                            }
                            catch (Exception) { drewImage = false; }
                        }

                        if (!drewImage) DrawFallbackBackdrop(g, targetW, targetH);
                    }

                    var rect = new Rectangle(0, 0, targetW, targetH);
                    BitmapData data = canvas.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    try
                    {
                        int stride = Math.Abs(data.Stride);
                        int rowBytes = targetW * 4;
                        if (stride == rowBytes)
                        {
                            Marshal.Copy(data.Scan0, raw, 0, raw.Length);
                        }
                        else
                        {
                            for (int y = 0; y < targetH; y++)
                            {
                                IntPtr rowPtr = new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride);
                                Marshal.Copy(rowPtr, raw, y * rowBytes, rowBytes);
                            }
                        }
                    }
                    finally
                    {
                        canvas.UnlockBits(data);
                    }
                }
            }
            catch (Exception)
            {
                FillSolidGradientFallback(raw, targetW, targetH);
            }

            int radius = Math.Max(7, targetW / 40);
            byte[] blurred = BoxBlurBgra(raw, targetW, targetH, radius, 3);
            BoostVibrance(blurred, 1.12);
            return blurred;
        }

        private static void DrawWallpaperWithStyle(
            Graphics g, Image img, string style, string tile,
            int screenW, int screenH, int targetW, int targetH)
        {
            int iw = Math.Max(1, img.Width);
            int ih = Math.Max(1, img.Height);

            if (style == "2")
            {
                g.DrawImage(img, new Rectangle(0, 0, targetW, targetH));
                return;
            }

            if (style == "6")
            {
                double scale = Math.Min((double)targetW / iw, (double)targetH / ih);
                float dw = (float)(iw * scale);
                float dh = (float)(ih * scale);
                g.DrawImage(img, (targetW - dw) / 2f, (targetH - dh) / 2f, dw, dh);
                return;
            }

            if (style == "0")
            {
                double scaleX = (double)targetW / Math.Max(1, screenW);
                double scaleY = (double)targetH / Math.Max(1, screenH);
                float dw = Math.Max(1f, (float)(iw * scaleX));
                float dh = Math.Max(1f, (float)(ih * scaleY));
                if (tile == "1")
                {
                    for (float y = 0; y < targetH; y += dh)
                        for (float x = 0; x < targetW; x += dw)
                            g.DrawImage(img, x, y, dw, dh);
                }
                else
                {
                    g.DrawImage(img, (targetW - dw) / 2f, (targetH - dh) / 2f, dw, dh);
                }
                return;
            }

            // "10" (填充 Fill)、"22" (跨区 Span) 及其他默认样式：等比放大居中铺满画布
            double fillScale = Math.Max((double)targetW / iw, (double)targetH / ih);
            float fw = (float)(iw * fillScale);
            float fh = (float)(ih * fillScale);
            g.DrawImage(img, (targetW - fw) / 2f, (targetH - fh) / 2f, fw, fh);
        }

        private static void DrawFallbackBackdrop(Graphics g, int w, int h)
        {
            using (var grad = new System.Drawing.Drawing2D.LinearGradientBrush(
                new Rectangle(0, 0, w, h),
                System.Drawing.Color.FromArgb(255, 16, 40, 68),
                System.Drawing.Color.FromArgb(255, 22, 68, 98),
                32f))
            {
                g.FillRectangle(grad, 0, 0, w, h);
            }
            using (var glow = new System.Drawing.Drawing2D.LinearGradientBrush(
                new Rectangle(0, 0, w, h),
                System.Drawing.Color.FromArgb(110, 48, 128, 178),
                System.Drawing.Color.FromArgb(0, 12, 30, 52),
                125f))
            {
                g.FillEllipse(glow, -w * 0.1f, h * 0.25f, w * 0.9f, h * 0.95f);
            }
        }

        private static void FillSolidGradientFallback(byte[] dst, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                double ty = h > 1 ? (double)y / (h - 1) : 0;
                for (int x = 0; x < w; x++)
                {
                    double tx = w > 1 ? (double)x / (w - 1) : 0;
                    int idx = (y * w + x) * 4;
                    dst[idx + 0] = ClampByte((int)Math.Round(68 + 42 * tx + 24 * ty));
                    dst[idx + 1] = ClampByte((int)Math.Round(38 + 26 * tx + 22 * ty));
                    dst[idx + 2] = ClampByte((int)Math.Round(18 + 14 * tx + 10 * ty));
                    dst[idx + 3] = 255;
                }
            }
        }

        // 三遍分离滑动窗口盒式模糊，边缘夹紧取样不产生黑边，Alpha 统一输出为 255
        internal static byte[] BoxBlurBgra(byte[] src, int width, int height, int radius, int passes)
        {
            if (src == null || width <= 0 || height <= 0) return src;
            int expected = width * height * 4;
            if (src.Length < expected) return src;
            if (radius <= 0 || passes <= 0)
            {
                byte[] copy = new byte[expected];
                Buffer.BlockCopy(src, 0, copy, 0, expected);
                return copy;
            }

            byte[] current = new byte[expected];
            Buffer.BlockCopy(src, 0, current, 0, expected);
            byte[] temp = new byte[expected];
            int div = radius * 2 + 1;
            int half = div >> 1;

            for (int p = 0; p < passes; p++)
            {
                // 水平方向模糊
                for (int y = 0; y < height; y++)
                {
                    int rowBase = y * width * 4;
                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sx = k < 0 ? 0 : (k >= width ? width - 1 : k);
                        int si = rowBase + sx * 4;
                        sumB += current[si + 0];
                        sumG += current[si + 1];
                        sumR += current[si + 2];
                    }

                    for (int x = 0; x < width; x++)
                    {
                        int di = rowBase + x * 4;
                        temp[di + 0] = (byte)((sumB + half) / div);
                        temp[di + 1] = (byte)((sumG + half) / div);
                        temp[di + 2] = (byte)((sumR + half) / div);
                        temp[di + 3] = 255;

                        int leftX = x - radius;
                        if (leftX < 0) leftX = 0;
                        int rightX = x + radius + 1;
                        if (rightX >= width) rightX = width - 1;
                        int li = rowBase + leftX * 4;
                        int ri = rowBase + rightX * 4;
                        sumB += current[ri + 0] - current[li + 0];
                        sumG += current[ri + 1] - current[li + 1];
                        sumR += current[ri + 2] - current[li + 2];
                    }
                }

                // 垂直方向模糊
                int rowStride = width * 4;
                for (int x = 0; x < width; x++)
                {
                    int colOffset = x * 4;
                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sy = k < 0 ? 0 : (k >= height ? height - 1 : k);
                        int si = sy * rowStride + colOffset;
                        sumB += temp[si + 0];
                        sumG += temp[si + 1];
                        sumR += temp[si + 2];
                    }

                    for (int y = 0; y < height; y++)
                    {
                        int di = y * rowStride + colOffset;
                        current[di + 0] = (byte)((sumB + half) / div);
                        current[di + 1] = (byte)((sumG + half) / div);
                        current[di + 2] = (byte)((sumR + half) / div);
                        current[di + 3] = 255;

                        int topY = y - radius;
                        if (topY < 0) topY = 0;
                        int botY = y + radius + 1;
                        if (botY >= height) botY = height - 1;
                        int ti = topY * rowStride + colOffset;
                        int bi = botY * rowStride + colOffset;
                        sumB += temp[bi + 0] - temp[ti + 0];
                        sumG += temp[bi + 1] - temp[ti + 1];
                        sumR += temp[bi + 2] - temp[ti + 2];
                    }
                }
            }
            return current;
        }

        private static void BoostVibrance(byte[] bgra, double saturationFactor)
        {
            for (int i = 0; i < bgra.Length; i += 4)
            {
                double b = bgra[i + 0];
                double g = bgra[i + 1];
                double r = bgra[i + 2];
                double lum = 0.114 * b + 0.587 * g + 0.299 * r;
                bgra[i + 0] = ClampByte((int)Math.Round(lum + (b - lum) * saturationFactor));
                bgra[i + 1] = ClampByte((int)Math.Round(lum + (g - lum) * saturationFactor));
                bgra[i + 2] = ClampByte((int)Math.Round(lum + (r - lum) * saturationFactor));
                bgra[i + 3] = 255;
            }
        }

        private static byte ClampByte(int value)
        {
            return value <= 0 ? (byte)0 : value >= 255 ? (byte)255 : (byte)value;
        }
    }
}
