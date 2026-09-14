using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace CapturaTela
{
    public partial class MainWindow : Window
    {
        private const int SRCCOPY =
            0x00CC0020;

        private const int CAPTUREBLT =
            0x40000000;


        private const int SM_XVIRTUALSCREEN =
            76;

        private const int SM_YVIRTUALSCREEN =
            77;

        private const int SM_CXVIRTUALSCREEN =
            78;

        private const int SM_CYVIRTUALSCREEN =
            79;


        public MainWindow()
        {
            InitializeComponent();
        }


        // =====================================================
        // SELEÇÃO DE ÁREA
        // =====================================================

        private async void SelectArea_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                Hide();


                await Task.Delay(250);


                BitmapSource desktop =
                    CaptureVirtualScreen();


                CaptureOverlay overlay =
                    new CaptureOverlay(desktop);


                bool? result =
                    overlay.ShowDialog();


                if (
                    result == true &&
                    overlay.SelectedImage != null
                )
                {
                    BitmapSource image =
                        overlay.SelectedImage;


                    // Copia automaticamente

                    Clipboard.SetImage(image);


                    // Abre editor

                    OpenEditor(image);
                }
                else
                {
                    RestoreMainWindow();
                }
            }
            catch (Exception ex)
            {
                RestoreMainWindow();


                MessageBox.Show(
                    "Não foi possível realizar a captura.\n\n" +
                    ex.Message,
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }


        // =====================================================
        // TELA INTEIRA
        // =====================================================

        private async void CaptureFullScreen_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                Hide();


                await Task.Delay(250);


                BitmapSource image =
                    CaptureVirtualScreen();


                Clipboard.SetImage(image);


                OpenEditor(image);
            }
            catch (Exception ex)
            {
                RestoreMainWindow();


                MessageBox.Show(
                    "Não foi possível realizar a captura.\n\n" +
                    ex.Message,
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }


        // =====================================================
        // ABRE EDITOR
        // =====================================================

        private void OpenEditor(
            BitmapSource image)
        {
            try
            {
                EditorWindow editor =
                    new EditorWindow(image);


                editor.ShowDialog();
            }
            finally
            {
                RestoreMainWindow();
            }
        }


        // =====================================================
        // RESTAURA JANELA PRINCIPAL
        // =====================================================

        private void RestoreMainWindow()
        {
            Show();


            WindowState =
                WindowState.Normal;


            Activate();


            Topmost = true;

            Topmost = false;


            Focus();
        }


        // =====================================================
        // CAPTURA TODOS OS MONITORES
        // =====================================================

        private static BitmapSource CaptureVirtualScreen()
        {
            int x =
                GetSystemMetrics(
                    SM_XVIRTUALSCREEN
                );


            int y =
                GetSystemMetrics(
                    SM_YVIRTUALSCREEN
                );


            int width =
                GetSystemMetrics(
                    SM_CXVIRTUALSCREEN
                );


            int height =
                GetSystemMetrics(
                    SM_CYVIRTUALSCREEN
                );


            if (
                width <= 0 ||
                height <= 0
            )
            {
                throw new InvalidOperationException(
                    "Não foi possível identificar os monitores."
                );
            }


            IntPtr screenDc =
                GetDC(
                    IntPtr.Zero
                );


            if (screenDc == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "Não foi possível acessar a tela."
                );
            }


            IntPtr memoryDc =
                CreateCompatibleDC(
                    screenDc
                );


            if (memoryDc == IntPtr.Zero)
            {
                ReleaseDC(
                    IntPtr.Zero,
                    screenDc
                );


                throw new InvalidOperationException(
                    "Não foi possível preparar a captura."
                );
            }


            IntPtr bitmap =
                CreateCompatibleBitmap(
                    screenDc,
                    width,
                    height
                );


            if (bitmap == IntPtr.Zero)
            {
                DeleteDC(
                    memoryDc
                );


                ReleaseDC(
                    IntPtr.Zero,
                    screenDc
                );


                throw new InvalidOperationException(
                    "Não foi possível criar a imagem."
                );
            }


            IntPtr oldBitmap =
                SelectObject(
                    memoryDc,
                    bitmap
                );


            try
            {
                bool success =
                    BitBlt(
                        memoryDc,
                        0,
                        0,
                        width,
                        height,
                        screenDc,
                        x,
                        y,
                        SRCCOPY | CAPTUREBLT
                    );


                if (!success)
                {
                    throw new InvalidOperationException(
                        "O Windows não conseguiu capturar a tela."
                    );
                }


                BitmapSource image =
                    Imaging.CreateBitmapSourceFromHBitmap(
                        bitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions()
                    );


                image.Freeze();


                return image;
            }
            finally
            {
                SelectObject(
                    memoryDc,
                    oldBitmap
                );


                DeleteObject(
                    bitmap
                );


                DeleteDC(
                    memoryDc
                );


                ReleaseDC(
                    IntPtr.Zero,
                    screenDc
                );
            }
        }


        // =====================================================
        // WINDOWS API
        // =====================================================

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(
            int nIndex
        );


        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(
            IntPtr hWnd
        );


        [DllImport("user32.dll")]
        private static extern int ReleaseDC(
            IntPtr hWnd,
            IntPtr hDC
        );


        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(
            IntPtr hDC
        );


        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteDC(
            IntPtr hDC
        );


        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(
            IntPtr hDC,
            int width,
            int height
        );


        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(
            IntPtr hDC,
            IntPtr hObject
        );


        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(
            IntPtr hObject
        );


        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BitBlt(
            IntPtr hDestDC,
            int x,
            int y,
            int width,
            int height,
            IntPtr hSrcDC,
            int xSrc,
            int ySrc,
            int operation
        );
    }
}