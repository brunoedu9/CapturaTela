using System;

using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace CapturaTela.Services
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly Forms.NotifyIcon _notifyIcon;

        private readonly Forms.ContextMenuStrip _contextMenu;

        private readonly Forms.ToolStripMenuItem _updateItem;


        // =========================================================
        // EVENTOS
        // =========================================================

        public event Action? CaptureRequested;

        public event Action? TextCaptureRequested;

        public event Action? RepeatCaptureRequested;

        public event Action? StepsRequested;

        public event Action? OpenRequested;

        public event Action? ExitRequested;

        public event Action? UpdateRequested;

        // Clique no balão de notificação
        public event Action? BalloonClicked;


        // =========================================================
        // CONSTRUTOR
        // =========================================================

        public TrayIconService()
        {
            _contextMenu =
                new Forms.ContextMenuStrip();


            // -----------------------------------------------------
            // NOVA CAPTURA
            // -----------------------------------------------------

            Forms.ToolStripMenuItem captureItem =
                new Forms.ToolStripMenuItem(
                    "Nova captura"
                )
                {
                    ShortcutKeyDisplayString = "Ctrl+Shift+S"
                };

            captureItem.Click +=
                (_, _) =>
                {
                    CaptureRequested?.Invoke();
                };


            // -----------------------------------------------------
            // CAPTURAR TEXTO / REPETIR ÁREA
            // -----------------------------------------------------

            Forms.ToolStripMenuItem textItem =
                new Forms.ToolStripMenuItem(
                    "Capturar texto"
                )
                {
                    ShortcutKeyDisplayString = "Ctrl+Shift+X"
                };

            textItem.Click +=
                (_, _) =>
                {
                    TextCaptureRequested?.Invoke();
                };

            Forms.ToolStripMenuItem repeatItem =
                new Forms.ToolStripMenuItem(
                    "Repetir última área"
                );

            repeatItem.Click +=
                (_, _) =>
                {
                    RepeatCaptureRequested?.Invoke();
                };

            Forms.ToolStripMenuItem stepsItem =
                new Forms.ToolStripMenuItem(
                    "Gravar passos"
                )
                {
                    ShortcutKeyDisplayString = "Ctrl+Shift+F8"
                };

            stepsItem.Click +=
                (_, _) =>
                {
                    StepsRequested?.Invoke();
                };


            // -----------------------------------------------------
            // ABRIR
            // -----------------------------------------------------

            Forms.ToolStripMenuItem openItem =
                new Forms.ToolStripMenuItem(
                    "Abrir CapturaTela"
                );

            openItem.Click +=
                (_, _) =>
                {
                    OpenRequested?.Invoke();
                };


            // -----------------------------------------------------
            // ATUALIZAÇÃO (aparece quando há versão pronta)
            // -----------------------------------------------------

            _updateItem =
                new Forms.ToolStripMenuItem(
                    "Reiniciar e atualizar"
                )
                {
                    Visible = false,
                    Font = new Drawing.Font(
                        Forms.Control.DefaultFont,
                        Drawing.FontStyle.Bold
                    )
                };

            _updateItem.Click +=
                (_, _) =>
                {
                    UpdateRequested?.Invoke();
                };


            // -----------------------------------------------------
            // SEPARADOR
            // -----------------------------------------------------

            Forms.ToolStripSeparator separator =
                new Forms.ToolStripSeparator();


            // -----------------------------------------------------
            // SAIR
            // -----------------------------------------------------

            Forms.ToolStripMenuItem exitItem =
                new Forms.ToolStripMenuItem(
                    "Sair"
                );

            exitItem.Click +=
                (_, _) =>
                {
                    ExitRequested?.Invoke();
                };


            // -----------------------------------------------------
            // MENU
            // -----------------------------------------------------

            _contextMenu.Items.Add(
                captureItem
            );

            _contextMenu.Items.Add(
                textItem
            );

            _contextMenu.Items.Add(
                repeatItem
            );

            _contextMenu.Items.Add(
                stepsItem
            );

            _contextMenu.Items.Add(
                new Forms.ToolStripSeparator()
            );

            _contextMenu.Items.Add(
                openItem
            );

            _contextMenu.Items.Add(
                _updateItem
            );

            _contextMenu.Items.Add(
                separator
            );

            _contextMenu.Items.Add(
                exitItem
            );


            // =====================================================
            // ÍCONE DA BANDEJA
            // =====================================================

            _notifyIcon =
                new Forms.NotifyIcon
                {
                    Text =
                        "CapturaTela",

                    Icon =
                        LoadAppIcon(),

                    Visible =
                        true,

                    ContextMenuStrip =
                        _contextMenu
                };


            // -----------------------------------------------------
            // DUPLO CLIQUE
            // -----------------------------------------------------

            _notifyIcon.DoubleClick +=
                (_, _) =>
                {
                    OpenRequested?.Invoke();
                };

            _notifyIcon.BalloonTipClicked +=
                (_, _) =>
                {
                    BalloonClicked?.Invoke();
                };
        }


        // =========================================================
        // ÍCONE
        // =========================================================

        private static Drawing.Icon LoadAppIcon()
        {
            try
            {
                var resource =
                    System.Windows.Application.GetResourceStream(
                        new Uri(
                            "pack://application:,,,/CapturaTela;component/Assets/logo.ico",
                            UriKind.Absolute
                        )
                    );

                if (resource != null)
                {
                    using var stream =
                        resource.Stream;

                    // Pega a versão do .ico no tamanho certo
                    // para a bandeja (16 px, ou maior com zoom)
                    return new Drawing.Icon(
                        stream,
                        Forms.SystemInformation.SmallIconSize
                    );
                }
            }
            catch
            {
                // Se algo falhar, usa o ícone padrão abaixo
            }

            return Drawing.SystemIcons.Application;
        }


        // =========================================================
        // NOTIFICAÇÃO
        // =========================================================

        public void ShowNotification(
            string title,
            string message)
        {
            _notifyIcon.BalloonTipTitle =
                title;

            _notifyIcon.BalloonTipText =
                message;

            _notifyIcon.BalloonTipIcon =
                Forms.ToolTipIcon.Info;

            _notifyIcon.ShowBalloonTip(
                2500
            );
        }


        // =========================================================
        // ATUALIZAÇÃO
        // =========================================================

        /// <summary>
        /// Mostra "Reiniciar e atualizar (x.y.z)" no menu, ou esconde
        /// quando version é null.
        /// </summary>
        public void SetUpdateReady(
            string? version)
        {
            _updateItem.Visible =
                version != null;

            _updateItem.Text =
                version != null
                    ? $"Reiniciar e atualizar ({version})"
                    : "Reiniciar e atualizar";

            _notifyIcon.Text =
                version != null
                    ? $"CapturaTela • atualização {version} pronta"
                    : "CapturaTela";
        }


        // =========================================================
        // FINALIZAÇÃO
        // =========================================================

        public void Dispose()
        {
            _notifyIcon.Visible =
                false;

            _notifyIcon.Icon?.Dispose();

            _notifyIcon.Dispose();

            _updateItem.Font?.Dispose();

            _contextMenu.Dispose();
        }
    }
}