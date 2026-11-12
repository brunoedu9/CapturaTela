using CapturaTela.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace CapturaTela
{
    /*
     * Barra flutuante enquanto os passos são gravados:
     * indicador, contador, tempo, Pausar, Concluir e Cancelar.
     *
     * A barra é excluída das capturas de tela (o Windows não a
     * inclui nos prints), então não aparece nos passos.
     */
    public partial class RecorderToolbarWindow : Window
    {
        private readonly StepRecorder _recorder;

        private readonly DispatcherTimer _clock =
            new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        private DateTime _started = DateTime.Now;

        private TimeSpan _pausedTotal;

        private DateTime? _pausedAt;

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
            _recorder.StepsChanged += UpdateCount;

            _recorder.WholeScreen = SettingsService.Current.StepsWholeScreen;
            UpdateScopeButton();

            _clock.Tick += (_, _) => UpdateCount();
            _clock.Start();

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
                _recorder.StepsChanged -= UpdateCount;
            };
        }


        private void Window_SourceInitialized(
            object? sender,
            EventArgs e)
        {
            // Fora dos prints (Windows 10 2004+)
            SetWindowDisplayAffinity(
                new WindowInteropHelper(this).Handle,
                WdaExcludeFromCapture);
        }


        private void Window_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
            }
        }


        private void UpdateCount()
        {
            TimeSpan elapsed =
                (_pausedAt ?? DateTime.Now) - _started - _pausedTotal;

            int count = _recorder.Steps.Count;

            CountText.Text =
                $"{count} {(count == 1 ? "passo" : "passos")} • {(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        }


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

            Close();
            Cancelled?.Invoke();
        }


        private const uint WdaExcludeFromCapture = 0x00000011;

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    }
}
