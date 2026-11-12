using CapturaTela.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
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
     * - Contador e tempo; "Passo N registrado" a cada clique
     * - ↶ desfaz o último passo; Comentário escreve uma observação
     * - Janela / Tela inteira; Pausar; Concluir; Cancelar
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

        private readonly string _draftTitle =
            $"Procedimento - {DateTime.Now:dd/MM/yyyy HH:mm}";

        private GlobalHotkeyService? _hotkeys;

        private readonly DateTime _started = DateTime.Now;
        private TimeSpan _pausedTotal;
        private DateTime? _pausedAt;
        private int _lastCount;
        private bool _finished;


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
            UpdateScopeButton();

            _clock.Tick += (_, _) => UpdateCount();
            _clock.Start();

            _flashTimer.Tick += (_, _) =>
            {
                _flashTimer.Stop();
                StatusText.Text = _recorder.IsPaused ? "Gravação pausada" : "Gravando passos";
                StatusText.Foreground = new SolidColorBrush(Color.FromRgb(230, 232, 236));
            };

            Loaded += (_, _) =>
            {
                // Topo, no centro da área de trabalho principal
                Rect area = SystemParameters.WorkArea;
                Left = area.Left + (area.Width - ActualWidth) / 2;
                Top = area.Top + 8;
            };

            Closed += (_, _) =>
            {
                _clock.Stop();
                _flashTimer.Stop();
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

            List<int> failed = _hotkeys.RegisterAll();

            if (failed.Count > 0)
                HintText.Text = "Atalhos indisponíveis (em uso por outro programa)  •  o texto digitado não é gravado";
        }


        private void Window_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            if (e.OriginalSource is System.Windows.Controls.TextBox)
                return;

            try { DragMove(); } catch (InvalidOperationException) { }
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
        }


        // =====================================================
        // ESCOPO, PAUSA, CONCLUIR, CANCELAR
        // =====================================================

        private void Scope_Click(
            object sender,
            RoutedEventArgs e)
        {
            _recorder.WholeScreen = !_recorder.WholeScreen;

            SettingsService.Current.StepsWholeScreen = _recorder.WholeScreen;
            SettingsService.Save();

            UpdateScopeButton();
        }


        private void UpdateScopeButton()
        {
            ScopeButton.Content =
                _recorder.WholeScreen ? "Tela inteira" : "Janela";
        }


        private void Pause_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_finished)
                return;

            if (_recorder.IsPaused)
            {
                _recorder.Resume();

                if (_pausedAt is DateTime pausedAt)
                    _pausedTotal += DateTime.Now - pausedAt;

                _pausedAt = null;

                PauseButton.Content = "Pausar";
                StatusText.Text = "Gravando passos";
                RecordingDot.Visibility = Visibility.Visible;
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
