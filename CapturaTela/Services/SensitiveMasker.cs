using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CapturaTela.Services
{
    /// <summary>
    /// Aplica o mosaico direto numa imagem, nas áreas com dados
    /// sensíveis encontrados pelo OCR (CPF, CNPJ, e-mail, telefone e
    /// cartão). Usado no gravador de passos, em todos os prints de
    /// uma vez.
    /// </summary>
    public static class SensitiveMasker
    {
        // Mesmos níveis do editor: divisor, bloco mínimo, bloco máximo
        private static readonly (int Divisor, int Min, int Max, bool Single)[] Levels =
        {
            (5, 6, 16, false),          // Leve
            (3, 10, 32, false),         // Médio
            (2, 16, 48, false),         // Forte
            (1, 1, int.MaxValue, true)  // Máximo
        };


        public static async Task<(BitmapSource Image, List<SensitiveMatch> Matches)> MaskAsync(
            BitmapSource image,
            int levelIndex)
        {
            List<OcrLineInfo> lines =
                await OcrService.RecognizeWordsAsync(image);

            List<SensitiveMatch> matches =
                SensitiveDataDetector.Find(lines);

            if (matches.Count == 0)
                return (image, matches);

            return (ApplyMosaic(image, matches.Select(m => m.Bounds), levelIndex), matches);
        }


        public static BitmapSource ApplyMosaic(
            BitmapSource image,
            IEnumerable<Rect> areas,
            int levelIndex)
        {
            var level =
                Levels[Math.Clamp(levelIndex, 0, Levels.Length - 1)];

            BitmapSource bgra =
                image.Format == PixelFormats.Bgra32
                    ? image
                    : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);

            int width = bgra.PixelWidth;
            int height = bgra.PixelHeight;
            int stride = width * 4;

            byte[] pixels = new byte[stride * height];
            bgra.CopyPixels(pixels, stride, 0);

            foreach (Rect area in areas)
            {
                Rect padded = area;
                padded.Inflate(4, 3);

                int x0 = Math.Clamp((int)Math.Floor(padded.Left), 0, width - 1);
                int y0 = Math.Clamp((int)Math.Floor(padded.Top), 0, height - 1);
                int x1 = Math.Clamp((int)Math.Ceiling(padded.Right), x0 + 1, width);
                int y1 = Math.Clamp((int)Math.Ceiling(padded.Bottom), y0 + 1, height);

                int w = x1 - x0;
                int h = y1 - y0;

                int block =
                    level.Single
                        ? Math.Max(w, h)
                        : Math.Clamp(Math.Min(w, h) / level.Divisor, level.Min, level.Max);

                for (int by = 0; by < h; by += block)
                {
                    int bh = Math.Min(block, h - by);

                    for (int bx = 0; bx < w; bx += block)
                    {
                        int bw = Math.Min(block, w - bx);

                        long b = 0, g = 0, r = 0;

                        for (int y = 0; y < bh; y++)
                        {
                            int row = (y0 + by + y) * stride + (x0 + bx) * 4;

                            for (int x = 0; x < bw; x++)
                            {
                                int i = row + x * 4;
                                b += pixels[i];
                                g += pixels[i + 1];
                                r += pixels[i + 2];
                            }
                        }

                        int count = bw * bh;
                        byte ab = (byte)(b / count), ag = (byte)(g / count), ar = (byte)(r / count);

                        for (int y = 0; y < bh; y++)
                        {
                            int row = (y0 + by + y) * stride + (x0 + bx) * 4;

                            for (int x = 0; x < bw; x++)
                            {
                                int i = row + x * 4;
                                pixels[i] = ab;
                                pixels[i + 1] = ag;
                                pixels[i + 2] = ar;
                                pixels[i + 3] = 255;
                            }
                        }
                    }
                }
            }

            BitmapSource result =
                BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);

            result.Freeze();

            return result;
        }
    }
}
