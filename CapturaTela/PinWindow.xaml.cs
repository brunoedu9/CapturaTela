using CapturaTela.Services;
using Microsoft.Win32;
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CapturaTela
{
    /*
     * Imagem "fixada" na tela: fica por cima das outras janelas,
     * como referência.
     *
     * - Arraste para mover; roda do mouse para zoom
     * - Duplo clique ou Esc fecha
     * - Botão direito: copiar, salvar, editar, opacidade
     *
     * O tamanho é controlado em pixels físicos (100% = 1 pixel da
     * imagem por pixel da tela), em qualquer monitor.
     */
    public partial class PinWindow : Window
    {
        private readonly BitmapSource _image;

        private readonly Int32Rect? _initialArea;

        private double _zoom = 1.0;

        private readonly DispatcherTimer _badgeTimer =
            new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };


        public PinWindow(
            BitmapSource image,
            Int32Rect? area = null)
        {
            InitializeComponent();

            _image = image;
            _initialArea = area;

            PinnedImage.Source = image;

            _badgeTimer.Tick +=
                (_, _) =>
                {
                    _badgeTimer.Stop();
                    ZoomBadge.Visibility = Visibility.Collapsed;
                };

            Closed += (_, _) => _badgeTimer.Stop();
        }


        /// <summary>Fixa a imagem na tela (no lugar onde foi capturada, se informado).</summary>
        public static void Pin(
            BitmapSource image,
            Int32Rect? area = null)
        {
            new PinWindow(image, area).Show();
        }


        // =====================================================
        // POSIÇÃO E TAMANHO (pixels físicos)
        // =====================================================

        private void Window_SourceInitialized(
            object? sender,
            EventArgs e)
        {
            IntPtr handle =
                new WindowInteropHelper(this).Handle;

            HwndSource.FromHwnd(handle)?.AddHook(WndProc);

            int width = _image.PixelWidth;
            int height = _image.PixelHeight;

            int x, y;

            if (_initialArea is Int32Rect area)
            {
                // Exatamente sobre o lugar capturado
                x = area.X;
                y = area.Y;
            }
            else
            {
                // Centralizado no cursor
                GetCursorPos(out POINT cursor);

                x = cursor.X - width / 2;
                y = cursor.Y - height / 2;
            }

            SetWindowPos(handle, IntPtr.Zero, x, y, width, height, SwpNoZOrder | SwpNoActivate);
        }


        private IntPtr WndProc(
            IntPtr hwnd,
            int msg,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            // Mantém o tamanho em pixels físicos ao trocar de monitor
            if (msg == WmDpiChanged)
                handled = true;

            return IntPtr.Zero;
        }


        private void ApplyZoom()
        {
            IntPtr handle =
                new WindowInteropHelper(this).Handle;

            if (!GetWindowRect(handle, out RECT rect))
                return;

            int width = Math.Max(24, (int)Math.Round(_image.PixelWidth * _zoom));
            int height = Math.Max(24, (int)Math.Round(_image.PixelHeight * _zoom));

            SetWindowPos(handle, IntPtr.Zero, rect.Left, rect.Top, width, height, SwpNoZOrder | SwpNoActivate);

            ZoomText.Text = $"{Math.Round(_zoom * 100)}%";
            ZoomBadge.Visibility = Visibility.Visible;

            _badgeTimer.Stop();
            _badgeTimer.Start();
        }


        // =====================================================
        // MOUSE E TECLADO
        // =====================================================

        private void Window_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                Close();
                return;
            }

            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // Botão já solto
            }
        }


        private void Window_MouseWheel(
            object sender,
            MouseWheelEventArgs e)
        {
            _zoom =
                Math.Clamp(
                    e.Delta > 0 ? _zoom * 1.1 : _zoom / 1.1,
                    0.1,
                    5.0);

            ApplyZoom();
        }


        private void Window_KeyDown(
            object sender,
            KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
                Copy_Click(sender, e);
        }


        private void Window_MouseEnter(object sender, MouseEventArgs e) =>
            FrameRectangle.StrokeThickness = 2;

        private void Window_MouseLeave(object sender, MouseEventArgs e) =>
            FrameRectangle.StrokeThickness = 1;


        // =====================================================
        // MENU
        // =====================================================

        private void Copy_Click(
            object sender,
            RoutedEventArgs e)
        {
            ClipboardHelper.SetImage(_image, excludeFromHistory: false);
        }


        private void Save_Click(
            object sender,
            RoutedEventArgs e)
        {
            SaveFileDialog dialog =
                new SaveFileDialog
                {
                    Title = "Salvar imagem",
                    Filter = "Imagem PNG (*.png)|*.png|Imagem JPG (*.jpg)|*.jpg",
                    FileName = ImageStore.DefaultFileName("png")
                };

            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                ImageStore.Save(_image, dialog.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível salvar a imagem.\n\n" + ex.Message, "CapturaTela", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        private void Edit_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();

            new EditorWindow(_image).ShowDialog();
        }


        private void ResetZoom_Click(
            object sender,
            RoutedEventArgs e)
        {
            _zoom = 1.0;
            ApplyZoom();
        }


        private void Opacity_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (
                sender is MenuItem item &&
                double.TryParse(item.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            )
            {
                Opacity = value;
            }
        }


        private void Close_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }


        // =====================================================
        // WINDOWS API
        // =====================================================

        private const int WmDpiChanged = 0x02E0;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);
    }
}
