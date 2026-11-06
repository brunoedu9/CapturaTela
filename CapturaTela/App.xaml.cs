using CapturaTela.Services;
using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CapturaTela
{
    public partial class App : Application
    {
        private GlobalHotkeyService? _globalHotkeyService;
        private TrayIconService? _trayIconService;
        private MainWindow? _mainWindow;

        private bool _updatingHotkeyToggle;
        private bool _updatingStartupToggle;
        private bool _isExiting;
        private bool _trayNotificationShown;

        private enum HotkeyStatus
        {
            Active,
            Disabled,
            Error
        }

        // =========================================================
        // INICIALIZAÇÃO
        // =========================================================

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool startMinimized =
                e.Args.Any(
                    argument =>
                        argument.Equals(
                            "--minimized",
                            StringComparison.OrdinalIgnoreCase
                        )
                );

            ShutdownMode =
                ShutdownMode.OnExplicitShutdown;

            _mainWindow =
                new MainWindow();

            MainWindow =
                _mainWindow;

            _mainWindow.Closing +=
                MainWindow_Closing;

            InitializeGlobalHotkey();
            InitializeTrayIcon();
            InitializeStartupSetting();

            if (!startMinimized)
            {
                _mainWindow.Show();
            }
        }

        // =========================================================
        // CHAMADA PÚBLICA DE NOVA CAPTURA
        // =========================================================

        public void RequestAreaCapture()
        {
            ExecuteAreaCapture();
        }

        // =========================================================
        // INICIAR COM O WINDOWS
        // =========================================================

        private void InitializeStartupSetting()
        {
            if (_mainWindow == null)
                return;

            bool enabled =
                StartupService.IsEnabled();

            SetStartupToggleValue(enabled);

            UpdateStartupStatus(enabled);

            _mainWindow
                .StartupToggle
                .Checked +=
                StartupToggle_Checked;

            _mainWindow
                .StartupToggle
                .Unchecked +=
                StartupToggle_Unchecked;
        }

        private void StartupToggle_Checked(
            object sender,
            RoutedEventArgs e)
        {
            if (_updatingStartupToggle)
                return;

            try
            {
                StartupService.SetEnabled(true);

                UpdateStartupStatus(true);
            }
            catch
            {
                SetStartupToggleValue(false);

                if (_mainWindow != null)
                {
                    _mainWindow
                        .StartupStatusText
                        .Text =
                        "Não foi possível configurar a inicialização automática.";

                    _mainWindow
                        .StartupStatusText
                        .Foreground =
                        CreateBrush("#B45309");
                }
            }
        }

        private void StartupToggle_Unchecked(
            object sender,
            RoutedEventArgs e)
        {
            if (_updatingStartupToggle)
                return;

            try
            {
                StartupService.SetEnabled(false);

                UpdateStartupStatus(false);
            }
            catch
            {
                if (_mainWindow != null)
                {
                    _mainWindow
                        .StartupStatusText
                        .Text =
                        "Não foi possível alterar a inicialização automática.";

                    _mainWindow
                        .StartupStatusText
                        .Foreground =
                        CreateBrush("#B45309");
                }
            }
        }

        private void SetStartupToggleValue(bool value)
        {
            if (_mainWindow == null)
                return;

            _updatingStartupToggle = true;

            _mainWindow
                .StartupToggle
                .IsChecked = value;

            _updatingStartupToggle = false;
        }

        private void UpdateStartupStatus(bool enabled)
        {
            if (_mainWindow == null)
                return;

            if (enabled)
            {
                _mainWindow
                    .StartupStatusText
                    .Text =
                    "Ativo • iniciará automaticamente em segundo plano";

                _mainWindow
                    .StartupStatusText
                    .Foreground =
                    CreateBrush("#15803D");
            }
            else
            {
                _mainWindow
                    .StartupStatusText
                    .Text =
                    "Desativado";

                _mainWindow
                    .StartupStatusText
                    .Foreground =
                    CreateBrush("#64748B");
            }
        }

        // =========================================================
        // BANDEJA DO WINDOWS
        // =========================================================

        private void InitializeTrayIcon()
        {
            _trayIconService =
                new TrayIconService();

            _trayIconService.OpenRequested +=
                ShowMainWindow;

            _trayIconService.CaptureRequested +=
                ExecuteAreaCapture;

            _trayIconService.ExitRequested +=
                ExitApplication;
        }

        private void MainWindow_Closing(
            object? sender,
            CancelEventArgs e)
        {
            if (_isExiting)
                return;

            e.Cancel = true;

            _mainWindow?.Hide();

            if (!_trayNotificationShown)
            {
                _trayNotificationShown = true;

                _trayIconService?.ShowNotification(
                    "CapturaTela continua ativo",
                    "Use Ctrl + Shift + S para capturar ou abra pelo ícone perto do relógio."
                );
            }
        }

        private void ShowMainWindow()
        {
            if (_mainWindow == null)
                return;

            _mainWindow.Dispatcher.Invoke(
                () =>
                {
                    if (!_mainWindow.IsVisible)
                    {
                        _mainWindow.Show();
                    }

                    if (
                        _mainWindow.WindowState ==
                        WindowState.Minimized
                    )
                    {
                        _mainWindow.WindowState =
                            WindowState.Normal;
                    }

                    _mainWindow.Activate();

                    _mainWindow.Topmost = true;
                    _mainWindow.Topmost = false;

                    _mainWindow.Focus();
                });
        }

        private void ExitApplication()
        {
            if (_mainWindow == null)
            {
                Shutdown();
                return;
            }

            _mainWindow.Dispatcher.Invoke(
                () =>
                {
                    _isExiting = true;

                    _globalHotkeyService?.Dispose();
                    _trayIconService?.Dispose();

                    _mainWindow.Close();

                    Shutdown();
                });
        }

        // =========================================================
        // ATALHO GLOBAL
        // =========================================================

        private void InitializeGlobalHotkey()
        {
            if (_mainWindow == null)
                return;

            _globalHotkeyService =
                new GlobalHotkeyService(
                    _mainWindow,
                    ExecuteAreaCapture
                );

            bool registered =
                _globalHotkeyService.Register();

            if (registered)
            {
                SetHotkeyToggleValue(true);

                UpdateHotkeyStatus(
                    HotkeyStatus.Active);
            }
            else
            {
                SetHotkeyToggleValue(false);

                UpdateHotkeyStatus(
                    HotkeyStatus.Error);
            }

            _mainWindow
                .GlobalHotkeyToggle
                .Checked +=
                GlobalHotkeyToggle_Checked;

            _mainWindow
                .GlobalHotkeyToggle
                .Unchecked +=
                GlobalHotkeyToggle_Unchecked;
        }

        private void GlobalHotkeyToggle_Checked(
            object sender,
            RoutedEventArgs e)
        {
            if (_updatingHotkeyToggle)
                return;

            if (_globalHotkeyService == null)
                return;

            bool registered =
                _globalHotkeyService.Register();

            if (registered)
            {
                UpdateHotkeyStatus(
                    HotkeyStatus.Active);
            }
            else
            {
                SetHotkeyToggleValue(false);

                UpdateHotkeyStatus(
                    HotkeyStatus.Error);
            }
        }

        private void GlobalHotkeyToggle_Unchecked(
            object sender,
            RoutedEventArgs e)
        {
            if (_updatingHotkeyToggle)
                return;

            _globalHotkeyService?
                .Unregister();

            UpdateHotkeyStatus(
                HotkeyStatus.Disabled);
        }

        private void SetHotkeyToggleValue(bool value)
        {
            if (_mainWindow == null)
                return;

            _updatingHotkeyToggle = true;

            _mainWindow
                .GlobalHotkeyToggle
                .IsChecked = value;

            _updatingHotkeyToggle = false;
        }

        // =========================================================
        // EXECUTAR NOVA CAPTURA
        // =========================================================

        private void ExecuteAreaCapture()
        {
            MainWindow? mainWindow = _mainWindow;

            if (mainWindow == null || _isExiting)
                return;

            /*
             * A MainWindow controla todo o fluxo (esconder,
             * capturar, editor e se deve reaparecer depois).
             * BeginInvoke garante que o pedido rode na thread
             * da interface, depois do evento atual terminar.
             *
             * Obs.: dentro do App, "MainWindow" sozinho é a
             * propriedade Application.MainWindow, por isso o
             * nome completo do tipo no enum.
             */
            mainWindow.Dispatcher.BeginInvoke(
                new Action(
                    () =>
                    {
                        if (!_isExiting)
                        {
                            mainWindow.RequestCapture(
                                CapturaTela.MainWindow.CaptureMode.Area
                            );
                        }
                    }
                )
            );
        }

        // =========================================================
        // STATUS VISUAL DO ATALHO
        // =========================================================

        private void UpdateHotkeyStatus(
            HotkeyStatus status)
        {
            if (_mainWindow == null)
                return;

            Border? badge =
                _mainWindow
                    .HotkeyStatusIcon
                    .Parent
                as Border;

            switch (status)
            {
                case HotkeyStatus.Active:

                    _mainWindow
                        .HotkeyStatusIcon
                        .Data =
                        (Geometry)_mainWindow
                            .FindResource(
                                "CheckIcon");

                    _mainWindow
                        .HotkeyStatusIcon
                        .Stroke =
                        CreateBrush(
                            "#16A34A");

                    if (badge != null)
                    {
                        badge.Background =
                            CreateBrush(
                                "#DCFCE7");
                    }

                    _mainWindow
                        .HotkeyStatusText
                        .Text =
                        "Atalho registrado • Ctrl + Shift + S";

                    _mainWindow
                        .HotkeyStatusText
                        .Foreground =
                        CreateBrush(
                            "#15803D");

                    break;

                case HotkeyStatus.Disabled:

                    _mainWindow
                        .HotkeyStatusIcon
                        .Data =
                        (Geometry)_mainWindow
                            .FindResource(
                                "CheckIcon");

                    _mainWindow
                        .HotkeyStatusIcon
                        .Stroke =
                        CreateBrush(
                            "#64748B");

                    if (badge != null)
                    {
                        badge.Background =
                            CreateBrush(
                                "#F1F5F9");
                    }

                    _mainWindow
                        .HotkeyStatusText
                        .Text =
                        "Atalho desativado";

                    _mainWindow
                        .HotkeyStatusText
                        .Foreground =
                        CreateBrush(
                            "#64748B");

                    break;

                case HotkeyStatus.Error:

                    _mainWindow
                        .HotkeyStatusIcon
                        .Data =
                        (Geometry)_mainWindow
                            .FindResource(
                                "AlertIcon");

                    _mainWindow
                        .HotkeyStatusIcon
                        .Stroke =
                        CreateBrush(
                            "#D97706");

                    if (badge != null)
                    {
                        badge.Background =
                            CreateBrush(
                                "#FEF3C7");
                    }

                    _mainWindow
                        .HotkeyStatusText
                        .Text =
                        "Não foi possível registrar Ctrl + Shift + S";

                    _mainWindow
                        .HotkeyStatusText
                        .Foreground =
                        CreateBrush(
                            "#B45309");

                    break;
            }
        }

        private static Brush CreateBrush(
            string color)
        {
            return (Brush)new BrushConverter()
                .ConvertFromString(
                    color
                )!;
        }

        // =========================================================
        // ENCERRAMENTO
        // =========================================================

        protected override void OnExit(
            ExitEventArgs e)
        {
            _globalHotkeyService?
                .Dispose();

            _trayIconService?
                .Dispose();

            base.OnExit(e);
        }
    }
}
