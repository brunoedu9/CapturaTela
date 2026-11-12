using CapturaTela.Services;
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CapturaTela
{
    /*
     * Janela com o texto reconhecido (OCR).
     *
     * - Mostra a imagem de onde o texto foi lido (pode ocultar)
     * - Texto editável, para corrigir antes de copiar
     * - "Copiar texto" (seleção ou tudo) e "Copiar em uma linha"
     * - Na captura de texto rápida (Ctrl + Shift + X), o texto já
     *   chega copiado: a janela confirma com "✓ Copiado"
     */
    public partial class OcrResultWindow : Window
    {
        private readonly DispatcherTimer _copiedTimer =
            new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };

        public OcrResultWindow(
            string recognizedText,
            BitmapSource? source = null,
            bool alreadyCopied = false)
        {
            InitializeComponent();

            // Barra de título escura, na cor do fundo (#0F1115)
            DarkTitleBar.Apply(
                this,
                Color.FromRgb(15, 17, 21)
            );

            bool hasText =
                !string.IsNullOrWhiteSpace(recognizedText);

            ResultTextBox.Text =
                hasText ? recognizedText.Trim() : string.Empty;

            if (source != null)
            {
                PreviewImage.Source = source;
                PreviewBorder.Visibility = Visibility.Visible;
                TogglePreviewButton.Visibility = Visibility.Visible;
            }

            if (hasText && alreadyCopied)
                ShowCopiedBadge("✓ Copiado", persistent: true);

            UpdateState();

            _copiedTimer.Tick +=
                (_, _) =>
                {
                    _copiedTimer.Stop();
                    CopyButton.Content = "Copiar texto";
                    CopySingleLineButton.Content = "Copiar em uma linha";
                };

            Closed += (_, _) => _copiedTimer.Stop();

            Loaded +=
                (_, _) =>
                {
                    ResultTextBox.Focus();
                    ResultTextBox.CaretIndex = 0;
                };
        }


        /// <summary>
        /// Abre a janela sozinha (sem editor por trás), à frente das
        /// outras janelas. Usado pela captura de texto rápida.
        /// </summary>
        public static void ShowStandalone(
            string text,
            BitmapSource? source,
            bool alreadyCopied)
        {
            OcrResultWindow window =
                new OcrResultWindow(text, source, alreadyCopied);

            window.Show();

            // Traz para a frente mesmo com o app na bandeja
            window.Activate();
            window.Topmost = true;
            window.Topmost = false;
            window.Focus();
        }


        // =====================================================
        // ESTADO
        // =====================================================

        private void ResultTextBox_TextChanged(
            object sender,
            TextChangedEventArgs e)
        {
            UpdateState();
        }

        private void UpdateState()
        {
            // Chamado durante InitializeComponent, antes dos controles existirem
            if (CopyButton == null || InfoText == null || EmptyState == null)
                return;

            string text =
                ResultTextBox.Text;

            bool hasText =
                !string.IsNullOrWhiteSpace(text);

            CopyButton.IsEnabled = hasText;
            CopySingleLineButton.IsEnabled = hasText;

            EmptyState.Visibility =
                hasText ? Visibility.Collapsed : Visibility.Visible;

            if (!hasText)
            {
                InfoText.Text = "";
                CopiedBadge.Visibility = Visibility.Collapsed;
                return;
            }

            int lines =
                text.Split('\n').Length;

            int words =
                text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

            InfoText.Text =
                $"{lines} linha(s) • {words} palavra(s) • {text.Length} caractere(s)";
        }


        private void ShowCopiedBadge(
            string text,
            bool persistent = false)
        {
            CopiedBadgeText.Text = text;
            CopiedBadge.Visibility = Visibility.Visible;

            if (!persistent)
            {
                _copiedTimer.Stop();
                _copiedTimer.Start();
            }
        }


        // =====================================================
        // COPIAR
        // =====================================================

        private void Copy_Click(
            object sender,
            RoutedEventArgs e)
        {
            string text =
                ResultTextBox.SelectionLength > 0
                    ? ResultTextBox.SelectedText
                    : ResultTextBox.Text;

            if (CopyToClipboard(text))
            {
                CopyButton.Content = "Copiado!";

                ShowCopiedBadge(
                    ResultTextBox.SelectionLength > 0
                        ? "✓ Seleção copiada"
                        : "✓ Copiado");
            }
        }


        private void CopySingleLine_Click(
            object sender,
            RoutedEventArgs e)
        {
            string source =
                ResultTextBox.SelectionLength > 0
                    ? ResultTextBox.SelectedText
                    : ResultTextBox.Text;

            // Junta as linhas e espaços repetidos
            string singleLine =
                Regex.Replace(source, @"\s+", " ").Trim();

            if (CopyToClipboard(singleLine))
            {
                CopySingleLineButton.Content = "Copiado!";
                ShowCopiedBadge("✓ Copiado em uma linha");
            }
        }


        private bool CopyToClipboard(
            string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            if (ClipboardHelper.SetText(text))
            {
                _copiedTimer.Stop();
                _copiedTimer.Start();
                return true;
            }

            MessageBox.Show(
                this,
                "Não foi possível copiar o texto.\n\nA área de transferência está em uso por outro programa.",
                "CapturaTela - OCR",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return false;
        }


        // =====================================================
        // IMAGEM
        // =====================================================

        private void TogglePreview_Click(
            object sender,
            RoutedEventArgs e)
        {
            bool visible =
                PreviewBorder.Visibility == Visibility.Visible;

            PreviewBorder.Visibility =
                visible ? Visibility.Collapsed : Visibility.Visible;

            TogglePreviewButton.Content =
                visible ? "Mostrar imagem" : "Ocultar imagem";
        }


        // =====================================================
        // FECHAR
        // =====================================================

        private void Close_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }

        private void Window_PreviewKeyDown(
            object sender,
            KeyEventArgs e)
        {
            // Ctrl + Enter copia tudo e fecha
            if (
                e.Key == Key.Enter &&
                Keyboard.Modifiers == ModifierKeys.Control
            )
            {
                ResultTextBox.SelectionLength = 0;

                if (string.IsNullOrWhiteSpace(ResultTextBox.Text) || CopyToClipboard(ResultTextBox.Text))
                    Close();

                e.Handled = true;
            }
        }
    }
}
