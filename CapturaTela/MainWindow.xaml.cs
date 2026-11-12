using CapturaTela.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CapturaTela
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            InitializeCaptureSettings();

            WelcomeCard.Visibility =
                SettingsService.Current.OnboardingDone
                    ? Visibility.Collapsed
                    : Visibility.Visible;

            Loaded += (_, _) => RefreshHistory();
        }


        private void WelcomeDismiss_Click(
            object sender,
            RoutedEventArgs e)
        {
            WelcomeCard.Visibility = Visibility.Collapsed;

            SettingsService.Current.OnboardingDone = true;
            SettingsService.Save();
        }


        // =====================================================
        // CONFIGURAÇÕES DE CAPTURA
        // =====================================================

        private bool _loadingSettings;


        private void InitializeCaptureSettings()
        {
            AppSettings settings =
                SettingsService.Current;

            _loadingSettings = true;

            OpenEditorToggle.IsChecked = settings.OpenEditorAfterCapture;
            AutoSaveToggle.IsChecked = settings.AutoSave;
            KeepHistoryToggle.IsChecked = settings.KeepHistory;

            AutoSaveFormatComboBox.SelectedIndex =
                settings.AutoSaveFormat == "jpg" ? 1 : 0;

            UpdateAutoSaveFolderText();

            _loadingSettings = false;

            RoutedEventHandler changed =
                (_, _) => SaveCaptureSettings();

            OpenEditorToggle.Checked += changed;
            OpenEditorToggle.Unchecked += changed;
            AutoSaveToggle.Checked += changed;
            AutoSaveToggle.Unchecked += changed;
            KeepHistoryToggle.Checked += changed;
            KeepHistoryToggle.Unchecked += changed;

            AutoSaveFormatComboBox.SelectionChanged +=
                (_, _) => SaveCaptureSettings();

            ChangeAutoSaveFolderButton.Click +=
                (_, _) => ChooseAutoSaveFolder();
        }


        private void SaveCaptureSettings()
        {
            if (_loadingSettings)
                return;

            AppSettings settings =
                SettingsService.Current;

            bool historyWasOn =
                settings.KeepHistory;

            settings.OpenEditorAfterCapture = OpenEditorToggle.IsChecked == true;
            settings.AutoSave = AutoSaveToggle.IsChecked == true;
            settings.KeepHistory = KeepHistoryToggle.IsChecked == true;
            settings.AutoSaveFormat = AutoSaveFormatComboBox.SelectedIndex == 1 ? "jpg" : "png";

            SettingsService.Save();

            UpdateAutoSaveFolderText();

            if (historyWasOn != settings.KeepHistory)
                RefreshHistory();
        }


        private void ChooseAutoSaveFolder()
        {
            Microsoft.Win32.OpenFolderDialog dialog =
                new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "Pasta para salvar as capturas automaticamente"
                };

            if (Directory.Exists(SettingsService.Current.AutoSaveFolder))
                dialog.InitialDirectory = SettingsService.Current.AutoSaveFolder;

            if (dialog.ShowDialog(this) != true)
                return;

            SettingsService.Current.AutoSaveFolder =
                dialog.FolderName;

            SettingsService.Save();

            UpdateAutoSaveFolderText();
        }


        private void UpdateAutoSaveFolderText()
        {
            AutoSaveFolderText.Text =
                "Pasta: " + SettingsService.Current.AutoSaveFolder;

            AutoSaveFolderText.ToolTip =
                SettingsService.Current.AutoSaveFolder;

            AutoSaveFolderText.Opacity =
                AutoSaveToggle.IsChecked == true ? 1 : 0.55;
        }


        // =====================================================
        // FLUXO DE CAPTURA
        // =====================================================
        //
        // Todo pedido de captura (botões desta janela, atalhos
        // globais, bandeja, editor) passa por RequestCapture. Um
        // único laço controla: esconder -> capturar -> editor (ou
        // ações rápidas), e só no final decide se a janela
        // principal volta a aparecer.

        public enum CaptureMode
        {
            Area,
            FullScreen,
            Window,
            Text,
            RepeatLast
        }

        private bool _captureRunning;

        private CaptureMode? _pendingCapture;

        private bool _editorOpen;


        public void RequestCapture(
            CaptureMode mode)
        {
            if (_captureRunning)
            {
                // Escondendo a janela ou selecionando: ignora
                if (!_editorOpen)
                    return;

                // Editor aberto: agenda a nova captura e fecha o
                // editor; o laço segue direto para a próxima
                _pendingCapture = mode;

                CloseOpenEditors();

                return;
            }

            // Editor aberto fora do laço (histórico, ações rápidas,
            // imagem fixada) e avisos: fecham antes de capturar
            CloseOpenEditors();
            CloseQuickActions();

            _pendingCapture = mode;

            _ = RunCaptureLoopAsync();
        }


        private void SelectArea_Click(object sender, RoutedEventArgs e) =>
            RequestCapture(CaptureMode.Area);

        private void CaptureFullScreen_Click(object sender, RoutedEventArgs e) =>
            RequestCapture(CaptureMode.FullScreen);

        private void CaptureWindow_Click(object sender, RoutedEventArgs e) =>
            RequestCapture(CaptureMode.Window);

        private void CaptureText_Click(object sender, RoutedEventArgs e) =>
            RequestCapture(CaptureMode.Text);

        private void RepeatLast_Click(object sender, RoutedEventArgs e) =>
            RequestCapture(CaptureMode.RepeatLast);

        private void RecordSteps_Click(object sender, RoutedEventArgs e) =>
            StartStepRecording();


        // =====================================================
        // GRAVADOR DE PASSOS
        // =====================================================

        private StepRecorder? _stepRecorder;


        /// <summary>
        /// Procedimento não concluído (o app fechou sem gerar o PDF):
        /// oferece continuar. Retorna true se o rascunho foi aberto.
        /// </summary>
        public bool OfferDraftRecovery(bool startingNew = false)
        {
            if (!StepsDraftStore.Exists || Application.Current.Windows.OfType<StepsEditorWindow>().Any())
                return false;

            string description =
                StepsDraftStore.Describe() ?? "procedimento não concluído";

            MessageBoxResult answer =
                MessageBox.Show(
                    $"Há um procedimento não concluído:\n{description}\n\n" +
                    "Sim: continuar de onde parou\n" +
                    (startingNew ? "Não: descartar e gravar um novo" : "Não: descartar o rascunho"),
                    "CapturaTela - Gravador de passos",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

            if (answer == MessageBoxResult.No)
            {
                StepsDraftStore.Delete();
                return false;
            }

            if (answer != MessageBoxResult.Yes)
                return true;   // cancelou: não faz nada agora

            var draft = StepsDraftStore.Load();

            if (draft is not var (title, intro, steps) || steps.Count == 0)
            {
                StepsDraftStore.Delete();
                return false;
            }

            StepsEditorWindow review =
                new StepsEditorWindow(steps, title, intro);

            review.Show();
            review.Activate();

            return true;
        }


        public void StartStepRecording()
        {
            if (_captureRunning || _stepRecorder != null)
                return;

            // Rascunho pendente: continuar ou descartar antes de gravar outro
            if (OfferDraftRecovery(startingNew: true))
                return;

            CloseOpenEditors();
            CloseQuickActions();

            bool wasVisible = IsVisible;
            WindowState previousState = WindowState;

            Hide();

            StepRecorder recorder = new StepRecorder();

            try
            {
                recorder.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Não foi possível iniciar a gravação de passos.\n\n" + ex.Message, "CapturaTela", MessageBoxButton.OK, MessageBoxImage.Error);

                if (wasVisible)
                    RestoreMainWindow(previousState);

                return;
            }

            _stepRecorder = recorder;

            void Restore()
            {
                if (wasVisible)
                    RestoreMainWindow(previousState);
            }

            RecorderToolbarWindow bar =
                new RecorderToolbarWindow(recorder);

            bar.Finished +=
                steps =>
                {
                    _stepRecorder = null;
                    recorder.Dispose();

                    if (steps.Count == 0)
                    {
                        StepsDraftStore.Delete();

                        (Application.Current as App)?.Notify(
                            "Nenhum passo gravado",
                            "Clique nos programas durante a gravação: cada clique vira um passo.");

                        Restore();
                        return;
                    }

                    StepsEditorWindow review =
                        new StepsEditorWindow(steps);

                    review.Closed += (_, _) => Restore();

                    review.Show();
                    review.Activate();
                };

            bar.Cancelled +=
                () =>
                {
                    _stepRecorder = null;
                    recorder.Dispose();
                    Restore();
                };

            bar.Show();
        }


        private async Task RunCaptureLoopAsync()
        {
            _captureRunning = true;

            bool wasVisible =
                IsVisible;

            WindowState previousState =
                WindowState;

            try
            {
                while (_pendingCapture is CaptureMode mode)
                {
                    _pendingCapture = null;

                    try
                    {
                        await CaptureOnceAsync(mode);
                    }
                    catch (Exception ex)
                    {
                        _pendingCapture = null;

                        MessageBox.Show(
                            "Não foi possível realizar a captura.\n\n" + ex.Message,
                            "CapturaTela",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                    }
                }
            }
            finally
            {
                _captureRunning = false;

                if (wasVisible)
                    RestoreMainWindow(previousState);

                // A janela do texto extraído (se acabou de abrir) fica na frente
                Application.Current.Windows
                    .OfType<OcrResultWindow>()
                    .LastOrDefault(w => w.IsVisible && w.Owner == null)
                    ?.Activate();
            }
        }


        private async Task CaptureOnceAsync(
            CaptureMode mode)
        {
            bool wasVisible = IsVisible;

            Hide();

            // Dá tempo do Windows redesenhar sem esta janela. Se ela já
            // estava escondida (atalho, bandeja), basta fechar o menu.
            await Task.Delay(wasVisible ? 250 : 60);

            // Janelas visíveis antes de capturar (para o destaque)
            List<CaptureTarget> targets =
                mode == CaptureMode.FullScreen
                    ? new List<CaptureTarget>()
                    : WindowFinder.GetTargets();

            BitmapSource desktop =
                ScreenCapture.CaptureVirtualScreen(out Int32Rect bounds);

            BitmapSource? image = null;
            Int32Rect? area = null;
            OverlayAction action = OverlayAction.Capture;

            switch (mode)
            {
                case CaptureMode.FullScreen:

                    image = desktop;
                    area = bounds;
                    break;


                case CaptureMode.RepeatLast:

                    if (
                        SettingsService.Current.LastArea is { Length: 4 } last &&
                        ScreenCapture.Crop(desktop, bounds, new Int32Rect(last[0], last[1], last[2], last[3])) is BitmapSource repeated
                    )
                    {
                        image = repeated;
                        area = new Int32Rect(last[0], last[1], last[2], last[3]);
                        break;
                    }

                    // Sem área anterior (ou fora da tela): seleção normal
                    (image, area, action) = SelectArea(desktop, bounds, targets, CaptureMode.Area);
                    break;


                default:

                    (image, area, action) = SelectArea(desktop, bounds, targets, mode);
                    break;
            }

            // Cancelado com Esc
            if (image == null)
                return;

            if (area is Int32Rect chosen && mode != CaptureMode.FullScreen)
            {
                SettingsService.Current.LastArea =
                    new[] { chosen.X, chosen.Y, chosen.Width, chosen.Height };

                SettingsService.Save();
            }

            if (mode == CaptureMode.Text || action == OverlayAction.Text)
            {
                await CopyTextAsync(image);
                return;
            }

            // Ações diretas da barra da seleção
            switch (action)
            {
                case OverlayAction.Copy:

                    // Escolhido pelo usuário: pode entrar no histórico do Win + V
                    ClipboardHelper.SetImage(image, excludeFromHistory: false);
                    CaptureCompleted(image);
                    return;


                case OverlayAction.Save:

                    ClipboardHelper.SetImage(image, excludeFromHistory: true);
                    SaveWithDialog(image);
                    CaptureCompleted(image);
                    return;


                case OverlayAction.Pin:

                    ClipboardHelper.SetImage(image, excludeFromHistory: true);
                    PinWindow.Pin(image, area);
                    CaptureCompleted(image);
                    return;
            }

            // Cópia imediata (fora do histórico do Win + V: ainda
            // não tem as máscaras que o usuário pode aplicar)
            ClipboardHelper.SetImage(image, excludeFromHistory: true);

            if (!SettingsService.Current.OpenEditorAfterCapture)
            {
                new QuickActionsWindow(image, area, CaptureCompleted).Show();
                return;
            }

            EditorWindow editor =
                new EditorWindow(image);

            _editorOpen = true;

            try
            {
                editor.ShowDialog();
            }
            finally
            {
                _editorOpen = false;
            }

            CaptureCompleted(editor.FinalImage ?? image);
        }


        private static (BitmapSource? Image, Int32Rect? Area, OverlayAction Action) SelectArea(
            BitmapSource desktop,
            Int32Rect bounds,
            List<CaptureTarget> targets,
            CaptureMode mode)
        {
            CaptureOverlay overlay =
                mode switch
                {
                    CaptureMode.Window =>
                        new CaptureOverlay(
                            desktop, bounds, targets,
                            confirmOnRelease: true,
                            instruction: "Clique na janela que deseja capturar   •   Esc cancela"),

                    CaptureMode.Text =>
                        new CaptureOverlay(
                            desktop, bounds, targets,
                            confirmOnRelease: true,
                            instruction: "Selecione a área com texto   •   o texto vai para a área de transferência   •   Esc cancela"),

                    _ =>
                        new CaptureOverlay(desktop, bounds, targets)
                };

            if (overlay.ShowDialog() == true && overlay.SelectedImage != null)
                return (overlay.SelectedImage, overlay.SelectedArea, overlay.SelectedAction);

            return (null, null, OverlayAction.Capture);
        }


        private static void SaveWithDialog(
            BitmapSource image)
        {
            AppSettings settings =
                SettingsService.Current;

            string extension =
                settings.LastSaveFormat == "jpg" ? "jpg" : "png";

            Microsoft.Win32.SaveFileDialog dialog =
                new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Salvar captura",
                    Filter = "Imagem PNG (*.png)|*.png|Imagem JPG (*.jpg)|*.jpg",
                    FilterIndex = extension == "jpg" ? 2 : 1,
                    FileName = ImageStore.DefaultFileName(extension)
                };

            if (!string.IsNullOrWhiteSpace(settings.LastSaveFolder) && Directory.Exists(settings.LastSaveFolder))
                dialog.InitialDirectory = settings.LastSaveFolder;

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                ImageStore.Save(image, dialog.FileName);

                settings.LastSaveFolder = Path.GetDirectoryName(dialog.FileName);
                settings.LastSaveFormat = dialog.FilterIndex == 2 ? "jpg" : "png";
                SettingsService.Save();

                (Application.Current as App)?.Notify("Captura salva", Path.GetFileName(dialog.FileName));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Não foi possível salvar a imagem.\n\n" + ex.Message, "CapturaTela", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        // =====================================================
        // CAPTURAR TEXTO (OCR RÁPIDO)
        // =====================================================

        private static async Task CopyTextAsync(
            BitmapSource image)
        {
            App? app =
                Application.Current as App;

            try
            {
                string text =
                    await OcrService.ExtractTextAsync(image);

                // Já copia (para colar na hora) e mostra o texto numa
                // janela, junto com a imagem de onde ele foi lido
                bool copied =
                    !string.IsNullOrWhiteSpace(text) &&
                    ClipboardHelper.SetText(text);

                OcrResultWindow.ShowStandalone(text, image, copied);
            }
            catch (Exception ex)
            {
                app?.Notify("Não foi possível ler o texto", ex.Message);
            }
        }


        // =====================================================
        // CAPTURA FINALIZADA: SALVAR E HISTÓRICO
        // =====================================================

        private void CaptureCompleted(
            BitmapSource finalImage)
        {
            AppSettings settings =
                SettingsService.Current;

            if (settings.AutoSave)
            {
                try
                {
                    ImageStore.AutoSave(finalImage);
                }
                catch (Exception ex)
                {
                    (Application.Current as App)?.Notify(
                        "Não foi possível salvar automaticamente",
                        ex.Message);
                }
            }

            if (settings.KeepHistory)
            {
                try
                {
                    ImageStore.AddToHistory(finalImage);
                }
                catch
                {
                    // Histórico é opcional: não atrapalha a captura
                }

                RefreshHistory();
            }
        }


        // =====================================================
        // HISTÓRICO
        // =====================================================

        private const int RecentOnCapturePage = 6;


        public void RefreshHistory()
        {
            List<string> files =
                SettingsService.Current.KeepHistory
                    ? ImageStore.GetHistory()
                    : new List<string>();

            FillThumbnails(RecentCapturesPanel, files.Take(RecentOnCapturePage));
            FillThumbnails(HistoryPanel, files);

            Visibility empty =
                files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            RecentEmptyState.Visibility = empty;
            HistoryEmptyState.Visibility = empty;

            HistoryCountText.Text =
                files.Count == 0
                    ? "Nenhuma captura guardada"
                    : $"{files.Count} de até {ImageStore.HistoryLimit} capturas guardadas neste computador";
        }


        private void FillThumbnails(
            Panel panel,
            IEnumerable<string> files)
        {
            panel.Children.Clear();

            foreach (string file in files)
            {
                BitmapSource thumbnail;

                try
                {
                    thumbnail = ImageStore.Load(file, 320);
                }
                catch
                {
                    continue;
                }

                DateTime created =
                    File.GetCreationTime(file);

                // Miniatura + data embaixo + ações ao passar o mouse
                Grid content = new Grid();

                content.Children.Add(
                    new Image
                    {
                        Source = thumbnail,
                        Stretch = Stretch.UniformToFill
                    });

                content.Children.Add(
                    new Border
                    {
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Background = new SolidColorBrush(Color.FromArgb(205, 15, 17, 21)),
                        Padding = new Thickness(7, 3, 7, 3),
                        Child = new TextBlock
                        {
                            Text = RelativeTime(created),
                            Foreground = Brushes.White,
                            FontSize = 11
                        }
                    });

                StackPanel actions =
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 5, 5, 0),
                        Visibility = Visibility.Collapsed
                    };

                actions.Children.Add(ThumbAction("Copiar", () =>
                {
                    if (TryLoad(file) is BitmapSource image)
                        ClipboardHelper.SetImage(image, excludeFromHistory: false);
                }));

                actions.Children.Add(ThumbAction("Fixar", () =>
                {
                    if (TryLoad(file) is BitmapSource image)
                        PinWindow.Pin(image);
                }));

                actions.Children.Add(ThumbAction("Excluir", () =>
                {
                    ImageStore.DeleteFromHistory(file);
                    RefreshHistory();
                }));

                content.Children.Add(actions);

                Button button =
                    new Button
                    {
                        Style = (Style)FindResource("HistoryThumbnail"),
                        Tag = file,
                        ToolTip = $"{created:dd/MM/yyyy HH:mm:ss}\nClique para abrir no editor",
                        Content = content,
                        ContextMenu = CreateHistoryMenu(file)
                    };

                System.Windows.Automation.AutomationProperties.SetName(
                    button,
                    $"Captura de {created:dd/MM/yyyy HH:mm}");

                button.MouseEnter += (_, _) => actions.Visibility = Visibility.Visible;
                button.MouseLeave += (_, _) => actions.Visibility = Visibility.Collapsed;
                button.GotKeyboardFocus += (_, _) => actions.Visibility = Visibility.Visible;
                button.LostKeyboardFocus += (_, _) => actions.Visibility = Visibility.Collapsed;

                button.Click += (_, _) => OpenFromHistory(file);

                panel.Children.Add(button);
            }
        }


        private Button ThumbAction(
            string text,
            Action action)
        {
            Button button =
                new Button
                {
                    Content = text,
                    Style = (Style)FindResource("ThumbActionButton")
                };

            button.Click +=
                (_, e) =>
                {
                    e.Handled = true;
                    action();
                };

            return button;
        }


        private static string RelativeTime(
            DateTime time)
        {
            TimeSpan age =
                DateTime.Now - time;

            if (age.TotalMinutes < 1)
                return "agora";

            if (age.TotalMinutes < 60)
                return $"há {(int)age.TotalMinutes} min";

            if (time.Date == DateTime.Today)
                return $"hoje {time:HH:mm}";

            if (time.Date == DateTime.Today.AddDays(-1))
                return $"ontem {time:HH:mm}";

            return $"{time:dd/MM HH:mm}";
        }


        private ContextMenu CreateHistoryMenu(
            string file)
        {
            ContextMenu menu = new ContextMenu();

            void Add(string header, Action action)
            {
                MenuItem item = new MenuItem { Header = header };
                item.Click += (_, _) => action();
                menu.Items.Add(item);
            }

            Add("Abrir no editor", () => OpenFromHistory(file));

            Add("Copiar", () =>
            {
                if (TryLoad(file) is BitmapSource image)
                    ClipboardHelper.SetImage(image, excludeFromHistory: false);
            });

            Add("Fixar na tela", () =>
            {
                if (TryLoad(file) is BitmapSource image)
                    PinWindow.Pin(image);
            });

            Add("Mostrar na pasta", () => ShowInExplorer(file));

            menu.Items.Add(new Separator());

            Add("Excluir do histórico", () =>
            {
                ImageStore.DeleteFromHistory(file);
                RefreshHistory();
            });

            return menu;
        }


        private void OpenFromHistory(
            string file)
        {
            if (TryLoad(file) is not BitmapSource image)
            {
                RefreshHistory();
                return;
            }

            new EditorWindow(image) { Owner = this }.ShowDialog();
        }


        private static BitmapSource? TryLoad(
            string file)
        {
            try
            {
                return ImageStore.Load(file);
            }
            catch
            {
                return null;
            }
        }


        private void OpenHistoryFolder_Click(
            object sender,
            RoutedEventArgs e)
        {
            Directory.CreateDirectory(ImageStore.HistoryFolder);

            Process.Start(new ProcessStartInfo
            {
                FileName = ImageStore.HistoryFolder,
                UseShellExecute = true
            });
        }


        private void ClearHistory_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (
                MessageBox.Show(
                    "Apagar todas as capturas do histórico deste computador?\n\nOs arquivos que você salvou em outras pastas não são afetados.",
                    "CapturaTela",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes
            )
            {
                return;
            }

            ImageStore.ClearHistory();
            RefreshHistory();
        }


        private void ShowAllHistory_Click(
            object sender,
            RoutedEventArgs e)
        {
            HistoryMenuButton.IsChecked = true;
        }


        private static void ShowInExplorer(
            string file)
        {
            try
            {
                Process.Start("explorer.exe", $"/select,\"{file}\"");
            }
            catch
            {
                // Explorer indisponível
            }
        }


        // =====================================================
        // AUXILIARES DO FLUXO
        // =====================================================

        private static void CloseOpenEditors()
        {
            foreach (EditorWindow editor in Application.Current.Windows.OfType<EditorWindow>().ToList())
                editor.CloseWithoutPrompt();
        }


        private static void CloseQuickActions()
        {
            foreach (QuickActionsWindow window in Application.Current.Windows.OfType<QuickActionsWindow>().ToList())
                window.SafeClose();
        }


        // =====================================================
        // RESTAURA JANELA PRINCIPAL
        // =====================================================

        private void RestoreMainWindow(
            WindowState previousState)
        {
            Show();

            if (previousState == WindowState.Minimized)
            {
                WindowState = WindowState.Minimized;
                return;
            }

            WindowState = previousState;

            Activate();

            Topmost = true;
            Topmost = false;

            Focus();
        }
    }
}
