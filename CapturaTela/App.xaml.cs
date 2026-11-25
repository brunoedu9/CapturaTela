using CapturaTela.Services;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CapturaTela
{
    public partial class App : Application
    {
        private GlobalHotkeyService? _globalHotkeyService;
        private TrayIconService? _trayIconService;
        private UpdateService? _updateService;
        private MainWindow? _mainWindow;

        private bool _updatingHotkeyToggle;
        private bool _updatingStartupToggle;
        private bool _isExiting;
        private bool _trayNotificationShown;

        // O que acontece ao clicar no balão da bandeja
        private Action? _balloonAction;

        // Evita repetir o aviso da mesma versão
        private string? _notifiedUpdateVersion;

        // =========================================================
        // INSTÂNCIA ÚNICA
        // =========================================================
        //
        // O mutex garante uma única cópia por usuário. Se o app for
        // aberto de novo (Menu Iniciar, atalho, .exe), a cópia nova
        // só sinaliza o evento e fecha; a cópia que já está rodando
        // traz a janela principal para a frente.

        private const string InstanceId =
            "CapturaTela-5B1E9C42-SingleInstance";

        private Mutex? _instanceMutex;

        private bool _ownsInstanceMutex;

        private EventWaitHandle? _activateEvent;


        private const int HotkeyArea = 0x4354;

        private const int HotkeyText = 0x4355;

        private const int HotkeySteps = 0x4356;

        // Atalho de texto indisponível (em uso por outro programa)
        private bool _textHotkeyFailed;

        // Atalho do gravador de passos indisponível
        private bool _stepsHotkeyFailed;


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


            if (!AcquireSingleInstance(startMinimized))
            {
                // Já existe uma cópia rodando: ela foi avisada
                Shutdown();
                return;
            }

            // Cores da janela principal conforme o tema do Windows
            ThemeService.Apply(Resources);

            _mainWindow =
                new MainWindow();

            ThemeService.ApplyTitleBar(_mainWindow);

            ThemeService.Watch(
                this,
                () =>
                {
                    if (_mainWindow != null)
                        ThemeService.ApplyTitleBar(_mainWindow);
                });

            MainWindow =
                _mainWindow;

            _mainWindow.Closing +=
                MainWindow_Closing;

            InitializeGlobalHotkey();
            InitializeTrayIcon();
            InitializeStartupSetting();
            InitializeUpdates();

            // Procedimento do gravador de passos não concluído?
            Dispatcher.BeginInvoke(
                new Action(() => _mainWindow?.OfferDraftRecovery()),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);

            if (!startMinimized)
            {
                _mainWindow.Show();
            }
        }

        // =========================================================
        // INSTÂNCIA ÚNICA
        // =========================================================

        private bool AcquireSingleInstance(
            bool startMinimized)
        {
            try
            {
                _instanceMutex =
                    new Mutex(
                        true,
                        $@"Local\{InstanceId}-Mutex",
                        out bool createdNew
                    );

                if (!createdNew)
                {
                    // Aberto de novo pelo usuário: traz a janela da
                    // cópia existente. Iniciado com o Windows
                    // (--minimized): só fecha em silêncio.
                    if (!startMinimized)
                    {
                        try
                        {
                            using EventWaitHandle existing =
                                EventWaitHandle.OpenExisting(
                                    $@"Local\{InstanceId}-Activate"
                                );

                            existing.Set();
                        }
                        catch
                        {
                            // A outra cópia está terminando de abrir
                        }
                    }

                    _instanceMutex.Dispose();
                    _instanceMutex = null;

                    return false;
                }

                _ownsInstanceMutex = true;
            }
            catch (AbandonedMutexException)
            {
                // A cópia anterior foi encerrada à força: o mutex
                // passa a ser nosso normalmente
                _ownsInstanceMutex = true;
            }

            _activateEvent =
                new EventWaitHandle(
                    false,
                    EventResetMode.AutoReset,
                    $@"Local\{InstanceId}-Activate"
                );

            Thread listener =
                new Thread(
                    () =>
                    {
                        try
                        {
                            while (_activateEvent.WaitOne())
                            {
                                if (_isExiting)
                                    break;

                                Dispatcher.BeginInvoke(
                                    new Action(ShowMainWindow)
                                );
                            }
                        }
                        catch
                        {
                            // Evento descartado ao fechar o app
                        }
                    })
                {
                    IsBackground = true,
                    Name = "CapturaTela - instância única"
                };

            listener.Start();

            return true;
        }


        private void ReleaseSingleInstance()
        {
            try
            {
                if (_ownsInstanceMutex)
                    _instanceMutex?.ReleaseMutex();
            }
            catch
            {
                // Já liberado
            }

            _ownsInstanceMutex = false;

            _instanceMutex?.Dispose();
            _instanceMutex = null;

            _activateEvent?.Dispose();
            _activateEvent = null;
        }


        // =========================================================
        // CHAMADA PÚBLICA DE NOVA CAPTURA
        // =========================================================

        public void RequestAreaCapture()
        {
            ExecuteCapture(CapturaTela.MainWindow.CaptureMode.Area);
        }


        /// <summary>Aviso no balão da bandeja (clique opcional).</summary>
        public void Notify(
            string title,
            string message,
            Action? onClick = null)
        {
            ShowTrayNotification(title, message, onClick);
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
                () => ExecuteCapture(CapturaTela.MainWindow.CaptureMode.Area);

            _trayIconService.TextCaptureRequested +=
                () => ExecuteCapture(CapturaTela.MainWindow.CaptureMode.Text);

            _trayIconService.RepeatCaptureRequested +=
                () => ExecuteCapture(CapturaTela.MainWindow.CaptureMode.RepeatLast);

            _trayIconService.StepsRequested +=
                () => _mainWindow?.Dispatcher.BeginInvoke(
                    new Action(() => _mainWindow?.StartStepRecording()));

            _trayIconService.ExitRequested +=
                ExitApplication;

            _trayIconService.UpdateRequested +=
                () => InstallUpdateAndRestart();

            _trayIconService.BalloonClicked +=
                () =>
                {
                    Action? action = _balloonAction;
                    _balloonAction = null;
                    action?.Invoke();
                };
        }


        private void ShowTrayNotification(
            string title,
            string message,
            Action? onClick = null)
        {
            _balloonAction =
                onClick;

            _trayIconService?.ShowNotification(
                title,
                message
            );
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

                ShowTrayNotification(
                    "CapturaTela continua ativo",
                    "Use Ctrl + Shift + S para capturar ou abra pelo ícone perto do relógio.",
                    ShowMainWindow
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

                    // Atualização baixada: instala agora, sem reabrir
                    _updateService?.Install(relaunch: false);

                    _globalHotkeyService?.Dispose();
                    _trayIconService?.Dispose();
                    _updateService?.Dispose();

                    _mainWindow.Close();

                    Shutdown();
                });
        }

        // =========================================================
        // ATUALIZAÇÕES (GitHub Releases)
        // =========================================================

        private void InitializeUpdates()
        {
            if (_mainWindow == null)
                return;

            string version =
                UpdateService.CurrentVersionText;

            _mainWindow.SidebarVersionText.Text =
                $"Versão {version}";

            _mainWindow.CurrentVersionText.Text =
                $"Versão instalada: {version}";

            _mainWindow.CheckUpdatesButton.Click +=
                async (_, _) =>
                {
                    if (_updateService != null)
                        await _updateService.CheckAsync(true);
                };

            _mainWindow.InstallUpdateButton.Click +=
                (_, _) => InstallUpdateAndRestart();

            _mainWindow.OpenReleasesButton.Click +=
                (_, _) => OpenReleasesPage();


            ReportLastUpdateAttempt();


            _updateService =
                new UpdateService();

            _updateService.StatusChanged +=
                OnUpdateStatusChanged;

            _updateService.Start();
        }


        private void ReportLastUpdateAttempt()
        {
            var (result, version, smartAppControl) =
                UpdateService.CheckLastAttempt();

            switch (result)
            {
                case UpdateAttemptResult.Updated:

                    ShowTrayNotification(
                        "CapturaTela atualizado",
                        $"Agora você está na versão {version}.",
                        ShowMainWindow
                    );

                    break;


                case UpdateAttemptResult.Blocked:

                    string reason =
                        smartAppControl
                            ? "O Controle Inteligente de Aplicativos do Windows " +
                              "provavelmente bloqueou o instalador, porque ele ainda " +
                              "não tem assinatura digital.\n\n"
                            : "O instalador pode ter sido bloqueado pelo Windows " +
                              "ou pelo antivírus.\n\n";

                    MessageBoxResult answer =
                        MessageBox.Show(
                            $"A atualização para a versão {version} não foi instalada.\n\n" +
                            reason +
                            "Deseja abrir a página de versões para baixar e instalar manualmente?",
                            "CapturaTela - Atualização",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning
                        );

                    if (answer == MessageBoxResult.Yes)
                        OpenReleasesPage();

                    break;
            }
        }


        private void OnUpdateStatusChanged(
            UpdateStatus status)
        {
            if (_mainWindow == null)
                return;

            string text;
            string color;

            switch (status.State)
            {
                case UpdateState.Checking:
                    text = "Verificando atualizações...";
                    color = "#64748B";
                    break;

                case UpdateState.UpToDate:
                    text = status.Message ?? "Você está usando a versão mais recente";
                    color = "#15803D";
                    break;

                case UpdateState.Downloading:
                    text = $"Baixando a versão {status.Version}... {status.Percent}%";
                    color = "#2563EB";
                    break;

                case UpdateState.Ready:
                    text = $"Versão {status.Version} pronta para instalar";
                    color = "#15803D";
                    break;

                case UpdateState.AvailableManual:
                    text = $"Versão {status.Version} disponível. Baixe pela página de versões.";
                    color = "#2563EB";
                    break;

                case UpdateState.Error:
                    text = $"Não foi possível verificar: {status.Message}";
                    color = "#B45309";
                    break;

                default:
                    text = "Ainda não verificado";
                    color = "#64748B";
                    break;
            }

            // "Última verificação: hoje às 14:32"
            if (
                status.State is not (UpdateState.Checking or UpdateState.Downloading) &&
                UpdateService.LastChecked is DateTime checkedAt
            )
            {
                text += $"  •  última verificação: {FriendlyTime(checkedAt)}";
            }

            _mainWindow.UpdateStatusText.Text =
                text;

            // Versão nova: o botão leva às novidades daquela versão
            _latestReleaseUrl = status.ReleaseUrl;

            _mainWindow.OpenReleasesButton.Content =
                status.State is UpdateState.Ready or UpdateState.AvailableManual && status.ReleaseUrl != null
                    ? "O que há de novo"
                    : "Ver versões";

            _mainWindow.UpdateStatusText.Foreground =
                CreateBrush(color);

            bool ready =
                status.State == UpdateState.Ready;

            _mainWindow.InstallUpdateButton.Visibility =
                ready
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            _mainWindow.CheckUpdatesButton.IsEnabled =
                status.State is not (UpdateState.Checking or UpdateState.Downloading);

            _trayIconService?.SetUpdateReady(
                ready ? status.Version : null);


            // Avisa na bandeja uma vez por versão
            if (
                status.State is UpdateState.Ready or UpdateState.AvailableManual &&
                status.Version != _notifiedUpdateVersion
            )
            {
                _notifiedUpdateVersion =
                    status.Version;

                if (ready)
                {
                    ShowTrayNotification(
                        $"Atualização {status.Version} pronta",
                        "Clique aqui para reiniciar e atualizar (ou instale ao sair). As novidades estão em Configurações → Atualizações.",
                        () => InstallUpdateAndRestart()
                    );
                }
                else
                {
                    ShowTrayNotification(
                        $"Nova versão {status.Version} disponível",
                        "Clique aqui para abrir a página de download.",
                        OpenReleasesPage
                    );
                }
            }
        }


        private void InstallUpdateAndRestart()
        {
            if (_mainWindow == null || _updateService == null)
                return;

            _mainWindow.Dispatcher.Invoke(
                () =>
                {
                    // Uma captura ou edição em andamento seria perdida
                    if (Windows.OfType<EditorWindow>().Any() ||
                        Windows.OfType<CaptureOverlay>().Any())
                    {
                        MessageBoxResult answer =
                            MessageBox.Show(
                                "Há uma captura aberta no editor. Ela será fechada sem salvar.\n\n" +
                                "Deseja reiniciar e atualizar agora?",
                                "CapturaTela - Atualização",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Question
                            );

                        if (answer != MessageBoxResult.Yes)
                            return;
                    }

                    if (!_updateService.Install(relaunch: true))
                        return;

                    // O instalador já foi iniciado: não instalar de novo ao sair
                    UpdateService service = _updateService;
                    _updateService = null;
                    service.Dispose();

                    ExitApplication();
                });
        }


        private string? _latestReleaseUrl;


        private static string FriendlyTime(DateTime time)
        {
            if (time.Date == DateTime.Today)
                return $"hoje às {time:HH:mm}";

            if (time.Date == DateTime.Today.AddDays(-1))
                return $"ontem às {time:HH:mm}";

            return $"{time:dd/MM} às {time:HH:mm}";
        }


        private void OpenReleasesPage()
        {
            try
            {
                Process.Start(
                    new ProcessStartInfo
                    {
                        // Notas da versão nova, quando houver; senão a lista de versões
                        FileName = _latestReleaseUrl ?? UpdateService.ReleasesPage,
                        UseShellExecute = true
                    });
            }
            catch
            {
                // sem navegador padrão configurado
            }
        }


        // =========================================================
        // ATALHO GLOBAL
        // =========================================================

        private void InitializeGlobalHotkey()
        {
            if (_mainWindow == null)
                return;

            _globalHotkeyService =
                new GlobalHotkeyService(_mainWindow);

            _globalHotkeyService.Define(
                HotkeyArea,
                System.Windows.Input.Key.S,
                () => ExecuteCapture(CapturaTela.MainWindow.CaptureMode.Area));

            _globalHotkeyService.Define(
                HotkeyText,
                System.Windows.Input.Key.X,
                () => ExecuteCapture(CapturaTela.MainWindow.CaptureMode.Text));

            _globalHotkeyService.Define(
                HotkeySteps,
                System.Windows.Input.Key.F8,
                () => _mainWindow?.Dispatcher.BeginInvoke(
                    new Action(() => _mainWindow?.StartStepRecording())));

            bool registered =
                RegisterHotkeys();

            SetHotkeyToggleValue(registered);

            UpdateHotkeyStatus(
                registered
                    ? HotkeyStatus.Active
                    : HotkeyStatus.Error);

            _mainWindow
                .GlobalHotkeyToggle
                .Checked +=
                GlobalHotkeyToggle_Checked;

            _mainWindow
                .GlobalHotkeyToggle
                .Unchecked +=
                GlobalHotkeyToggle_Unchecked;
        }


        /// <summary>Registra os atalhos. Retorna se o principal (Ctrl+Shift+S) funcionou.</summary>
        private bool RegisterHotkeys()
        {
            if (_globalHotkeyService == null)
                return false;

            _globalHotkeyService.RegisterAll();

            _textHotkeyFailed =
                !_globalHotkeyService.IsRegistered(HotkeyText);

            _stepsHotkeyFailed =
                !_globalHotkeyService.IsRegistered(HotkeySteps);

            return _globalHotkeyService.IsRegistered(HotkeyArea);
        }

        private void GlobalHotkeyToggle_Checked(
            object sender,
            RoutedEventArgs e)
        {
            if (_updatingHotkeyToggle)
                return;

            if (RegisterHotkeys())
            {
                UpdateHotkeyStatus(
                    HotkeyStatus.Active);
            }
            else
            {
                _globalHotkeyService?.UnregisterAll();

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
                .UnregisterAll();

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

        private void ExecuteCapture(
            CapturaTela.MainWindow.CaptureMode mode)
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
                            mainWindow.RequestCapture(mode);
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
                        _textHotkeyFailed || _stepsHotkeyFailed
                            ? "Ctrl + Shift + S registrado • " +
                              (_textHotkeyFailed && _stepsHotkeyFailed
                                  ? "Ctrl + Shift + X (texto) e Ctrl + Shift + F8 (passos) estão em uso por outro programa"
                                  : _textHotkeyFailed
                                      ? "Ctrl + Shift + X (texto) está em uso por outro programa"
                                      : "Ctrl + Shift + F8 (passos) está em uso por outro programa")
                            : "Atalhos registrados • Ctrl + Shift + S (área), X (texto) e F8 (gravar passos)";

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
            // Ajusta verde/âmbar/cinza para o tema escuro
            return ThemeService.StatusBrush(color);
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

            _updateService?
                .Dispose();

            ReleaseSingleInstance();

            base.OnExit(e);
        }
    }
}
