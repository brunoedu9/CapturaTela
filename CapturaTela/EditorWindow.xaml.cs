using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CapturaTela
{
    public partial class EditorWindow : Window
    {
        // =====================================================
        // FERRAMENTAS
        // =====================================================

        private enum EditorTool
        {
            Pen,
            Rectangle,
            Ellipse,
            Arrow,
            Text,
            Hide
        }


        // =====================================================
        // IMAGEM ORIGINAL
        // =====================================================

        private readonly BitmapSource _originalImage;


        // =====================================================
        // ESTADO DO EDITOR
        // =====================================================

        private EditorTool _currentTool =
            EditorTool.Pen;


        private Brush _currentBrush =
            new SolidColorBrush(
                Color.FromRgb(
                    255,
                    59,
                    48
                )
            );


        private double _strokeThickness =
            4;


        private bool _isDrawing =
            false;


        private Point _startPoint;


        private UIElement? _activeElement;


        private TextBox? _activeTextBox;


        // =====================================================
        // HISTÓRICO
        // =====================================================

        private readonly Stack<UIElement> _undoStack =
            new Stack<UIElement>();


        private readonly Stack<UIElement> _redoStack =
            new Stack<UIElement>();


        // =====================================================
        // CONSTRUTOR
        // =====================================================

        public EditorWindow(
            BitmapSource image)
        {
            InitializeComponent();


            _originalImage =
                image;


            CaptureImage.Source =
                _originalImage;


            // Tamanho da área de edição
            EditorSurface.Width =
                _originalImage.PixelWidth;

            EditorSurface.Height =
                _originalImage.PixelHeight;


            CaptureImage.Width =
                _originalImage.PixelWidth;

            CaptureImage.Height =
                _originalImage.PixelHeight;


            AnnotationCanvas.Width =
                _originalImage.PixelWidth;

            AnnotationCanvas.Height =
                _originalImage.PixelHeight;


            ImageInfoText.Text =
                $"{_originalImage.PixelWidth} × " +
                $"{_originalImage.PixelHeight} pixels";


            SetTool(
                EditorTool.Pen
            );
        }


        // =====================================================
        // SELECIONAR FERRAMENTA
        // =====================================================

        private void Tool_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();


            if (sender is not Button button)
                return;


            string? value =
                button.Tag?.ToString();


            if (
                value != null &&
                Enum.TryParse(
                    value,
                    out EditorTool tool
                )
            )
            {
                SetTool(
                    tool
                );
            }
        }


        // =====================================================
        // DEFINE FERRAMENTA ATIVA
        // =====================================================

        private void SetTool(
            EditorTool tool)
        {
            _currentTool =
                tool;


            Brush normalBrush =
                new SolidColorBrush(
                    Color.FromRgb(
                        26,
                        29,
                        36
                    )
                );


            Brush activeBrush =
                new SolidColorBrush(
                    Color.FromRgb(
                        91,
                        95,
                        239
                    )
                );


            // Reseta todos os botões

            PenToolButton.Background =
                normalBrush;

            RectangleToolButton.Background =
                normalBrush;

            EllipseToolButton.Background =
                normalBrush;

            ArrowToolButton.Background =
                normalBrush;

            TextToolButton.Background =
                normalBrush;

            HideToolButton.Background =
                normalBrush;


            // Ativa o escolhido

            switch (tool)
            {
                case EditorTool.Pen:

                    PenToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Ferramenta: Caneta";

                    break;


                case EditorTool.Rectangle:

                    RectangleToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Ferramenta: Retângulo";

                    break;


                case EditorTool.Ellipse:

                    EllipseToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Ferramenta: Elipse";

                    break;


                case EditorTool.Arrow:

                    ArrowToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Ferramenta: Seta";

                    break;


                case EditorTool.Text:

                    TextToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Texto: clique na imagem e digite";

                    break;


                case EditorTool.Hide:

                    HideToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Ocultar: escolha uma cor e arraste sobre a área";

                    break;
            }
        }


        // =====================================================
        // ESCOLHER COR
        // =====================================================

        private void Color_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (sender is not Button button)
                return;


            string? hex =
                button.Tag?.ToString();


            if (
                string.IsNullOrWhiteSpace(
                    hex
                )
            )
            {
                return;
            }


            Color color =
                (Color)
                ColorConverter.ConvertFromString(
                    hex
                );


            _currentBrush =
                new SolidColorBrush(
                    color
                );


            CurrentColorIndicator.Background =
                _currentBrush;
        }


        // =====================================================
        // ESPESSURA
        // =====================================================

        private void ThicknessComboBox_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (
                ThicknessComboBox.SelectedItem
                is not ComboBoxItem item
            )
            {
                return;
            }


            string? value =
                item.Content?.ToString();


            if (
                value != null &&
                double.TryParse(
                    value,
                    out double thickness
                )
            )
            {
                _strokeThickness =
                    thickness;
            }
        }


        // =====================================================
        // MOUSE DOWN
        // =====================================================

        private void AnnotationCanvas_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            Point point =
                ClampPoint(
                    e.GetPosition(
                        AnnotationCanvas
                    )
                );


            // =================================================
            // TEXTO
            // =================================================

            if (
                _currentTool ==
                EditorTool.Text
            )
            {
                CommitActiveText();


                BeginText(
                    point
                );


                e.Handled =
                    true;


                return;
            }


            _isDrawing =
                true;


            _startPoint =
                point;


            AnnotationCanvas.CaptureMouse();


            switch (_currentTool)
            {
                // =============================================
                // CANETA
                // =============================================

                case EditorTool.Pen:

                    Polyline polyline =
                        new Polyline
                        {
                            Stroke =
                                CloneCurrentBrush(),

                            StrokeThickness =
                                _strokeThickness,

                            StrokeLineJoin =
                                PenLineJoin.Round,

                            StrokeStartLineCap =
                                PenLineCap.Round,

                            StrokeEndLineCap =
                                PenLineCap.Round
                        };


                    polyline.Points.Add(
                        _startPoint
                    );


                    _activeElement =
                        polyline;


                    AnnotationCanvas.Children.Add(
                        polyline
                    );

                    break;


                // =============================================
                // RETÂNGULO
                // =============================================

                case EditorTool.Rectangle:

                    Rectangle rectangle =
                        new Rectangle
                        {
                            Stroke =
                                CloneCurrentBrush(),

                            StrokeThickness =
                                _strokeThickness,

                            Fill =
                                Brushes.Transparent
                        };


                    _activeElement =
                        rectangle;


                    AnnotationCanvas.Children.Add(
                        rectangle
                    );


                    Canvas.SetLeft(
                        rectangle,
                        _startPoint.X
                    );


                    Canvas.SetTop(
                        rectangle,
                        _startPoint.Y
                    );

                    break;


                // =============================================
                // ELIPSE
                // =============================================

                case EditorTool.Ellipse:

                    Ellipse ellipse =
                        new Ellipse
                        {
                            Stroke =
                                CloneCurrentBrush(),

                            StrokeThickness =
                                _strokeThickness,

                            Fill =
                                Brushes.Transparent
                        };


                    _activeElement =
                        ellipse;


                    AnnotationCanvas.Children.Add(
                        ellipse
                    );


                    Canvas.SetLeft(
                        ellipse,
                        _startPoint.X
                    );


                    Canvas.SetTop(
                        ellipse,
                        _startPoint.Y
                    );

                    break;


                // =============================================
                // SETA
                // =============================================

                case EditorTool.Arrow:

                    System.Windows.Shapes.Path arrow =
                        new System.Windows.Shapes.Path
                        {
                            Stroke =
                                CloneCurrentBrush(),

                            StrokeThickness =
                                _strokeThickness,

                            StrokeLineJoin =
                                PenLineJoin.Round,

                            StrokeStartLineCap =
                                PenLineCap.Round,

                            StrokeEndLineCap =
                                PenLineCap.Round
                        };


                    _activeElement =
                        arrow;


                    AnnotationCanvas.Children.Add(
                        arrow
                    );


                    UpdateArrow(
                        arrow,
                        _startPoint,
                        _startPoint
                    );

                    break;


                // =============================================
                // OCULTAR
                // =============================================

                case EditorTool.Hide:

                    Rectangle hideRectangle =
                        new Rectangle
                        {
                            Fill =
                                CloneCurrentBrush(),

                            Stroke =
                                CloneCurrentBrush(),

                            StrokeThickness =
                                0
                        };


                    _activeElement =
                        hideRectangle;


                    AnnotationCanvas.Children.Add(
                        hideRectangle
                    );


                    Canvas.SetLeft(
                        hideRectangle,
                        _startPoint.X
                    );


                    Canvas.SetTop(
                        hideRectangle,
                        _startPoint.Y
                    );

                    break;
            }
        }


        // =====================================================
        // MOUSE MOVE
        // =====================================================

        private void AnnotationCanvas_MouseMove(
            object sender,
            MouseEventArgs e)
        {
            if (
                !_isDrawing ||
                _activeElement == null
            )
            {
                return;
            }


            Point currentPoint =
                ClampPoint(
                    e.GetPosition(
                        AnnotationCanvas
                    )
                );


            switch (_currentTool)
            {
                // =============================================
                // CANETA
                // =============================================

                case EditorTool.Pen:

                    if (
                        _activeElement
                        is Polyline polyline
                    )
                    {
                        polyline.Points.Add(
                            currentPoint
                        );
                    }

                    break;


                // =============================================
                // RETÂNGULO
                // =============================================

                case EditorTool.Rectangle:

                    if (
                        _activeElement
                        is Rectangle rectangle
                    )
                    {
                        UpdateShape(
                            rectangle,
                            currentPoint
                        );
                    }

                    break;


                // =============================================
                // ELIPSE
                // =============================================

                case EditorTool.Ellipse:

                    if (
                        _activeElement
                        is Ellipse ellipse
                    )
                    {
                        UpdateShape(
                            ellipse,
                            currentPoint
                        );
                    }

                    break;


                // =============================================
                // SETA
                // =============================================

                case EditorTool.Arrow:

                    if (
                        _activeElement
                        is System.Windows.Shapes.Path arrow
                    )
                    {
                        UpdateArrow(
                            arrow,
                            _startPoint,
                            currentPoint
                        );
                    }

                    break;


                // =============================================
                // OCULTAR
                // =============================================

                case EditorTool.Hide:

                    if (
                        _activeElement
                        is Rectangle hideRectangle
                    )
                    {
                        UpdateShape(
                            hideRectangle,
                            currentPoint
                        );
                    }

                    break;
            }
        }


        // =====================================================
        // MOUSE UP
        // =====================================================

        private void AnnotationCanvas_MouseLeftButtonUp(
            object sender,
            MouseButtonEventArgs e)
        {
            if (!_isDrawing)
                return;


            _isDrawing =
                false;


            AnnotationCanvas.ReleaseMouseCapture();


            if (_activeElement == null)
                return;


            Point endPoint =
                ClampPoint(
                    e.GetPosition(
                        AnnotationCanvas
                    )
                );


            // Evita retângulos muito pequenos

            if (
                _currentTool != EditorTool.Pen &&
                _currentTool != EditorTool.Arrow
            )
            {
                double width =
                    Math.Abs(
                        endPoint.X -
                        _startPoint.X
                    );


                double height =
                    Math.Abs(
                        endPoint.Y -
                        _startPoint.Y
                    );


                if (
                    width < 3 ||
                    height < 3
                )
                {
                    AnnotationCanvas.Children.Remove(
                        _activeElement
                    );


                    _activeElement =
                        null;


                    return;
                }
            }


            _undoStack.Push(
                _activeElement
            );


            _redoStack.Clear();


            _activeElement =
                null;
        }


        // =====================================================
        // TEXTO
        // =====================================================

        private void BeginText(
            Point point)
        {
            TextBox textBox =
                new TextBox
                {
                    Width =
                        220,

                    MinHeight =
                        36,

                    FontSize =
                        22,

                    FontWeight =
                        FontWeights.SemiBold,

                    Foreground =
                        CloneCurrentBrush(),

                    CaretBrush =
                        CloneCurrentBrush(),

                    SelectionBrush =
                        new SolidColorBrush(
                            Color.FromArgb(
                                100,
                                91,
                                95,
                                239
                            )
                        ),

                    Background =
                        new SolidColorBrush(
                            Color.FromArgb(
                                235,
                                20,
                                22,
                                27
                            )
                        ),

                    BorderBrush =
                        CloneCurrentBrush(),

                    BorderThickness =
                        new Thickness(
                            2
                        ),

                    Padding =
                        new Thickness(
                            6,
                            3,
                            6,
                            3
                        ),

                    AcceptsReturn =
                        false,

                    Focusable =
                        true,

                    VerticalContentAlignment =
                        VerticalAlignment.Center
                };


            _activeTextBox =
                textBox;


            double left =
                Math.Min(
                    point.X,
                    Math.Max(
                        0,
                        AnnotationCanvas.ActualWidth -
                        textBox.Width
                    )
                );


            double top =
                Math.Min(
                    point.Y,
                    Math.Max(
                        0,
                        AnnotationCanvas.ActualHeight -
                        40
                    )
                );


            Canvas.SetLeft(
                textBox,
                left
            );


            Canvas.SetTop(
                textBox,
                top
            );


            AnnotationCanvas.Children.Add(
                textBox
            );


            textBox.PreviewKeyDown +=
                TextBox_PreviewKeyDown;


            textBox.LostKeyboardFocus +=
                TextBox_LostKeyboardFocus;


            Dispatcher.BeginInvoke(
                new Action(
                    () =>
                    {
                        if (
                            _activeTextBox !=
                            textBox
                        )
                        {
                            return;
                        }


                        textBox.Focus();


                        Keyboard.Focus(
                            textBox
                        );


                        textBox.CaretIndex =
                            textBox.Text.Length;
                    }
                ),
                DispatcherPriority.Input
            );
        }


        // =====================================================
        // ENTER / ESC DO TEXTO
        // =====================================================

        private void TextBox_PreviewKeyDown(
            object sender,
            KeyEventArgs e)
        {
            if (
                e.Key ==
                Key.Enter
            )
            {
                e.Handled =
                    true;


                CommitActiveText();
            }

            else if (
                e.Key ==
                Key.Escape
            )
            {
                e.Handled =
                    true;


                CancelActiveText();
            }
        }


        // =====================================================
        // TEXTO PERDE FOCO
        // =====================================================

        private void TextBox_LostKeyboardFocus(
            object sender,
            KeyboardFocusChangedEventArgs e)
        {
            CommitActiveText();
        }


        // =====================================================
        // CONFIRMA TEXTO
        // =====================================================

        private void CommitActiveText()
        {
            if (
                _activeTextBox ==
                null
            )
            {
                return;
            }


            TextBox textBox =
                _activeTextBox;


            _activeTextBox =
                null;


            textBox.PreviewKeyDown -=
                TextBox_PreviewKeyDown;


            textBox.LostKeyboardFocus -=
                TextBox_LostKeyboardFocus;


            string text =
                textBox.Text;


            double left =
                Canvas.GetLeft(
                    textBox
                );


            double top =
                Canvas.GetTop(
                    textBox
                );


            Brush foreground =
                textBox.Foreground;


            double fontSize =
                textBox.FontSize;


            AnnotationCanvas.Children.Remove(
                textBox
            );


            if (
                string.IsNullOrWhiteSpace(
                    text
                )
            )
            {
                return;
            }


            TextBlock textBlock =
                new TextBlock
                {
                    Text =
                        text,

                    Foreground =
                        foreground,

                    FontSize =
                        fontSize,

                    FontWeight =
                        FontWeights.SemiBold,

                    Background =
                        Brushes.Transparent,

                    TextWrapping =
                        TextWrapping.Wrap
                };


            Canvas.SetLeft(
                textBlock,
                left
            );


            Canvas.SetTop(
                textBlock,
                top
            );


            AnnotationCanvas.Children.Add(
                textBlock
            );


            _undoStack.Push(
                textBlock
            );


            _redoStack.Clear();
        }


        // =====================================================
        // CANCELA TEXTO
        // =====================================================

        private void CancelActiveText()
        {
            if (
                _activeTextBox ==
                null
            )
            {
                return;
            }


            TextBox textBox =
                _activeTextBox;


            _activeTextBox =
                null;


            textBox.PreviewKeyDown -=
                TextBox_PreviewKeyDown;


            textBox.LostKeyboardFocus -=
                TextBox_LostKeyboardFocus;


            AnnotationCanvas.Children.Remove(
                textBox
            );
        }


        // =====================================================
        // CLONA A COR ATUAL
        // =====================================================

        private Brush CloneCurrentBrush()
        {
            if (
                _currentBrush
                is SolidColorBrush solidBrush
            )
            {
                return new SolidColorBrush(
                    solidBrush.Color
                );
            }


            return _currentBrush.Clone();
        }


        // =====================================================
        // REDIMENSIONAR FORMAS
        // =====================================================

        private void UpdateShape(
            Shape shape,
            Point currentPoint)
        {
            double left =
                Math.Min(
                    _startPoint.X,
                    currentPoint.X
                );


            double top =
                Math.Min(
                    _startPoint.Y,
                    currentPoint.Y
                );


            double width =
                Math.Abs(
                    currentPoint.X -
                    _startPoint.X
                );


            double height =
                Math.Abs(
                    currentPoint.Y -
                    _startPoint.Y
                );


            Canvas.SetLeft(
                shape,
                left
            );


            Canvas.SetTop(
                shape,
                top
            );


            shape.Width =
                width;


            shape.Height =
                height;
        }


        // =====================================================
        // SETA
        // =====================================================

        private void UpdateArrow(
            System.Windows.Shapes.Path arrow,
            Point start,
            Point end)
        {
            Vector direction =
                start -
                end;


            double length =
                direction.Length;


            if (
                length <
                0.01
            )
            {
                arrow.Data =
                    new LineGeometry(
                        start,
                        end
                    );


                return;
            }


            direction.Normalize();


            Vector perpendicular =
                new Vector(
                    -direction.Y,
                    direction.X
                );


            double arrowSize =
                Math.Max(
                    12,
                    _strokeThickness * 4
                );


            Point arrowPoint1 =
                end +
                direction * arrowSize +
                perpendicular *
                (
                    arrowSize *
                    0.55
                );


            Point arrowPoint2 =
                end +
                direction * arrowSize -
                perpendicular *
                (
                    arrowSize *
                    0.55
                );


            GeometryGroup geometry =
                new GeometryGroup();


            geometry.Children.Add(
                new LineGeometry(
                    start,
                    end
                )
            );


            geometry.Children.Add(
                new LineGeometry(
                    end,
                    arrowPoint1
                )
            );


            geometry.Children.Add(
                new LineGeometry(
                    end,
                    arrowPoint2
                )
            );


            arrow.Data =
                geometry;
        }


        // =====================================================
        // DESFAZER
        // =====================================================

        private void Undo_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();


            if (
                _undoStack.Count ==
                0
            )
            {
                return;
            }


            UIElement element =
                _undoStack.Pop();


            AnnotationCanvas.Children.Remove(
                element
            );


            _redoStack.Push(
                element
            );
        }


        // =====================================================
        // REFAZER
        // =====================================================

        private void Redo_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();


            if (
                _redoStack.Count ==
                0
            )
            {
                return;
            }


            UIElement element =
                _redoStack.Pop();


            AnnotationCanvas.Children.Add(
                element
            );


            _undoStack.Push(
                element
            );
        }


        // =====================================================
        // LIMPAR
        // =====================================================

        private void Clear_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();


            if (
                AnnotationCanvas.Children.Count ==
                0
            )
            {
                return;
            }


            MessageBoxResult result =
                MessageBox.Show(
                    "Deseja remover todas as marcações?",
                    "CapturaTela",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question
                );


            if (
                result !=
                MessageBoxResult.Yes
            )
            {
                return;
            }


            AnnotationCanvas.Children.Clear();


            _undoStack.Clear();


            _redoStack.Clear();
        }


        // =====================================================
        // LIMITA O MOUSE À IMAGEM
        // =====================================================

        private Point ClampPoint(
            Point point)
        {
            return new Point(
                Math.Clamp(
                    point.X,
                    0,
                    AnnotationCanvas.ActualWidth
                ),

                Math.Clamp(
                    point.Y,
                    0,
                    AnnotationCanvas.ActualHeight
                )
            );
        }


        // =====================================================
        // GERA IMAGEM FINAL
        // =====================================================

        private BitmapSource RenderEditedImage()
        {
            EditorSurface.UpdateLayout();


            RenderTargetBitmap bitmap =
                new RenderTargetBitmap(
                    _originalImage.PixelWidth,
                    _originalImage.PixelHeight,
                    96,
                    96,
                    PixelFormats.Pbgra32
                );


            bitmap.Render(
                EditorSurface
            );


            bitmap.Freeze();


            return bitmap;
        }


        // =====================================================
        // COPIAR
        // =====================================================

        private void Copy_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                CommitActiveText();


                BitmapSource editedImage =
                    RenderEditedImage();


                Clipboard.SetImage(
                    editedImage
                );


                MessageBox.Show(
                    "Imagem copiada para a área de transferência.",
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
            }
            catch (
                Exception ex
            )
            {
                MessageBox.Show(
                    "Não foi possível copiar a imagem.\n\n" +
                    ex.Message,
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }


        // =====================================================
        // SALVAR PNG
        // =====================================================

        private void Save_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                CommitActiveText();


                SaveFileDialog dialog =
                    new SaveFileDialog
                    {
                        Title =
                            "Salvar captura",

                        Filter =
                            "Imagem PNG (*.png)|*.png",

                        DefaultExt =
                            ".png",

                        AddExtension =
                            true,

                        FileName =
                            "Captura_" +
                            DateTime.Now.ToString(
                                "yyyy-MM-dd_HH-mm-ss"
                            )
                    };


                bool? result =
                    dialog.ShowDialog();


                if (
                    result !=
                    true
                )
                {
                    return;
                }


                BitmapSource editedImage =
                    RenderEditedImage();


                SavePng(
                    editedImage,
                    dialog.FileName
                );


                MessageBox.Show(
                    "Imagem salva com sucesso.",
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );
            }
            catch (
                Exception ex
            )
            {
                MessageBox.Show(
                    "Não foi possível salvar a imagem.\n\n" +
                    ex.Message,
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }


        // =====================================================
        // GRAVAR PNG
        // =====================================================

        private static void SavePng(
            BitmapSource image,
            string path)
        {
            PngBitmapEncoder encoder =
                new PngBitmapEncoder();


            encoder.Frames.Add(
                BitmapFrame.Create(
                    image
                )
            );


            using FileStream stream =
                new FileStream(
                    path,
                    FileMode.Create,
                    FileAccess.Write
                );


            encoder.Save(
                stream
            );
        }


        // =====================================================
        // FECHAR
        // =====================================================

        private void Close_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }
    }
}