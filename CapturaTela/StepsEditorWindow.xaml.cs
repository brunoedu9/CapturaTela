using CapturaTela.Services;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace CapturaTela
{
    /// <summary>true -> Collapsed, false -> Visible.</summary>
    public sealed class InverseBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is true ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }


    /*
     * Revisão do procedimento antes de gerar o PDF, em duas colunas:
     *
     * - Esquerda: passos com miniatura (arraste para reordenar),
     *   + Seção (passo só de texto), subir, descer, excluir
     * - Direita: passo selecionado (descrição, imagem, zoom no clique,
     *   editar imagem, observação)
     * - Topo: título, introdução, zoom em todos, mascarar dados em
     *   todos, descartar, gerar PDF
     * - Rascunho automático a cada mudança
     */
    public partial class StepsEditorWindow : Window
    {
        private readonly ObservableCollection<RecordedStep> _steps;

        private bool _exported;
        private bool _discarded;
        private bool _busy;

        private Point _dragStart;
        private RecordedStep? _dragItem;


        public StepsEditorWindow(
            IEnumerable<RecordedStep> steps,
            string? title = null,
            string? intro = null)
        {
            InitializeComponent();

            DarkTitleBar.Apply(this, Color.FromRgb(21, 23, 28));

            _steps = new ObservableCollection<RecordedStep>(steps);
            _steps.CollectionChanged += Steps_CollectionChanged;

            foreach (RecordedStep step in _steps)
                step.PropertyChanged += Step_PropertyChanged;

            StepsList.ItemsSource = _steps;

            TitleBox.Text = title ?? $"Procedimento - {DateTime.Now:dd/MM/yyyy HH:mm}";
            IntroBox.Text = intro ?? "";

            TitleBox.TextChanged += (_, _) => SaveDraft();
            IntroBox.TextChanged += (_, _) => SaveDraft();

            StepsList.SelectionChanged += (_, _) => UpdateDetail();

            Renumber();

            Loaded += (_, _) =>
            {
                if (_steps.Count > 0)
                    StepsList.SelectedIndex = 0;

                UpdateDetail();
                SaveDraft();
            };

            Closing += Window_Closing;
        }


        // =====================================================
        // ESTADO
        // =====================================================

        private void Steps_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
                foreach (RecordedStep step in e.NewItems)
                    step.PropertyChanged += Step_PropertyChanged;

            if (e.OldItems != null)
                foreach (RecordedStep step in e.OldItems)
                    step.PropertyChanged -= Step_PropertyChanged;

            Renumber();
            SaveDraft();
        }


        private void Step_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(RecordedStep.Description) or nameof(RecordedStep.Note)
                or nameof(RecordedStep.OriginalImage) or nameof(RecordedStep.Zoomed))
            {
                SaveDraft();
            }
        }


        // Seções não contam na numeração
        private void Renumber()
        {
            int number = 0;

            foreach (RecordedStep step in _steps)
                step.Number = step.IsSection ? 0 : ++number;

            UpdateStatus();
        }


        private void UpdateStatus(string? message = null)
        {
            int count = _steps.Count(s => !s.IsSection);

            StatusText.Text =
                message ??
                $"{count} {(count == 1 ? "passo" : "passos")}  •  Rascunho salvo automaticamente  •  O texto digitado na gravação nunca é registrado";

            ExportButton.IsEnabled = !_busy && _steps.Count > 0;
            MaskAllButton.IsEnabled = !_busy && count > 0;
        }


        private void UpdateDetail()
        {
            bool hasSelection = StepsList.SelectedItem != null;

            DetailScroll.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            EmptyDetail.Visibility = hasSelection ? Visibility.Collapsed : Visibility.Visible;

            DetailScroll.ScrollToTop();
        }


        private void SaveDraft()
        {
            if (_exported || _discarded)
                return;

            StepsDraftStore.ScheduleSave(() => (TitleBox.Text, IntroBox.Text, _steps.ToList()));
        }


        private RecordedStep? Selected =>
            StepsList.SelectedItem as RecordedStep;


        private void Select(RecordedStep step)
        {
            StepsList.SelectedItem = step;
            StepsList.ScrollIntoView(step);
        }


        // =====================================================
        // LISTA: INSERIR, MOVER, EXCLUIR
        // =====================================================

        private void AddSection_Click(object sender, RoutedEventArgs e)
        {
            RecordedStep section =
                RecordedStep.Section("Nova seção");

            int index =
                Selected is RecordedStep selected ? _steps.IndexOf(selected) + 1 : _steps.Count;

            _steps.Insert(index, section);

            Select(section);

            DescriptionBox.Focus();
            DescriptionBox.SelectAll();
        }


        private void MoveUp_Click(object sender, RoutedEventArgs e) =>
            MoveSelected(-1);

        private void MoveDown_Click(object sender, RoutedEventArgs e) =>
            MoveSelected(1);


        private void MoveSelected(int delta)
        {
            if (Selected is not RecordedStep step)
                return;

            int index = _steps.IndexOf(step);
            int target = index + delta;

            if (target < 0 || target >= _steps.Count)
                return;

            _steps.Move(index, target);
            Select(step);
        }


        private void Delete_Click(object sender, RoutedEventArgs e) =>
            DeleteSelected();


        private void DeleteSelected()
        {
            if (Selected is not RecordedStep step)
                return;

            int index = _steps.IndexOf(step);

            _steps.Remove(step);

            if (_steps.Count > 0)
                Select(_steps[Math.Min(index, _steps.Count - 1)]);

            UpdateDetail();
        }


        private void StepsList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Delete)
            {
                DeleteSelected();
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey is Key.Up or Key.Down)
            {
                MoveSelected(e.SystemKey == Key.Up ? -1 : 1);
                e.Handled = true;
            }
        }


        // =====================================================
        // ARRASTAR PARA REORDENAR
        // =====================================================

        private void StepsList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragStart = e.GetPosition(StepsList);
            _dragItem = ItemAt(e.OriginalSource as DependencyObject);
        }


        private void StepsList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dragItem == null)
                return;

            Vector moved = e.GetPosition(StepsList) - _dragStart;

            if (Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance)
            {
                return;
            }

            RecordedStep item = _dragItem;
            _dragItem = null;

            DragDrop.DoDragDrop(StepsList, item, DragDropEffects.Move);
        }


        private void StepsList_DragOver(object sender, DragEventArgs e)
        {
            e.Effects =
                e.Data.GetDataPresent(typeof(RecordedStep)) ? DragDropEffects.Move : DragDropEffects.None;

            e.Handled = true;
        }


        private void StepsList_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(typeof(RecordedStep)) is not RecordedStep dragged)
                return;

            RecordedStep? target = ItemAt(e.OriginalSource as DependencyObject);

            int from = _steps.IndexOf(dragged);
            int to = target != null ? _steps.IndexOf(target) : _steps.Count - 1;

            if (from >= 0 && to >= 0 && from != to)
                _steps.Move(from, to);

            Select(dragged);
        }


        private static RecordedStep? ItemAt(DependencyObject? source)
        {
            while (source != null && source is not ListBoxItem)
                source = VisualTreeHelper.GetParent(source);

            return (source as ListBoxItem)?.DataContext as RecordedStep;
        }


        // =====================================================
        // IMAGEM
        // =====================================================

        private void EditImage_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is not RecordedStep step || step.Image == null)
                return;

            EditorWindow editor =
                new EditorWindow(step.Image)
                {
                    Owner = this,
                    EmbeddedMode = true
                };

            editor.ShowDialog();

            if (editor.FinalImage != null && !ReferenceEquals(editor.FinalImage, step.Image))
                step.SetEditedImage(editor.FinalImage);
        }


        private void ZoomAll_Click(object sender, RoutedEventArgs e)
        {
            bool zoom = ZoomAllCheck.IsChecked == true;

            foreach (RecordedStep step in _steps.Where(s => s.CanZoom))
                step.Zoomed = zoom;
        }


        // =====================================================
        // MASCARAR DADOS EM TODOS
        // =====================================================

        private async void MaskAll_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
                return;

            List<RecordedStep> withImages =
                _steps.Where(s => s.OriginalImage != null).ToList();

            if (withImages.Count == 0)
                return;

            _busy = true;

            // Pelo menos o nível "Médio", para dados sensíveis
            int level = Math.Max(1, SettingsService.Current.MaskLevelIndex);

            int stepsWithData = 0;
            List<SensitiveMatch> all = new();

            try
            {
                for (int i = 0; i < withImages.Count; i++)
                {
                    UpdateStatus($"Procurando dados sensíveis... passo {i + 1} de {withImages.Count}");

                    // No print completo: o zoom continua funcionando depois
                    var (image, matches) =
                        await SensitiveMasker.MaskAsync(withImages[i].OriginalImage!, level);

                    if (matches.Count > 0)
                    {
                        withImages[i].OriginalImage = image;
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
                all.Count == 0
                    ? "Nenhum CPF, CNPJ, e-mail, telefone ou cartão encontrado. Confira as imagens mesmo assim."
                    : $"Mascarado: {SensitiveDataDetector.Summarize(all)} em {stepsWithData} passo(s). Confira antes de gerar o PDF.");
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
                        _steps.Select(s => new ProcedureStep(s.Image, s.Description, s.Note, s.IsSection)).ToList(),
                        DateTime.Now);

                ProcedurePdfExporter.Export(document, dialog.FileName);

                _exported = true;
                StepsDraftStore.Delete();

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
            {
                StepsDraftStore.Delete();
                return;
            }

            MessageBoxResult answer =
                MessageBox.Show(
                    this,
                    "O PDF ainda não foi gerado.\n\n" +
                    "Sim: descartar o procedimento\n" +
                    "Não: fechar e manter o rascunho para continuar depois",
                    "CapturaTela",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

            switch (answer)
            {
                case MessageBoxResult.Yes:
                    _discarded = true;
                    StepsDraftStore.Delete();
                    break;

                case MessageBoxResult.No:
                    StepsDraftStore.Flush();
                    break;

                default:
                    e.Cancel = true;
                    break;
            }
        }
    }
}
