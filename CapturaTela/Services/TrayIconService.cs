using System;

using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace CapturaTela.Services
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly Forms.NotifyIcon _notifyIcon;

        private readonly Forms.ContextMenuStrip _contextMenu;


        // =========================================================
        // EVENTOS
        // =========================================================

        public event Action? CaptureRequested;

        public event Action? OpenRequested;

        public event Action? ExitRequested;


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
                );

            captureItem.Click +=
                (_, _) =>
                {
                    CaptureRequested?.Invoke();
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
                openItem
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
        // FINALIZAÇÃO
        // =========================================================

        public void Dispose()
        {
            _notifyIcon.Visible =
                false;

            _notifyIcon.Icon?.Dispose();

            _notifyIcon.Dispose();

            _contextMenu.Dispose();
        }
    }
}