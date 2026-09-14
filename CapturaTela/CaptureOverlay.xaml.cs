using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CapturaTela
{
    public partial class CaptureOverlay : Window
    {
        // Imagem de todos os monitores
        private readonly BitmapSource _desktopBitmap;

        // Ponto inicial da seleção
        private Point _startPoint;

        // Informa se o usuário está arrastando
        private bool _isSelecting;


        // Imagem final selecionada
        public BitmapSource? SelectedImage { get; private set; }


        public CaptureOverlay(BitmapSource desktopBitmap)
        {
            InitializeComponent();

            _desktopBitmap = desktopBitmap;

            DesktopImage.Source = _desktopBitmap;


            // Faz a janela cobrir toda a área virtual
            // incluindo vários monitores

            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;

            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
        }


        // =====================================================
        // JANELA CARREGADA
        // =====================================================

        private void Window_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            Activate();
            Focus();

            InitializeDimming();
        }


        // =====================================================
        // ESCURECIMENTO INICIAL
        // =====================================================

        private void InitializeDimming()
        {
            Canvas.SetLeft(DimTop, 0);
            Canvas.SetTop(DimTop, 0);

            DimTop.Width = OverlayCanvas.ActualWidth;
            DimTop.Height = OverlayCanvas.ActualHeight;


            DimLeft.Width = 0;
            DimLeft.Height = 0;

            DimRight.Width = 0;
            DimRight.Height = 0;

            DimBottom.Width = 0;
            DimBottom.Height = 0;
        }


        // =====================================================
        // INÍCIO DA SELEÇÃO
        // =====================================================

        private void Window_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            _isSelecting = true;

            _startPoint = e.GetPosition(OverlayCanvas);

            CaptureMouse();


            SelectionRectangle.Visibility = Visibility.Visible;
            SizeBadge.Visibility = Visibility.Visible;


            UpdateSelection(_startPoint);
        }


        // =====================================================
        // MOVIMENTO DO MOUSE
        // =====================================================

        private void Window_MouseMove(
            object sender,
            MouseEventArgs e)
        {
            if (!_isSelecting)
                return;


            Point currentPoint = e.GetPosition(OverlayCanvas);

            currentPoint = ClampPoint(currentPoint);


            UpdateSelection(currentPoint);
        }


        // =====================================================
        // FINAL DA SELEÇÃO
        // =====================================================

        private void Window_MouseLeftButtonUp(
            object sender,
            MouseButtonEventArgs e)
        {
            if (!_isSelecting)
                return;


            _isSelecting = false;

            ReleaseMouseCapture();


            Point endPoint = e.GetPosition(OverlayCanvas);

            endPoint = ClampPoint(endPoint);


            double left =
                Math.Min(_startPoint.X, endPoint.X);

            double top =
                Math.Min(_startPoint.Y, endPoint.Y);

            double width =
                Math.Abs(endPoint.X - _startPoint.X);

            double height =
                Math.Abs(endPoint.Y - _startPoint.Y);


            // Evita seleções acidentais muito pequenas

            if (width < 5 || height < 5)
            {
                ResetSelection();
                return;
            }


            try
            {
                SelectedImage =
                    CropSelectedArea(
                        left,
                        top,
                        width,
                        height
                    );


                DialogResult = true;

                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Não foi possível recortar a área selecionada.\n\n" +
                    ex.Message,
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );


                ResetSelection();
            }
        }


        // =====================================================
        // ATUALIZA O RETÂNGULO
        // =====================================================

        private void UpdateSelection(Point currentPoint)
        {
            double left =
                Math.Min(_startPoint.X, currentPoint.X);

            double top =
                Math.Min(_startPoint.Y, currentPoint.Y);

            double right =
                Math.Max(_startPoint.X, currentPoint.X);

            double bottom =
                Math.Max(_startPoint.Y, currentPoint.Y);


            double width = right - left;

            double height = bottom - top;


            // Retângulo principal

            Canvas.SetLeft(
                SelectionRectangle,
                left
            );

            Canvas.SetTop(
                SelectionRectangle,
                top
            );

            SelectionRectangle.Width = width;
            SelectionRectangle.Height = height;


            // Escurecimento superior

            SetRectangle(
                DimTop,
                0,
                0,
                OverlayCanvas.ActualWidth,
                top
            );


            // Escurecimento esquerdo

            SetRectangle(
                DimLeft,
                0,
                top,
                left,
                height
            );


            // Escurecimento direito

            SetRectangle(
                DimRight,
                right,
                top,
                Math.Max(
                    0,
                    OverlayCanvas.ActualWidth - right
                ),
                height
            );


            // Escurecimento inferior

            SetRectangle(
                DimBottom,
                0,
                bottom,
                OverlayCanvas.ActualWidth,
                Math.Max(
                    0,
                    OverlayCanvas.ActualHeight - bottom
                )
            );


            // Calcula tamanho aproximado em pixels

            double scaleX =
                _desktopBitmap.PixelWidth /
                OverlayCanvas.ActualWidth;

            double scaleY =
                _desktopBitmap.PixelHeight /
                OverlayCanvas.ActualHeight;


            int pixelWidth =
                (int)Math.Round(
                    width * scaleX
                );

            int pixelHeight =
                (int)Math.Round(
                    height * scaleY
                );


            SizeText.Text =
                $"{pixelWidth} × {pixelHeight}";


            // Posiciona etiqueta

            SizeBadge.Measure(
                new Size(
                    double.PositiveInfinity,
                    double.PositiveInfinity
                )
            );


            double badgeX = left;

            double badgeY =
                top -
                SizeBadge.DesiredSize.Height -
                8;


            // Se não couber em cima,
            // coloca dentro da seleção

            if (badgeY < 5)
            {
                badgeY = top + 8;
            }


            if (
                badgeX +
                SizeBadge.DesiredSize.Width >
                OverlayCanvas.ActualWidth
            )
            {
                badgeX =
                    OverlayCanvas.ActualWidth -
                    SizeBadge.DesiredSize.Width -
                    5;
            }


            Canvas.SetLeft(
                SizeBadge,
                Math.Max(5, badgeX)
            );

            Canvas.SetTop(
                SizeBadge,
                Math.Max(5, badgeY)
            );
        }


        // =====================================================
        // DEFINE RETÂNGULOS DE ESCURECIMENTO
        // =====================================================

        private static void SetRectangle(
            Rectangle rectangle,
            double left,
            double top,
            double width,
            double height)
        {
            Canvas.SetLeft(
                rectangle,
                left
            );

            Canvas.SetTop(
                rectangle,
                top
            );


            rectangle.Width =
                Math.Max(0, width);

            rectangle.Height =
                Math.Max(0, height);
        }


        // =====================================================
        // RECORTA A IMAGEM
        // =====================================================

        private BitmapSource CropSelectedArea(
            double left,
            double top,
            double width,
            double height)
        {
            double scaleX =
                _desktopBitmap.PixelWidth /
                ActualWidth;

            double scaleY =
                _desktopBitmap.PixelHeight /
                ActualHeight;


            int pixelX =
                (int)Math.Round(
                    left * scaleX
                );

            int pixelY =
                (int)Math.Round(
                    top * scaleY
                );

            int pixelWidth =
                (int)Math.Round(
                    width * scaleX
                );

            int pixelHeight =
                (int)Math.Round(
                    height * scaleY
                );


            // Segurança contra ultrapassar
            // os limites da imagem

            pixelX =
                Math.Clamp(
                    pixelX,
                    0,
                    _desktopBitmap.PixelWidth - 1
                );

            pixelY =
                Math.Clamp(
                    pixelY,
                    0,
                    _desktopBitmap.PixelHeight - 1
                );


            pixelWidth =
                Math.Clamp(
                    pixelWidth,
                    1,
                    _desktopBitmap.PixelWidth - pixelX
                );

            pixelHeight =
                Math.Clamp(
                    pixelHeight,
                    1,
                    _desktopBitmap.PixelHeight - pixelY
                );


            CroppedBitmap cropped =
                new CroppedBitmap(
                    _desktopBitmap,
                    new Int32Rect(
                        pixelX,
                        pixelY,
                        pixelWidth,
                        pixelHeight
                    )
                );


            cropped.Freeze();


            return cropped;
        }


        // =====================================================
        // LIMITA O MOUSE À TELA
        // =====================================================

        private Point ClampPoint(Point point)
        {
            return new Point(
                Math.Clamp(
                    point.X,
                    0,
                    OverlayCanvas.ActualWidth
                ),
                Math.Clamp(
                    point.Y,
                    0,
                    OverlayCanvas.ActualHeight
                )
            );
        }


        // =====================================================
        // REINICIA SELEÇÃO
        // =====================================================

        private void ResetSelection()
        {
            _isSelecting = false;

            ReleaseMouseCapture();


            SelectionRectangle.Visibility =
                Visibility.Collapsed;

            SizeBadge.Visibility =
                Visibility.Collapsed;


            InitializeDimming();
        }


        // =====================================================
        // ESC PARA CANCELAR
        // =====================================================

        private void Window_KeyDown(
            object sender,
            KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;

                Close();
            }
        }
    }
}