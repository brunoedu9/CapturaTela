using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CapturaTela.Services
{
    /// <summary>
    /// Gravação de imagens (PNG/JPG), salvamento automático e
    /// histórico local das capturas.
    ///
    /// O histórico fica em %LOCALAPPDATA%\CapturaTela\history e
    /// guarda as últimas capturas já finalizadas (com as máscaras
    /// aplicadas, quando passaram pelo editor).
    /// </summary>
    public static class ImageStore
    {
        public const int HistoryLimit = 30;

        public static readonly string HistoryFolder =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CapturaTela",
                "history"
            );


        // =====================================================
        // GRAVAR
        // =====================================================

        public static void Save(
            BitmapSource image,
            string path)
        {
            BitmapEncoder encoder;

            string extension =
                Path.GetExtension(path).ToLowerInvariant();

            if (extension is ".jpg" or ".jpeg")
            {
                // JPG não tem transparência: converte para RGB
                encoder =
                    new JpegBitmapEncoder { QualityLevel = 92 };

                encoder.Frames.Add(
                    BitmapFrame.Create(
                        new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0)));
            }
            else
            {
                encoder = new PngBitmapEncoder();

                encoder.Frames.Add(BitmapFrame.Create(image));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            using FileStream stream =
                new FileStream(path, FileMode.Create, FileAccess.Write);

            encoder.Save(stream);
        }


        public static string DefaultFileName(
            string extension = "png")
        {
            return $"Captura_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.{extension}";
        }


        // =====================================================
        // SALVAMENTO AUTOMÁTICO
        // =====================================================

        /// <summary>Salva na pasta configurada. Retorna o caminho.</summary>
        public static string AutoSave(
            BitmapSource image)
        {
            AppSettings settings =
                SettingsService.Current;

            string extension =
                settings.AutoSaveFormat == "jpg" ? "jpg" : "png";

            string folder =
                string.IsNullOrWhiteSpace(settings.AutoSaveFolder)
                    ? new AppSettings().AutoSaveFolder
                    : settings.AutoSaveFolder;

            string path =
                UniquePath(Path.Combine(folder, DefaultFileName(extension)));

            Save(image, path);

            return path;
        }


        private static string UniquePath(
            string path)
        {
            if (!File.Exists(path))
                return path;

            string folder = Path.GetDirectoryName(path)!;
            string name = Path.GetFileNameWithoutExtension(path);
            string extension = Path.GetExtension(path);

            for (int i = 2; ; i++)
            {
                string candidate =
                    Path.Combine(folder, $"{name}_{i}{extension}");

                if (!File.Exists(candidate))
                    return candidate;
            }
        }


        // =====================================================
        // HISTÓRICO
        // =====================================================

        public static void AddToHistory(
            BitmapSource image)
        {
            Directory.CreateDirectory(HistoryFolder);

            string path =
                UniquePath(
                    Path.Combine(
                        HistoryFolder,
                        $"{DateTime.Now:yyyyMMdd_HHmmss_fff}.png"));

            Save(image, path);

            // Mantém só as mais recentes
            foreach (string old in GetHistory().Skip(HistoryLimit))
                TryDelete(old);
        }


        /// <summary>Arquivos do histórico, do mais novo ao mais antigo.</summary>
        public static List<string> GetHistory()
        {
            if (!Directory.Exists(HistoryFolder))
                return new List<string>();

            return Directory
                .GetFiles(HistoryFolder, "*.png")
                .OrderByDescending(File.GetCreationTimeUtc)
                .ThenByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }


        public static void ClearHistory()
        {
            foreach (string file in GetHistory())
                TryDelete(file);
        }


        public static void DeleteFromHistory(
            string path)
        {
            if (
                Path.GetDirectoryName(Path.GetFullPath(path)) is string folder &&
                string.Equals(folder, Path.GetFullPath(HistoryFolder), StringComparison.OrdinalIgnoreCase)
            )
            {
                TryDelete(path);
            }
        }


        // =====================================================
        // CARREGAR (sem prender o arquivo)
        // =====================================================

        public static BitmapSource Load(
            string path,
            int decodeWidth = 0)
        {
            BitmapImage image =
                new BitmapImage();

            image.BeginInit();
            image.UriSource = new Uri(path);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;

            if (decodeWidth > 0)
                image.DecodePixelWidth = decodeWidth;

            image.EndInit();
            image.Freeze();

            return image;
        }


        private static void TryDelete(
            string path)
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // Em uso: fica para a próxima limpeza
            }
        }
    }
}
