using CapturaTela.Services;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CapturaTela
{
    /*
     * Revisão do procedimento gravado, antes de gerar o PDF:
     * título, introdução, texto e observação de cada passo, ordem,
     * exclusão, edição das imagens e mascaramento de dados em todos
     * os passos. O PDF só é gerado em "Gerar PDF".
     */
    public partial class StepsEditorWindow : Window
    {
        private readonly ObservableCollection<RecordedStep> _steps;

        private bool _exported;

        private bool _busy;


        public StepsEditorWindow(
            IEnumerable<RecordedStep> steps)
        {
            InitializeComponent();

            DarkTitleBar.Apply(this, Color.FromRgb(21, 23, 28));

            _steps = new ObservableCollection<RecordedStep>(steps);
            _steps.CollectionChanged += (_, _) => Renumber();

            StepsList.ItemsSource = _steps;

            TitleBox.Text = $"Procedimento - {DateTime.Now:dd/MM/yyyy HH:mm}";

            Renumber();

            Loaded += (_, _) =>
            {
                TitleBox.Focus();
                TitleBox.SelectAll();
            };

            Closing += Window_Closing;
        }


        private void Renumber()
        {
            for (int i = 0; i < _steps.Count; i++)
                _steps[i].Number = i + 1;

            UpdateStatus();
        }


        private void UpdateStatus(string? message = null)
        {
            StatusText.Text =
                message ??
                $"{_steps.Count} {(_steps.Count == 1 ? "passo" : "passos")}  •  O texto digitado durante a gravação nunca é registrado";

            ExportButton.IsEnabled = !_busy && _steps.Count > 0;
            MaskAllButton.IsEnabled = !_busy && _steps.Count > 0;
        }


        private static RecordedStep? StepOf(object sender) =>
            (sender as FrameworkElement)?.DataContext as RecordedStep;


        // =====================================================
        // AÇÕES DE CADA PASSO
        // =====================================================

        private void MoveUp_Click(object sender, RoutedEventArgs e)
        {
            if (StepOf(sender) is RecordedStep step && _steps.IndexOf(step) is int index && index > 0)
                _steps.Move(index, index - 1);
        }


        private void MoveDown_Click(object sender, RoutedEventArgs e)
        {
            if (StepOf(sender) is RecordedStep step && _steps.IndexOf(step) is int index && index >= 0 && index < _steps.Count - 1)
                _steps.Move(index, index + 1);
        }


        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (StepOf(sender) is RecordedStep step)
                _steps.Remove(step);
        }


        private void EditImage_Click(object sender, RoutedEventArgs e)
        {
            if (StepOf(sender) is not RecordedStep step)
                return;

            EditorWindow editor =
                new EditorWindow(step.Image)
                {
                    Owner = this,
                    EmbeddedMode = true
                };

            editor.ShowDialog();

            if (editor.FinalImage != null)
                step.Image = editor.FinalImage;
        }


        // =====================================================
        // MASCARAR DADOS EM TODOS
        // =====================================================

        private async void MaskAll_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _steps.Count == 0)
                return;

            _busy = true;

            // Pelo menos o nível "Médio", para dados sensíveis
            int level =
                Math.Max(1, SettingsService.Current.MaskLevelIndex);

            int total = 0;
            int stepsWithData = 0;
            List<SensitiveMatch> all = new();

            try
            {
                List<RecordedStep> snapshot = _steps.ToList();

                for (int i = 0; i < snapshot.Count; i++)
                {
                    UpdateStatus($"Procurando dados sensíveis... passo {i + 1} de {snapshot.Count}");

                    var (image, matches) =
                        await SensitiveMasker.MaskAsync(snapshot[i].Image, level);

                    if (matches.Count > 0)
                    {
                        snapshot[i].Image = image;
                        total += matches.Count;
                        stepsWithData++;
                        all.AddRange(matches);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível ler o texto das imagens.\n\n" + ex.Message, "CapturaTela", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _busy = false;
            }

            UpdateStatus(
                total == 0
                    ? "Nenhum CPF, CNPJ, e-mail, telefone ou cartão encontrado. Confira as imagens mesmo assim."
                    : $"Mascarado: {SensitiveDataDetector.Summarize(all)} em {stepsWithData} passo(s). Confira as imagens antes de gerar o PDF.");
        }


        // =====================================================
        // GERAR PDF
        // =====================================================

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (_steps.Count == 0)
                return;

            string title =
                string.IsNullOrWhiteSpace(TitleBox.Text) ? "Procedimento" : TitleBox.Text.Trim();

            SaveFileDialog dialog =
                new SaveFileDialog
                {
                    Title = "Gerar PDF do procedimento",
                    Filter = "Documento PDF (*.pdf)|*.pdf",
                    FileName = SafeFileName(title) + ".pdf"
                };

            string? lastFolder = SettingsService.Current.LastSaveFolder;

            if (!string.IsNullOrWhiteSpace(lastFolder) && Directory.Exists(lastFolder))
                dialog.InitialDirectory = lastFolder;

            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                UpdateStatus("Gerando PDF...");

                ProcedureDocument document =
                    new ProcedureDocument(
                        title,
                        IntroBox.Text,
                        _steps.Select(s => (s.Image, s.Description, s.Note)).ToList(),
                        DateTime.Now);

                ProcedurePdfExporter.Export(document, dialog.FileName);

                _exported = true;

                SettingsService.Current.LastSaveFolder = Path.GetDirectoryName(dialog.FileName);
                SettingsService.Save();

                UpdateStatus($"PDF gerado: {Path.GetFileName(dialog.FileName)}");

                if (
                    MessageBox.Show(
                        this,
                        "PDF gerado com sucesso.\n\nDeseja abrir agora?",
                        "CapturaTela",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information) == MessageBoxResult.Yes
                )
                {
                    Process.Start(new ProcessStartInfo { FileName = dialog.FileName, UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                UpdateStatus();

                MessageBox.Show(this, "Não foi possível gerar o PDF.\n\n" + ex.Message, "CapturaTela", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        private static string SafeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '-');

            return name.Length > 80 ? name[..80] : name;
        }


        // =====================================================
        // FECHAR
        // =====================================================

        private void Discard_Click(object sender, RoutedEventArgs e) =>
            Close();


        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                return;
            }

            if (_exported || _steps.Count == 0)
                return;

            if (
                MessageBox.Show(
                    this,
                    "O PDF ainda não foi gerado.\n\nDescartar o procedimento?",
                    "CapturaTela",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes
            )
            {
                e.Cancel = true;
            }
        }
    }
}
