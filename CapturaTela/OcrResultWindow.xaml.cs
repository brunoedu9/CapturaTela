using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CapturaTela.Services;

namespace CapturaTela
{
    public partial class OcrResultWindow : Window
    {
        public OcrResultWindow(
            string recognizedText)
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
                hasText
                    ? recognizedText
                    : string.Empty;

            if (!hasText)
            {
                InfoText.Text =
                    "Nenhum texto foi encontrado nesta captura. " +
                    "Tente selecionar uma área menor e mais nítida.";
            }

            UpdateState();

            Loaded +=
                (_, _) =>
                {
                    ResultTextBox.Focus();

                    if (hasText)
                        ResultTextBox.SelectAll();
                };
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
            // Chamado durante InitializeComponent, antes dos botões existirem
            if (CopyButton == null || InfoText == null)
                return;

            bool hasText =
                !string.IsNullOrWhiteSpace(ResultTextBox.Text);

            CopyButton.IsEnabled =
                hasText;

            CopyButton.Content =
                "Copiar texto";

            if (hasText)
            {
                int lines =
                    ResultTextBox.Text.Split('\n').Length;

                InfoText.Text =
                    $"{lines} linha(s) • {ResultTextBox.Text.Length} caractere(s). " +
                    "Você pode editar o texto antes de copiar.";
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

            if (string.IsNullOrWhiteSpace(text))
                return;

            try
            {
                Clipboard.SetText(text);

                CopyButton.Content =
                    "Copiado!";
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "Não foi possível copiar o texto.\n\n" +
                    ex.Message,
                    "CapturaTela - OCR",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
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

                Copy_Click(sender, e);

                Close();

                e.Handled = true;
            }
        }
    }
}
