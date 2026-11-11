using CapturaTela.Services;
using Microsoft.Win32;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CapturaTela
{
    /*
     * Aviso no canto da tela depois de uma captura, quando o editor
     * não abre automaticamente: Editar, Salvar, Copiar texto, Fixar.
     *
     * Some sozinho depois de alguns segundos (a captura já está na
     * área de transferência). Ao terminar, informa a imagem final
     * (editada, se passou pelo editor) para o salvamento automático
     * e o histórico.
     */
    public partial class QuickActionsWindow : Window
    {
        private static readonly TimeSpan AutoCloseDelay =
            TimeSpan.FromSeconds(8);

        private readonly BitmapSource _image;

        private readonly Int32Rect? _area;

        private readonly Action<BitmapSource> _completed;

        private readonly DispatcherTimer _closeTimer;

        private BitmapSource? _finalImage;

        private bool _busy;

        private bool _closed;


        public QuickActionsWindow(
            BitmapSource image,
            Int32Rect? area,
            Action<BitmapSource> completed)
        {
            InitializeComponent();

            _image = image;
            _area = area;
            _completed = completed;

            Thumbnail.Source = image;

            _closeTimer =
                new DispatcherTimer { Interval = AutoCloseDelay };

            _closeTimer.Tick +=
                (_, _) =>
                {
                    _closeTimer.Stop();

                    if (!IsMouseOver && !_busy)
                        SafeClose();
                };

            Loaded += (_, _) => PositionBottomRight();

            Closed +=
                (_, _) =>
                {
                    _closed = true;
                    _closeTimer.Stop();
                    _completed(_finalImage ?? _image);
                };

            _closeTimer.Start();
        }


        private void PositionBottomRight()
        {
            Rect workArea =
                SystemParameters.WorkArea;

            Left = workArea.Right - ActualWidth - 8;
            Top = workArea.Bottom - ActualHeight - 8;
        }


        private void Window_MouseEnter(object sender, MouseEventArgs e) =>
            _closeTimer.Stop();

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            if (!_busy)
            {
                _closeTimer.Stop();
                _closeTimer.Start();
            }
        }


        // =====================================================
        // AÇÕES
        // =====================================================

        private void Edit_Click(
            object sender,
            RoutedEventArgs e)
        {
            _busy = true;
            _closeTimer.Stop();

            Hide();

            EditorWindow editor =
                new EditorWindow(_image);

            editor.ShowDialog();

            _finalImage =
                editor.FinalImage;

            SafeClose();
        }


        private void Save_Click(
            object sender,
            RoutedEventArgs e)
        {
            _busy = true;
            _closeTimer.Stop();

            AppSettings settings =
                SettingsService.Current;

            string extension =
                settings.LastSaveFormat == "jpg" ? "jpg" : "png";

            SaveFileDialog dialog =
                new SaveFileDialog
                {
                    Title = "Salvar captura",
                    Filter = "Imagem PNG (*.png)|*.png|Imagem JPG (*.jpg)|*.jpg",
                    FilterIndex = extension == "jpg" ? 2 : 1,
                    FileName = ImageStore.DefaultFileName(extension)
                };

            if (!string.IsNullOrWhiteSpace(settings.LastSaveFolder) && System.IO.Directory.Exists(settings.LastSaveFolder))
                dialog.InitialDirectory = settings.LastSaveFolder;

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    ImageStore.Save(_image, dialog.FileName);

                    settings.LastSaveFolder = System.IO.Path.GetDirectoryName(dialog.FileName);
                    settings.LastSaveFormat = dialog.FilterIndex == 2 ? "jpg" : "png";
                    SettingsService.Save();

                    SafeClose();
                    return;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Não foi possível salvar a imagem.\n\n" + ex.Message, "CapturaTela", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }

            _busy = false;
            _closeTimer.Start();
        }


        private async void CopyText_Click(
            object sender,
            RoutedEventArgs e)
        {
            _busy = true;
            _closeTimer.Stop();

            TextButton.IsEnabled = false;
            TextButton.Content = "Lendo...";

            App? app =
                Application.Current as App;

            try
            {
                string text =
                    await OcrService.ExtractTextAsync(_image);

                if (string.IsNullOrWhiteSpace(text))
                {
                    app?.Notify("Nenhum texto encontrado", "Tente uma área com o texto mais nítido.");
                }
                else
                {
                    ClipboardHelper.SetText(text);

                    app?.Notify("Texto copiado", Preview(text));
                }
            }
            catch (Exception ex)
            {
                app?.Notify("Não foi possível ler o texto", ex.Message);
            }

            SafeClose();
        }


        private void Pin_Click(
            object sender,
            RoutedEventArgs e)
        {
            PinWindow.Pin(_image, _area);

            SafeClose();
        }


        private void Close_Click(
            object sender,
            RoutedEventArgs e)
        {
            SafeClose();
        }


        /// <summary>Fecha uma vez só (a janela pode ter sido fechada por outra captura).</summary>
        public void SafeClose()
        {
            if (!_closed)
                Close();
        }


        public static string Preview(
            string text)
        {
            string singleLine =
                text.Replace("\r", " ").Replace("\n", " ").Trim();

            return singleLine.Length > 90
                ? singleLine[..90] + "…"
                : singleLine;
        }
    }
}
