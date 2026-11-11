using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

/*
 * Windows.Graphics.Imaging tem classes com o mesmo nome das do WPF
 * (BitmapDecoder, BitmapFrame...). Por isso usamos aliases em vez de
 * importar o namespace inteiro.
 */
using BitmapAlphaMode = Windows.Graphics.Imaging.BitmapAlphaMode;
using BitmapPixelFormat = Windows.Graphics.Imaging.BitmapPixelFormat;
using SoftwareBitmap = Windows.Graphics.Imaging.SoftwareBitmap;
using WinBitmapDecoder = Windows.Graphics.Imaging.BitmapDecoder;

namespace CapturaTela.Services
{
    /// <summary>
    /// Reconhecimento de texto usando o OCR nativo do Windows
    /// (Windows.Media.Ocr). Não depende de bibliotecas externas
    /// nem de internet: usa os pacotes de idioma instalados.
    /// </summary>
    /// <summary>Palavra reconhecida e sua posição (pixels da imagem original).</summary>
    public sealed record OcrWordInfo(string Text, System.Windows.Rect Bounds);

    /// <summary>Linha reconhecida, com as palavras na ordem.</summary>
    public sealed record OcrLineInfo(IReadOnlyList<OcrWordInfo> Words);


    public static class OcrService
    {
        /*
         * Capturas pequenas (ex.: um botão ou uma linha de texto)
         * são ampliadas antes do reconhecimento. Texto com poucos
         * pixels de altura é reconhecido muito melhor assim.
         */
        private const int SmallImageThreshold = 1000;

        private const double SmallImageScale = 2.0;


        // =====================================================
        // EXTRAIR TEXTO
        // =====================================================

        public static async Task<string> ExtractTextAsync(
            BitmapSource image)
        {
            var (result, _) =
                await RecognizeAsync(image);

            return string.Join(
                Environment.NewLine,
                result.Lines.Select(line => line.Text)
            ).Trim();
        }


        /// <summary>
        /// Reconhece o texto e devolve cada palavra com a posição,
        /// já nas coordenadas da imagem recebida.
        /// </summary>
        public static async Task<List<OcrLineInfo>> RecognizeWordsAsync(
            BitmapSource image)
        {
            var (result, scale) =
                await RecognizeAsync(image);

            return result.Lines
                .Select(line => new OcrLineInfo(
                    line.Words
                        .Select(word => new OcrWordInfo(
                            word.Text,
                            new System.Windows.Rect(
                                word.BoundingRect.X / scale,
                                word.BoundingRect.Y / scale,
                                word.BoundingRect.Width / scale,
                                word.BoundingRect.Height / scale)))
                        .ToList()))
                .ToList();
        }


        private static async Task<(OcrResult Result, double Scale)> RecognizeAsync(
            BitmapSource image)
        {
            ArgumentNullException.ThrowIfNull(image);

            OcrEngine engine =
                CreateEngine()
                ?? throw new InvalidOperationException(
                    "Nenhum idioma com reconhecimento de texto está instalado no Windows.\n\n" +
                    "Adicione um idioma (por exemplo, Português) em " +
                    "Configurações > Hora e idioma > Idioma e região."
                );

            double scale =
                CalculateScale(image);

            BitmapSource prepared =
                Scale(image, scale);

            byte[] png =
                EncodePng(prepared);

            using MemoryStream memory =
                new MemoryStream(png);

            using IRandomAccessStream stream =
                memory.AsRandomAccessStream();

            WinBitmapDecoder decoder =
                await WinBitmapDecoder.CreateAsync(stream);

            using SoftwareBitmap bitmap =
                await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied
                );

            OcrResult result =
                await engine.RecognizeAsync(bitmap);

            return (result, scale);
        }


        // =====================================================
        // MOTOR DE OCR
        // =====================================================

        private static OcrEngine? CreateEngine()
        {
            // Primeiro, os idiomas configurados pelo usuário
            OcrEngine? engine =
                OcrEngine.TryCreateFromUserProfileLanguages();

            if (engine != null)
                return engine;

            // Depois, qualquer idioma de OCR disponível
            foreach (var language in OcrEngine.AvailableRecognizerLanguages)
            {
                engine =
                    OcrEngine.TryCreateFromLanguage(language);

                if (engine != null)
                    return engine;
            }

            return null;
        }


        // =====================================================
        // PREPARA A IMAGEM
        // =====================================================

        private static double CalculateScale(
            BitmapSource image)
        {
            int largestSide =
                Math.Max(
                    image.PixelWidth,
                    image.PixelHeight
                );

            if (largestSide <= 0)
            {
                throw new InvalidOperationException(
                    "A captura está vazia."
                );
            }

            double scale =
                largestSide < SmallImageThreshold
                    ? SmallImageScale
                    : 1.0;

            // O Windows recusa imagens maiores que este limite
            double maxScale =
                (double)OcrEngine.MaxImageDimension /
                largestSide;

            return Math.Min(scale, maxScale);
        }


        private static BitmapSource Scale(
            BitmapSource image,
            double scale)
        {
            if (Math.Abs(scale - 1.0) < 0.001)
                return image;

            TransformedBitmap scaled =
                new TransformedBitmap(
                    image,
                    new ScaleTransform(scale, scale)
                );

            scaled.Freeze();

            return scaled;
        }


        // =====================================================
        // CONVERTE PARA PNG EM MEMÓRIA
        // =====================================================

        private static byte[] EncodePng(
            BitmapSource image)
        {
            PngBitmapEncoder encoder =
                new PngBitmapEncoder();

            encoder.Frames.Add(
                BitmapFrame.Create(image)
            );

            using MemoryStream stream =
                new MemoryStream();

            encoder.Save(stream);

            return stream.ToArray();
        }
    }
}
