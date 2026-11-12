using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CapturaTela.Services
{
    /// <summary>
    /// Deixa a barra de título do Windows escura nas janelas
    /// com tema escuro (editor e texto extraído).
    ///
    /// Windows 10 20H1+: barra de título no modo escuro.
    /// Windows 11: além disso, pinta a barra com a mesma cor
    /// do cabeçalho, para ela "sumir" no layout.
    /// Em versões que não suportam, nada acontece.
    /// </summary>
    public static class DarkTitleBar
    {
        private const int DwmwaUseImmersiveDarkMode = 20;

        // Nome antigo do mesmo atributo (Windows 10 antes do 20H1)
        private const int DwmwaUseImmersiveDarkModeOld = 19;

        private const int DwmwaCaptionColor = 35;

        private const int DwmwaTextColor = 36;


        public static void Apply(
            Window window,
            Color? captionColor = null)
        {
            if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            {
                ApplyToHandle(window, captionColor);
                return;
            }

            window.SourceInitialized +=
                (_, _) => ApplyToHandle(window, captionColor);
        }


        /// <summary>
        /// Define a barra de título como escura ou clara (padrão do
        /// Windows). Pode ser chamado de novo quando o tema mudar.
        /// </summary>
        public static void SetMode(
            Window window,
            bool dark,
            Color? captionColor = null)
        {
            void Run()
            {
                try
                {
                    IntPtr handle =
                        new WindowInteropHelper(window).Handle;

                    int enabled = dark ? 1 : 0;

                    if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
                        DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeOld, ref enabled, sizeof(int));

                    // Sem cor definida: volta à cor padrão do Windows
                    int caption =
                        captionColor is Color color
                            ? ToColorRef(color)
                            : unchecked((int)0xFFFFFFFF);

                    int text =
                        captionColor != null
                            ? ToColorRef(Color.FromRgb(230, 232, 236))
                            : unchecked((int)0xFFFFFFFF);

                    DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
                    DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
                }
                catch
                {
                    // Puramente visual
                }
            }

            if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
                Run();
            else
                window.SourceInitialized += (_, _) => Run();
        }


        private static void ApplyToHandle(
            Window window,
            Color? captionColor)
        {
            try
            {
                IntPtr handle =
                    new WindowInteropHelper(window).Handle;

                int enabled = 1;

                if (
                    DwmSetWindowAttribute(
                        handle,
                        DwmwaUseImmersiveDarkMode,
                        ref enabled,
                        sizeof(int)
                    ) != 0
                )
                {
                    DwmSetWindowAttribute(
                        handle,
                        DwmwaUseImmersiveDarkModeOld,
                        ref enabled,
                        sizeof(int)
                    );
                }

                if (captionColor is Color color)
                {
                    int caption =
                        ToColorRef(color);

                    int text =
                        ToColorRef(Color.FromRgb(230, 232, 236));

                    DwmSetWindowAttribute(
                        handle,
                        DwmwaCaptionColor,
                        ref caption,
                        sizeof(int)
                    );

                    DwmSetWindowAttribute(
                        handle,
                        DwmwaTextColor,
                        ref text,
                        sizeof(int)
                    );
                }
            }
            catch
            {
                // Puramente visual: se falhar, fica a barra padrão
            }
        }


        // COLORREF = 0x00BBGGRR
        private static int ToColorRef(Color color)
        {
            return color.R | (color.G << 8) | (color.B << 16);
        }


        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd,
            int attribute,
            ref int value,
            int size);
    }
}
