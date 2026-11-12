using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace CapturaTela.Services
{
    /// <summary>
    /// Captura todos os monitores (tela virtual) em pixels físicos,
    /// usando GDI. Com DPI por monitor (app.manifest), as medidas
    /// são as reais, mesmo com escalas diferentes entre monitores.
    /// </summary>
    public static class ScreenCapture
    {
        private const int SrcCopy = 0x00CC0020;
        private const int CaptureBlt = 0x40000000;

        private const int SmXVirtualScreen = 76;
        private const int SmYVirtualScreen = 77;
        private const int SmCxVirtualScreen = 78;
        private const int SmCyVirtualScreen = 79;


        /// <summary>
        /// Retorna a imagem da tela virtual e, em <paramref name="bounds"/>,
        /// a posição dela (a origem pode ser negativa com monitores à
        /// esquerda/acima do principal).
        /// </summary>
        public static BitmapSource CaptureVirtualScreen(
            out Int32Rect bounds)
        {
            int x = GetSystemMetrics(SmXVirtualScreen);
            int y = GetSystemMetrics(SmYVirtualScreen);
            int width = GetSystemMetrics(SmCxVirtualScreen);
            int height = GetSystemMetrics(SmCyVirtualScreen);

            if (width <= 0 || height <= 0)
                throw new InvalidOperationException("Não foi possível identificar os monitores.");

            bounds =
                new Int32Rect(x, y, width, height);

            return CaptureRect(x, y, width, height);
        }


        /// <summary>Captura só uma região da tela (ex.: um monitor), em pixels físicos.</summary>
        public static BitmapSource CaptureRegion(
            Int32Rect region)
        {
            return CaptureRect(region.X, region.Y, region.Width, region.Height);
        }


        private static BitmapSource CaptureRect(
            int x,
            int y,
            int width,
            int height)
        {
            IntPtr screenDc =
                GetDC(IntPtr.Zero);

            if (screenDc == IntPtr.Zero)
                throw new InvalidOperationException("Não foi possível acessar a tela.");

            IntPtr memoryDc = IntPtr.Zero;
            IntPtr bitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;

            try
            {
                memoryDc =
                    CreateCompatibleDC(screenDc);

                if (memoryDc == IntPtr.Zero)
                    throw new InvalidOperationException("Não foi possível preparar a captura.");

                bitmap =
                    CreateCompatibleBitmap(screenDc, width, height);

                if (bitmap == IntPtr.Zero)
                    throw new InvalidOperationException("Não foi possível criar a imagem.");

                oldBitmap =
                    SelectObject(memoryDc, bitmap);

                if (!BitBlt(memoryDc, 0, 0, width, height, screenDc, x, y, SrcCopy | CaptureBlt))
                    throw new InvalidOperationException("O Windows não conseguiu capturar a tela.");

                // Lê os pixels direto (bem mais rápido que a conversão
                // padrão do WPF em telas grandes)
                SelectObject(memoryDc, oldBitmap);
                oldBitmap = IntPtr.Zero;

                BITMAPINFOHEADER header =
                    new BITMAPINFOHEADER
                    {
                        biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                        biWidth = width,
                        biHeight = -height,   // de cima para baixo
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = 0     // BI_RGB
                    };

                int stride = width * 4;
                byte[] pixels = new byte[stride * height];

                if (GetDIBits(memoryDc, bitmap, 0, (uint)height, pixels, ref header, 0) == 0)
                    throw new InvalidOperationException("O Windows não conseguiu ler a imagem da tela.");

                BitmapSource image =
                    BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, pixels, stride);

                image.Freeze();

                return image;
            }
            finally
            {
                if (memoryDc != IntPtr.Zero && oldBitmap != IntPtr.Zero)
                    SelectObject(memoryDc, oldBitmap);

                if (bitmap != IntPtr.Zero)
                    DeleteObject(bitmap);

                if (memoryDc != IntPtr.Zero)
                    DeleteDC(memoryDc);

                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }


        /// <summary>
        /// Recorta uma área (coordenadas absolutas da tela) da imagem
        /// da tela virtual. Retorna null se a área estiver fora.
        /// </summary>
        public static BitmapSource? Crop(
            BitmapSource desktop,
            Int32Rect desktopBounds,
            Int32Rect area)
        {
            int x = area.X - desktopBounds.X;
            int y = area.Y - desktopBounds.Y;

            int left = Math.Clamp(x, 0, desktop.PixelWidth);
            int top = Math.Clamp(y, 0, desktop.PixelHeight);
            int right = Math.Clamp(x + area.Width, 0, desktop.PixelWidth);
            int bottom = Math.Clamp(y + area.Height, 0, desktop.PixelHeight);

            if (right - left < 2 || bottom - top < 2)
                return null;

            CroppedBitmap cropped =
                new CroppedBitmap(
                    desktop,
                    new Int32Rect(left, top, right - left, bottom - top)
                );

            cropped.Freeze();

            return cropped;
        }


        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr hdc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr src, int xSrc, int ySrc, int rop);
    }
}
