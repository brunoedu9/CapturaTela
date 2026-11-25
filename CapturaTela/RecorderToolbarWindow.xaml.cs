using CapturaTela.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CapturaTela
{
    /*
     * Barra flutuante enquanto os passos são gravados.
     *
     * - Contagem de 3 segundos antes de começar (com dica na 1ª vez)
     * - Contador e tempo; "Passo N registrado" a cada clique
     * - ↶ desfaz o último passo; Comentário escreve uma observação
     * - ⚙ opções: texto digitado, rolagem, tela inteira
     * - Pausar; Concluir; Cancelar
     * - Recolhe para uma pílula discreta quando o mouse sai (volta ao passar)
     * - Atalhos: Ctrl + Shift + F9 (pausar) e Ctrl + Shift + F10 (concluir)
     * - Fora dos prints (o Windows não a inclui nas capturas)
     * - Rascunho automático a cada passo
     */
    public partial class RecorderToolbarWindow : Window
    {
        private const int HotkeyPause = 0x5301;
        private const int HotkeyFinish = 0x5302;

        private readonly StepRecorder _recorder;

        private readonly DispatcherTimer _clock =
            new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        private readonly DispatcherTimer _flashTimer =
            new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };

        private readonly DispatcherTimer _countdownTimer =
            new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        private readonly DispatcherTimer _collapseTimer =
            new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };

        private readonly string _draftTitle =
            $"Procedimento - {DateTime.Now:dd/MM/yyyy HH:mm}";

        private GlobalHotkeyService? _hotkeys;

        private DateTime _started = DateTime.Now;
        private TimeSpan _pausedTotal;
        private DateTime? _pausedAt;
        private int _lastCount;
        private bool _finished;

        private int _countdown = 3;
        private bool _counting = true;
        private readonly bool _firstTime;
        private bool _compact;
        private bool _menuOpen;
        private bool _hotkeysFailed;
        private double? _centerX;


        /// <summary>Gravação concluída (passos para revisar).</summary>
        public event Action<List<RecordedStep>>? Finished;

        /// <summary>Gravação cancelada pelo usuário.</summary>
        public event Action? Cancelled;


        public RecorderToolbarWindow(
            StepRecorder recorder)
        {
            InitializeComponent();

            _recorder = recorder;
            _recorder.StepsChanged += OnStepsChanged;

            _recorder.WholeScreen = SettingsService.Current.StepsWholeScreen;
            _recorder.RecordTypedText = SettingsService.Current.StepsRecordText;
            _recorder.RecordScroll = SettingsService.Current.StepsRecordScroll;

            // Nada é gravado durante a contagem
            if (_recorder.IsRecording)
                _recorder.Pause();

            _firstTime = !SettingsService.Current.StepsHintShown;

            if (_firstTime)
            {
                SettingsService.Current.StepsHintShown = true;
                SettingsService.Save();
            }

            CountText.Text =
                _firstTime
                    ? "Cada clique vira um passo com print"
                    : "Prepare a tela";

            UpdateHint();

            _clock.Tick += (_, _) => UpdateCount();

            _countdownTimer.Tick += (_, _) =>
            {
                _countdown--;

                if (_countdown <= 0)
                    BeginRecording();
                else if (!_flashTimer.IsEnabled)
                    StatusText.Text = $"Começando em {_countdown}…";
            };

            _countdownTimer.Start();

            _collapseTimer.Tick += (_, _) =>
            {
                _collapseTimer.Stop();
                Collapse();
            };

            _flashTimer.Tick += (_, _) =>
            {
                _flashTimer.Stop();

                StatusText.Text =
                    _counting ? $"Começando em {_countdown}…"
                    : _recorder.IsPaused ? "Gravação pausada"
                    : "Gravando passos";

                StatusText.Foreground = new SolidColorBrush(Color.FromRgb(230, 232, 236));
            };

            Loaded += (_, _) =>
            {
                // Topo, no centro da área de trabalho principal
                Rect area = SystemParameters.WorkArea;
                Left = area.Left + (area.Width - ActualWidth) / 2;
                Top = area.Top + 8;
                _centerX = Left + ActualWidth / 2;
            };

            SizeChanged += (_, e) =>
            {
                // Recolher/expandir mantém a barra centrada onde estava
                if (_centerX is double center)
                    Left = center - e.NewSize.Width / 2;
            };

            LocationChanged += (_, _) =>
            {
                if (_centerX != null)
                    _centerX = Left + ActualWidth / 2;
            };

            Closed += (_, _) =>
            {
                _clock.Stop();
                _flashTimer.Stop();
                _countdownTimer.Stop();
                _collapseTimer.Stop();
                _hotkeys?.Dispose();
                _recorder.StepsChanged -= OnStepsChanged;
            };
        }


        private void Window_SourceInitialized(
            object? sender,
            EventArgs e)
        {
            // Fora dos prints (Windows 10 2004+)
            SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, WdaExcludeFromCapture);

            // Atalhos para não precisar clicar na barra
            _hotkeys = new GlobalHotkeyService(this);
            _hotkeys.Define(HotkeyPause, Key.F9, () => Pause_Click(this, new RoutedEventArgs()));
            _hotkeys.Define(HotkeyFinish, Key.F10, () => Finish_Click(this, new RoutedEventArgs()));

            _hotkeysFailed = _hotkeys.RegisterAll().Count > 0;
            UpdateHint();
        }


        private void Window_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            if (e.OriginalSource is TextBox)
                return;

            try { DragMove(); } catch (InvalidOperationException) { }
        }


        private void UpdateHint()
        {
            string keys =
                _hotkeysFailed
                    ? "Atalhos indisponíveis (em uso por outro programa)"
                    : "Ctrl + Shift + F9 pausa  •  Ctrl + Shift + F10 conclui";

            string typing =
                _recorder.RecordTypedText
                    ? "o texto digitado é registrado (senhas nunca)"
                    : "o texto digitado não é gravado";

            HintText.Text = $"{keys}  •  {typing}";
        }


        // =====================================================
        // CONTAGEM E MODO RECOLHIDO
        // =====================================================

        private void BeginRecording()
        {
            if (!_counting || _finished)
                return;

            _counting = false;
            _countdownTimer.Stop();

            _started = DateTime.Now;
            _recorder.Resume();

            RecordingDot.Fill = new SolidColorBrush(Color.FromRgb(255, 59, 48));
            StatusText.Text = "Gravando passos";
            PauseButton.Content = "Pausar";

            UpdateCount();
            _clock.Start();

            if (!IsMouseOver)
                ScheduleCollapse();
        }


        private void ScheduleCollapse()
        {
            _collapseTimer.Stop();

            if (!_counting && !_compact)
                _collapseTimer.Start();
        }


        // Só o indicador, o status e a contagem: sai do caminho
        private void Collapse()
        {
            if (
                _counting || _finished || _compact || _menuOpen ||
                IsMouseOver ||
                CommentPanel.Visibility == Visibility.Visible ||
                (_firstTime && _recorder.Steps.Count == 0)
            )
            {
                return;
            }

            _compact = true;
            ButtonsPanel.Visibility = Visibility.Collapsed;
            HintText.Visibility = Visibility.Collapsed;
            StatusPanel.MinWidth = 0;
            StatusPanel.Margin = new Thickness(0, 0, 2, 0);
            Bar.Padding = new Thickness(11, 6, 11, 6);
            Bar.Opacity = 0.92;
        }


        private void Expand()
        {
            _collapseTimer.Stop();

            if (!_compact)
                return;

            _compact = false;
            ButtonsPanel.Visibility = Visibility.Visible;
            HintText.Visibility = Visibility.Visible;
            StatusPanel.MinWidth = 150;
            StatusPanel.Margin = new Thickness(0, 0, 8, 0);
            Bar.Padding = new Thickness(12, 8, 12, 8);
            Bar.Opacity = 1;
        }


        private void Window_MouseEnter(
            object sender,
            MouseEventArgs e)
        {
            Expand();
        }


        private void Window_MouseLeave(
            object sender,
            MouseEventArgs e)
        {
            ScheduleCollapse();
        }


        // =====================================================
        // PASSOS
        // =====================================================

        private void OnStepsChanged()
        {
            int count = _recorder.Steps.Count;

            // Confirmação visual de cada passo novo
            if (count > _lastCount)
                Flash($"Passo {count} registrado", Color.FromRgb(74, 222, 128));

            _lastCount = count;

            UndoButton.IsEnabled = count > 0;
            CommentButton.IsEnabled = count > 0;

            UpdateCount();

            // 1ª gravação: a barra só recolhe depois do primeiro passo
            if (_firstTime && count == 1 && !IsMouseOver)
                ScheduleCollapse();

            // Rascunho automático
            StepsDraftStore.ScheduleSave(() => (_draftTitle, "", _recorder.Steps.ToList()));
        }


        private void Flash(string text, Color color)
        {
            StatusText.Text = text;
            StatusText.Foreground = new SolidColorBrush(color);

            CountText.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(350)));

            _flashTimer.Stop();
            _flashTimer.Start();
        }


        private void UpdateCount()
        {
            if (_counting)
                return;

            TimeSpan elapsed =
                (_pausedAt ?? DateTime.Now) - _started - _pausedTotal;

            int count = _recorder.Steps.Count;

            CountText.Text =
                $"{count} {(count == 1 ? "passo" : "passos")} • {(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        }


        private void Undo_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_recorder.RemoveLast())
                Flash("Último passo removido", Color.FromRgb(251, 191, 36));
        }


        // =====================================================
        // COMENTÁRIO
        // =====================================================

        private void Comment_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommentPanel.Visibility =
                CommentPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

            if (CommentPanel.Visibility == Visibility.Visible)
            {
                Activate();
                CommentBox.Focus();
            }
        }


        private void SaveComment_Click(
            object sender,
            RoutedEventArgs e)
        {
            SaveComment();
        }


        private void CommentBox_KeyDown(
            object sender,
            KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                SaveComment();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CommentBox.Clear();
                CommentPanel.Visibility = Visibility.Collapsed;
                e.Handled = true;
            }
        }


        private void SaveComment()
        {
            if (!string.IsNullOrWhiteSpace(CommentBox.Text))
            {
                _recorder.AddNoteToLast(CommentBox.Text);
                Flash($"Comentário no passo {_recorder.Steps.Count}", Color.FromRgb(139, 143, 255));
            }

            CommentBox.Clear();
            CommentPanel.Visibility = Visibility.Collapsed;

            if (!IsMouseOver)
                ScheduleCollapse();
        }


        // =====================================================
        // OPÇÕES, PAUSA, CONCLUIR, CANCELAR
        // =====================================================

        private void Options_Click(
            object sender,
            RoutedEventArgs e)
        {
            ContextMenu menu =
                new ContextMenu
                {
                    PlacementTarget = OptionsButton,
                    Placement = PlacementMode.Bottom
                };

            menu.Items.Add(Option(
                "Registrar o que eu digitar (senhas nunca)",
                "Os passos dizem o valor preenchido, ex.: Preencha o campo “Nome” com “Maria”.\nCampos de senha nunca são lidos.",
                _recorder.RecordTypedText,
                on =>
                {
                    _recorder.RecordTypedText = on;
                    SettingsService.Current.StepsRecordText = on;
                    UpdateHint();
                }));

            menu.Items.Add(Option(
                "Registrar rolagem da página",
                "Rolar com a roda do mouse vira um passo (“Role a página para baixo…”).",
                _recorder.RecordScroll,
                on =>
                {
                    _recorder.RecordScroll = on;
                    SettingsService.Current.StepsRecordScroll = on;
                }));

            menu.Items.Add(new Separator());

            menu.Items.Add(Option(
                "Print da tela inteira (em vez da janela clicada)",
                "Desligado: cada print mostra só a janela onde foi o clique, mais legível no PDF.",
                _recorder.WholeScreen,
                on =>
                {
                    _recorder.WholeScreen = on;
                    SettingsService.Current.StepsWholeScreen = on;
                }));

            menu.Closed += (_, _) =>
            {
                _menuOpen = false;

                if (!IsMouseOver)
                    ScheduleCollapse();
            };

            _menuOpen = true;
            menu.IsOpen = true;
        }


        private static MenuItem Option(
            string header,
            string tooltip,
            bool isChecked,
            Action<bool> changed)
        {
            MenuItem item =
                new MenuItem
                {
                    Header = header,
                    ToolTip = tooltip,
                    IsCheckable = true,
                    IsChecked = isChecked
                };

            item.Click += (_, _) =>
            {
                changed(item.IsChecked);
                SettingsService.Save();
            };

            return item;
        }


        private void Pause_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_finished)
                return;

            // Durante a contagem: começar agora
            if (_counting)
            {
                BeginRecording();
                return;
            }

            if (_recorder.IsPaused)
            {
                _recorder.Resume();

                if (_pausedAt is DateTime pausedAt)
                    _pausedTotal += DateTime.Now - pausedAt;

                _pausedAt = null;

                PauseButton.Content = "Pausar";
                StatusText.Text = "Gravando passos";
                RecordingDot.Visibility = Visibility.Visible;
                UpdateCount();
            }
            else
            {
                _recorder.Pause();
                _pausedAt = DateTime.Now;

                PauseButton.Content = "Continuar";
                StatusText.Text = "Gravação pausada";
                RecordingDot.Visibility = Visibility.Hidden;
            }
        }


        private void Finish_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_finished)
                return;

            _finished = true;
            _countdownTimer.Stop();

            if (CommentPanel.Visibility == Visibility.Visible)
                SaveComment();

            _recorder.Stop();

            // Espera os últimos passos (digitação, círculo do clique) entrarem
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    List<RecordedStep> steps = _recorder.Steps.ToList();
                    Close();
                    Finished?.Invoke(steps);
                }),
                DispatcherPriority.ContextIdle);
        }


        private void Cancel_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (
                _recorder.Steps.Count > 0 &&
                MessageBox.Show(
                    this,
                    $"Descartar os {_recorder.Steps.Count} passos gravados?",
                    "CapturaTela",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes
            )
            {
                return;
            }

            _finished = true;
            _countdownTimer.Stop();
            _recorder.Stop();

            StepsDraftStore.Delete();

            Close();
            Cancelled?.Invoke();
        }


        private const uint WdaExcludeFromCapture = 0x00000011;

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    }
}
