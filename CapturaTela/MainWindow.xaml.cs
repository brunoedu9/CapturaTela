using System;
using System.Linq;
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
        // FLUXO DE CAPTURA
        // =====================================================
        //
        // Todo pedido de captura (botões desta janela, atalho
        // global, bandeja e "Novo print" do editor) passa por
        // RequestCapture. Um único laço controla a sequência
        // esconder -> capturar -> editor, e só no final decide
        // se a janela principal volta a aparecer.
        //
        // Antes, cada caminho escondia/mostrava a janela por
        // conta própria, e um pedido feito com o editor aberto
        // fazia a janela principal reaparecer no meio da nova
        // captura (e sair no print).

        public enum CaptureMode
        {
            Area,
            FullScreen
        }

        private bool _captureRunning;

        private CaptureMode? _pendingCapture;

        private bool _editorOpen;


        public void RequestCapture(
            CaptureMode mode)
        {
            if (_captureRunning)
            {
                /*
                 * Escondendo a janela ou selecionando a área:
                 * ignora o pedido (a captura já está em curso).
                 */
                if (!_editorOpen)
                    return;

                /*
                 * O editor está aberto: agenda a nova captura e
                 * fecha o editor. Quando o ShowDialog do editor
                 * retornar, o laço segue direto para a próxima
                 * captura, sem mostrar a janela principal.
                 */
                _pendingCapture = mode;

                CloseOpenEditors();

                return;
            }

            _pendingCapture = mode;

            _ = RunCaptureLoopAsync();
        }


        private void SelectArea_Click(
            object sender,
            RoutedEventArgs e)
        {
            RequestCapture(CaptureMode.Area);
        }


        private void CaptureFullScreen_Click(
            object sender,
            RoutedEventArgs e)
        {
            RequestCapture(CaptureMode.FullScreen);
        }


        private async Task RunCaptureLoopAsync()
        {
            _captureRunning = true;

            // Estado da janela antes da primeira captura
            bool wasVisible =
                IsVisible;

            WindowState previousState =
                WindowState;

            try
            {
                while (_pendingCapture is CaptureMode mode)
                {
                    _pendingCapture = null;

                    try
                    {
                        await CaptureOnceAsync(mode);
                    }
                    catch (Exception ex)
                    {
                        _pendingCapture = null;

                        MessageBox.Show(
                            "Não foi possível realizar a captura.\n\n" +
                            ex.Message,
                            "CapturaTela",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error
                        );
                    }
                }
            }
            finally
            {
                _captureRunning = false;

                // Se estava escondida na bandeja, continua escondida
                if (wasVisible)
                {
                    RestoreMainWindow(previousState);
                }
            }
        }


        private async Task CaptureOnceAsync(
            CaptureMode mode)
        {
            Hide();

            // Dá tempo do Windows redesenhar sem esta janela
            await Task.Delay(250);

            BitmapSource desktop =
                CaptureVirtualScreen();

            BitmapSource? image =
                desktop;

            if (mode == CaptureMode.Area)
            {
                CaptureOverlay overlay =
                    new CaptureOverlay(desktop);

                bool? result =
                    overlay.ShowDialog();

                image =
                    result == true
                        ? overlay.SelectedImage
                        : null;
            }

            // Cancelado com Esc
            if (image == null)
                return;

            TryCopyToClipboard(image);

            EditorWindow editor =
                new EditorWindow(image);

            _editorOpen = true;

            try
            {
                editor.ShowDialog();
            }
            finally
            {
                _editorOpen = false;
            }
        }


        // =====================================================
        // AUXILIARES DO FLUXO
        // =====================================================

        private static void CloseOpenEditors()
        {
            foreach (
                EditorWindow editor
                in Application.Current.Windows
                    .OfType<EditorWindow>()
                    .ToList()
            )
            {
                editor.Close();
            }
        }


        private static void TryCopyToClipboard(
            BitmapSource image)
        {
            /*
             * A área de transferência pode estar ocupada por
             * outro programa. Nesse caso a captura continua:
             * o usuário ainda pode copiar pelo editor.
             */
            try
            {
                Clipboard.SetImage(image);
            }
            catch (ExternalException)
            {
            }
        }


        // =====================================================
        // RESTAURA JANELA PRINCIPAL
        // =====================================================

        private void RestoreMainWindow(
            WindowState previousState)
        {
            Show();

            // Se estava minimizada, volta minimizada
            if (previousState == WindowState.Minimized)
            {
                WindowState =
                    WindowState.Minimized;

                return;
            }

            WindowState =
                previousState;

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