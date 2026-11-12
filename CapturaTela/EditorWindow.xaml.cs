using CapturaTela.Services;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
            Hide,
            Mask,
            Highlighter,
            Step,
            Crop,
            Select
        }


        // Marca os círculos numerados da ferramenta "Passos"
        private const string StepElementTag =
            "Step";


        // =====================================================
        // RECORTE
        // =====================================================
        //
        // O recorte não altera a imagem nem as anotações: só
        // define a parte visível (CropViewport) e a parte que
        // vai para copiar/salvar/OCR. Todas as coordenadas
        // continuam sendo as da captura original.

        private Int32Rect _cropRect;

        private EditorTool _toolBeforeCrop =
            EditorTool.Pen;


        // =====================================================
        // ZOOM
        // =====================================================

        private static readonly double[] ZoomSteps =
        {
            0.1, 0.25, 0.33, 0.5, 0.67, 0.75, 0.9,
            1.0, 1.25, 1.5, 2.0, 3.0, 4.0, 6.0, 8.0
        };

        private double _zoom = 1.0;


        // =====================================================
        // AVISO DISCRETO (TOAST)
        // =====================================================

        /// <summary>
        /// Imagem final ao fechar o editor (editada, se houve
        /// alterações). Usada pelo salvamento automático e histórico.
        /// </summary>
        public BitmapSource? FinalImage { get; private set; }


        private readonly DispatcherTimer _toastTimer =
            new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2.2)
            };


        // Marca elementos que escondem informação (tarja e mosaico).
        // Usado para que o OCR também respeite essas áreas.
        private const string PrivacyElementTag =
            "Privacy";

        // =====================================================
        // NÍVEIS DO MASCARAMENTO
        // =====================================================
        //
        // O tamanho do bloco é: menor lado da área / Divisor,
        // limitado entre MinBlock e MaxBlock (em pixels).
        // "Máximo" usa um único bloco: a área inteira vira uma
        // só cor (a média), sem nenhum detalhe.

        private readonly record struct MaskLevel(
            string Name,
            int Divisor,
            int MinBlock,
            int MaxBlock,
            bool SingleBlock = false);

        private static readonly MaskLevel[] MaskLevels =
        {
            new MaskLevel("Leve", 5, 6, 16),
            new MaskLevel("Médio", 3, 10, 32),
            new MaskLevel("Forte", 2, 16, 48),
            new MaskLevel("Máximo", 1, 1, int.MaxValue, SingleBlock: true)
        };

        // Começa em "Médio"
        private int _maskLevelIndex = 1;


        // =====================================================
        // IMAGEM ORIGINAL
        // =====================================================

        private readonly BitmapSource _originalImage;


        // =====================================================
        // AMOSTRAGEM DE PIXEL / CONTA-GOTAS
        // =====================================================

        private BitmapSource _samplingImage = null!;

        private byte[] _samplingPixels =
            Array.Empty<byte>();

        private int _samplingStride;

        private WriteableBitmap _magnifierBitmap = null!;

        private const int MagnifierPixelCount = 11;

        private bool _isEyedropperActive;

        private bool _isColorMatrixDragging;

        private bool _isHueDragging;

        private bool _updatingColorPicker;

        private double _currentHue;

        private double _currentSaturation = 1.0;

        private double _currentValue = 1.0;

        private readonly List<Color> _recentColors =
            new List<Color>();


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

        // Cada ação sabe se desfazer e se refazer (desenhar, mover,
        // apagar, limpar, recortar)
        private sealed record HistoryEntry(
            Action Undo,
            Action Redo);


        private readonly Stack<HistoryEntry> _undoStack =
            new Stack<HistoryEntry>();


        private readonly Stack<HistoryEntry> _redoStack =
            new Stack<HistoryEntry>();


        // Há alterações ainda não copiadas/salvas?
        private bool _dirty;

        // Fechado pelo app (nova captura): não pergunta nada
        private bool _closeWithoutPrompt;


        // ---------------- Selecionar / mover ----------------

        private FrameworkElement? _selected;

        private bool _isMovingSelection;

        private Point _moveStart;

        private Vector _moveOrigin;


        // ---------------- Texto ----------------

        private static readonly double[] TextSizes = { 14, 18, 22, 28, 36, 48 };

        private double _textSize = 22;

        private bool _textBold = true;


        // =====================================================
        // CONSTRUTOR
        // =====================================================

        public EditorWindow(
            BitmapSource image)
        {
            InitializeComponent();


            // Barra de título escura, na cor do cabeçalho (#15171C)
            DarkTitleBar.Apply(
                this,
                Color.FromRgb(21, 23, 28)
            );


            _originalImage =
                image;


            InitializeSamplingImage();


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


            EyedropperOverlay.Width =
                _originalImage.PixelWidth;

            EyedropperOverlay.Height =
                _originalImage.PixelHeight;


            // Começa sem recorte (imagem inteira)
            ApplyCrop(
                new Int32Rect(
                    0,
                    0,
                    _originalImage.PixelWidth,
                    _originalImage.PixelHeight
                )
            );


            _toastTimer.Tick +=
                (_, _) =>
                {
                    _toastTimer.Stop();
                    HideToast();
                };

            Closed +=
                (_, _) =>
                {
                    _toastTimer.Stop();
                    ReleaseMemory();
                };


            PreviewKeyDown +=
                EditorWindow_PreviewKeyDown;


            // Capturas maiores que a janela já abrem ajustadas
            Loaded +=
                (_, _) =>
                    Dispatcher.BeginInvoke(
                        new Action(FitZoomIfLarger),
                        DispatcherPriority.Loaded
                    );


            MagnifierImage.Source =
                _magnifierBitmap;


            SetCurrentColor(
                Color.FromRgb(
                    255,
                    59,
                    48
                ),
                false,
                true
            );


            UpdateImageInfo();


            ApplySavedPreferences();

            UpdateHistoryButtons();

            ApplyShortcutTooltips();

            Closing +=
                EditorWindow_Closing;

            Loaded +=
                (_, _) =>
                {
                    if (EmbeddedMode)
                        NewCaptureButton.Visibility = Visibility.Collapsed;
                };

            // Janela arrastada para um monitor com outra escala
            DpiChanged +=
                (_, _) => SetZoom(_zoom);


            SetTool(
                EditorTool.Pen
            );
        }


        // =====================================================
        // PREFERÊNCIAS (cor, espessura, nível do mosaico)
        // =====================================================

        private void ApplySavedPreferences()
        {
            AppSettings settings =
                SettingsService.Current;

            if (TryParseHexColor(settings.EditorColor ?? "", out Color color))
            {
                SetCurrentColor(
                    color,
                    false,
                    true
                );
            }

            if (settings.ThicknessIndex >= 0 && settings.ThicknessIndex < ThicknessComboBox.Items.Count)
                ThicknessComboBox.SelectedIndex = settings.ThicknessIndex;

            if (settings.MaskLevelIndex >= 0 && settings.MaskLevelIndex < MaskLevelComboBox.Items.Count)
                MaskLevelComboBox.SelectedIndex = settings.MaskLevelIndex;

            if (settings.TextSizeIndex >= 0 && settings.TextSizeIndex < TextSizes.Length)
                TextSizeComboBox.SelectedIndex = settings.TextSizeIndex;

            _textBold = settings.TextBold;
            UpdateBoldButton();
        }


        private void SavePreferences()
        {
            AppSettings settings =
                SettingsService.Current;

            settings.EditorColor = FormatColorHex(GetCurrentColor());
            settings.ThicknessIndex = ThicknessComboBox.SelectedIndex;
            settings.MaskLevelIndex = MaskLevelComboBox.SelectedIndex;
            settings.TextSizeIndex = TextSizeComboBox.SelectedIndex;
            settings.TextBold = _textBold;

            SettingsService.Save();
        }


        private void ApplyShortcutTooltips()
        {
            (Button Button, string Text)[] tools =
            {
                (PenToolButton, "Caneta (P)"),
                (HighlighterToolButton, "Marca-texto: traço largo e transparente (H)"),
                (RectangleToolButton, "Retângulo (R)"),
                (EllipseToolButton, "Elipse (E)"),
                (ArrowToolButton, "Seta (A)"),
                (TextToolButton, "Texto (T)"),
                (StepToolButton, "Passos: clique para inserir 1, 2, 3... (N)"),
                (HideToolButton, "Ocultar com tarja de cor (O)"),
                (MaskToolButton, "Mascarar: pixelar uma área (M)"),
                (CropToolButton, "Recortar: arraste a parte que deve ficar (X)"),
                (SelectToolButton, "Selecionar: mover ou apagar marcações (V)"),
                (AutoMaskButton, "Mascarar dados: encontra CPF, CNPJ, e-mail, telefone e cartão e aplica o mosaico"),
                (EyedropperButton, "Conta-gotas: pegar uma cor da imagem (I)")
            };

            foreach (var (button, text) in tools)
            {
                button.ToolTip = text;

                // Nome lido por leitores de tela (botões só com ícone)
                System.Windows.Automation.AutomationProperties.SetName(
                    button,
                    text.Split(':', '(')[0].Trim());
            }
        }


        // =====================================================
        // FECHAR: IMAGEM FINAL E ÁREA DE TRANSFERÊNCIA
        // =====================================================

        private bool HasChanges() =>
            AnnotationCanvas.Children.Count > 0 || IsCropped();


        /// <summary>
        /// Solta imagens, pixels de amostragem e marcações ao fechar.
        /// FinalImage continua disponível (histórico e salvamento automático).
        /// </summary>
        private void ReleaseMemory()
        {
            _samplingPixels = Array.Empty<byte>();

            CaptureImage.Source = null;
            MagnifierImage.Source = null;

            AnnotationCanvas.Children.Clear();

            _undoStack.Clear();
            _redoStack.Clear();

            _selected = null;
            _activeElement = null;
        }


        /// <summary>Fecha sem perguntar (usado pelo app numa nova captura).</summary>
        /// <summary>
        /// Aberto por outra tela (ex.: revisão do gravador de passos):
        /// não pergunta ao fechar, não mexe na área de transferência
        /// e esconde "Novo print". A imagem editada fica em FinalImage.
        /// </summary>
        public bool EmbeddedMode { get; init; }


        public void CloseWithoutPrompt()
        {
            _closeWithoutPrompt = true;
            Close();
        }


        /// <summary>
        /// Pergunta se as alterações podem ser perdidas. Só pergunta
        /// quando nada as guardaria (sem salvamento automático e sem
        /// histórico) e elas ainda não foram copiadas nem salvas.
        /// Retorna false se o usuário cancelou.
        /// </summary>
        private bool ConfirmDiscardChanges()
        {
            CommitActiveText();

            AppSettings settings =
                SettingsService.Current;

            if (!_dirty || !HasChanges() || settings.AutoSave || settings.KeepHistory)
                return true;

            MessageBoxResult answer =
                MessageBox.Show(
                    this,
                    "As marcações ainda não foram salvas nem copiadas.\n\nDeseja salvar antes de fechar?",
                    "CapturaTela",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

            return answer switch
            {
                MessageBoxResult.Yes => SaveWithDialog(),
                MessageBoxResult.No => true,
                _ => false
            };
        }


        private void EditorWindow_Closing(
            object? sender,
            System.ComponentModel.CancelEventArgs e)
        {
            if (!_closeWithoutPrompt && !EmbeddedMode && !ConfirmDiscardChanges())
            {
                e.Cancel = true;
                return;
            }

            try
            {
                CommitActiveText();

                if (HasChanges())
                {
                    FinalImage = RenderEditedImage();

                    /*
                     * A captura original (sem máscaras) foi copiada
                     * logo após a captura. Se o usuário não copiou
                     * outra coisa desde então, troca pela versão
                     * editada — assim um Ctrl + V não cola os dados
                     * que foram escondidos no editor.
                     */
                    if (!EmbeddedMode && ClipboardHelper.StillHoldsOurContent())
                        ClipboardHelper.SetImage(FinalImage, excludeFromHistory: false);
                }
                else
                {
                    FinalImage = _originalImage;
                }

                SavePreferences();
            }
            catch
            {
                // Fechar nunca pode falhar
                FinalImage ??= _originalImage;
            }
        }


        // =====================================================
        // SELECIONAR FERRAMENTA
        // =====================================================

        private void Tool_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_isEyedropperActive)
            {
                EndEyedropper();
            }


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
            if (
                tool == EditorTool.Crop &&
                _currentTool != EditorTool.Crop
            )
            {
                _toolBeforeCrop =
                    _currentTool;
            }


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

            MaskToolButton.Background =
                normalBrush;

            HighlighterToolButton.Background =
                normalBrush;

            StepToolButton.Background =
                normalBrush;

            CropToolButton.Background =
                normalBrush;

            SelectToolButton.Background =
                normalBrush;


            // Ativa o escolhido

            switch (tool)
            {
                case EditorTool.Pen:

                    PenToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Caneta: arraste para desenhar à mão livre";

                    break;


                case EditorTool.Rectangle:

                    RectangleToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Retângulo: arraste para desenhar o contorno";

                    break;


                case EditorTool.Ellipse:

                    EllipseToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Elipse: arraste para desenhar o contorno";

                    break;


                case EditorTool.Arrow:

                    ArrowToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Seta: arraste do início até a ponta";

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


                case EditorTool.Mask:

                    MaskToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        MaskToolInfo();

                    break;


                case EditorTool.Highlighter:

                    HighlighterToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Marca-texto: arraste sobre o que quer destacar";

                    break;


                case EditorTool.Step:

                    StepToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        $"Passos: clique para inserir o número {NextStepNumber()}";

                    break;


                case EditorTool.Crop:

                    CropToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Recortar: arraste sobre a parte que deve ficar (Esc cancela)";

                    break;


                case EditorTool.Select:

                    SelectToolButton.Background =
                        activeBrush;

                    ToolInfoText.Text =
                        "Selecionar: clique numa marcação para mover • Delete apaga • Esc desmarca";

                    break;
            }


            if (tool != EditorTool.Select)
                ClearSelection();

            AnnotationCanvas.Cursor =
                tool == EditorTool.Select
                    ? Cursors.Arrow
                    : Cursors.Cross;


            // "Esp." não se aplica ao mosaico; no lugar dele
            // aparece o nível do mascaramento.

            bool isMask =
                tool == EditorTool.Mask;

            bool isText =
                tool == EditorTool.Text;

            Visibility thickness =
                isMask || isText ? Visibility.Collapsed : Visibility.Visible;

            ThicknessLabel.Visibility = thickness;
            ThicknessComboBox.Visibility = thickness;

            Visibility textOptions =
                isText ? Visibility.Visible : Visibility.Collapsed;

            TextSizeLabel.Visibility = textOptions;
            TextSizeComboBox.Visibility = textOptions;
            BoldButton.Visibility = textOptions;

            MaskLevelLabel.Visibility =
                isMask ? Visibility.Visible : Visibility.Collapsed;

            MaskLevelComboBox.Visibility =
                isMask ? Visibility.Visible : Visibility.Collapsed;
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


            if (string.IsNullOrWhiteSpace(hex))
                return;


            if (!TryParseHexColor(hex, out Color color))
                return;


            SetCurrentColor(
                color,
                true,
                true
            );
        }


        // =====================================================
        // ABRIR / FECHAR SELETOR COMPLETO
        // =====================================================

        private void ColorPickerButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();


            ColorPickerPopup.IsOpen =
                true;


            Dispatcher.BeginInvoke(
                new Action(
                    () =>
                    {
                        SyncColorPickerFromColor(
                            GetCurrentColor()
                        );
                    }
                ),
                DispatcherPriority.Loaded
            );
        }


        private void CloseColorPicker_Click(
            object sender,
            RoutedEventArgs e)
        {
            ColorPickerPopup.IsOpen =
                false;
        }


        // =====================================================
        // MATRIZ COMPLETA DE CORES
        // =====================================================

        private void ColorMatrix_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            _isColorMatrixDragging =
                true;


            ColorMatrix.CaptureMouse();


            UpdateColorFromMatrix(
                e.GetPosition(
                    ColorMatrix
                )
            );


            e.Handled =
                true;
        }


        private void ColorMatrix_MouseMove(
            object sender,
            MouseEventArgs e)
        {
            if (!_isColorMatrixDragging)
                return;


            UpdateColorFromMatrix(
                e.GetPosition(
                    ColorMatrix
                )
            );
        }


        private void ColorMatrix_MouseLeftButtonUp(
            object sender,
            MouseButtonEventArgs e)
        {
            if (!_isColorMatrixDragging)
                return;


            UpdateColorFromMatrix(
                e.GetPosition(
                    ColorMatrix
                )
            );


            _isColorMatrixDragging =
                false;


            ColorMatrix.ReleaseMouseCapture();


            AddRecentColor(
                GetCurrentColor()
            );


            e.Handled =
                true;
        }


        private void UpdateColorFromMatrix(
            Point point)
        {
            double width =
                GetActualOrDeclaredWidth(
                    ColorMatrix,
                    270
                );


            double height =
                GetActualOrDeclaredHeight(
                    ColorMatrix,
                    180
                );


            double x =
                Math.Clamp(
                    point.X,
                    0,
                    width
                );


            double y =
                Math.Clamp(
                    point.Y,
                    0,
                    height
                );


            _currentSaturation =
                width <= 0
                    ? 0
                    : x / width;


            _currentValue =
                height <= 0
                    ? 0
                    : 1.0 - (y / height);


            Color color =
                HsvToRgb(
                    _currentHue,
                    _currentSaturation,
                    _currentValue
                );


            SetCurrentColor(
                color,
                false,
                false
            );


            PositionColorMatrixSelector(
                x,
                y
            );
        }


        // =====================================================
        // BARRA DE TONALIDADE
        // =====================================================

        private void HueBar_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            _isHueDragging =
                true;


            HueBar.CaptureMouse();


            UpdateHueFromBar(
                e.GetPosition(
                    HueBar
                )
            );


            e.Handled =
                true;
        }


        private void HueBar_MouseMove(
            object sender,
            MouseEventArgs e)
        {
            if (!_isHueDragging)
                return;


            UpdateHueFromBar(
                e.GetPosition(
                    HueBar
                )
            );
        }


        private void HueBar_MouseLeftButtonUp(
            object sender,
            MouseButtonEventArgs e)
        {
            if (!_isHueDragging)
                return;


            UpdateHueFromBar(
                e.GetPosition(
                    HueBar
                )
            );


            _isHueDragging =
                false;


            HueBar.ReleaseMouseCapture();


            AddRecentColor(
                GetCurrentColor()
            );


            e.Handled =
                true;
        }


        private void UpdateHueFromBar(
            Point point)
        {
            double width =
                GetActualOrDeclaredWidth(
                    HueBar,
                    270
                );


            double x =
                Math.Clamp(
                    point.X,
                    0,
                    width
                );


            _currentHue =
                width <= 0
                    ? 0
                    : (x / width) * 360.0;


            if (_currentHue >= 360.0)
            {
                _currentHue =
                    359.999;
            }


            UpdateColorMatrixHueLayer();


            PositionHueSelector(
                x
            );


            Color color =
                HsvToRgb(
                    _currentHue,
                    _currentSaturation,
                    _currentValue
                );


            SetCurrentColor(
                color,
                false,
                false
            );
        }


        // =====================================================
        // HEX / RGB
        // =====================================================

        private void HexColorTextBox_PreviewKeyDown(
            object sender,
            KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;


            e.Handled =
                true;


            ApplyHexTextBoxColor();
        }


        private void HexColorTextBox_LostKeyboardFocus(
            object sender,
            KeyboardFocusChangedEventArgs e)
        {
            ApplyHexTextBoxColor();
        }


        private void ApplyHexTextBoxColor()
        {
            if (HexColorTextBox == null)
                return;


            string text =
                HexColorTextBox.Text.Trim();


            if (!text.StartsWith("#"))
            {
                text =
                    "#" + text;
            }


            if (TryParseHexColor(
                text,
                out Color color
            ))
            {
                SetCurrentColor(
                    color,
                    true,
                    true
                );
            }
            else
            {
                UpdateColorDetails(
                    GetCurrentColor()
                );
            }
        }


        private static bool TryParseHexColor(
            string value,
            out Color color)
        {
            color =
                Colors.Transparent;


            try
            {
                object? parsed =
                    ColorConverter.ConvertFromString(
                        value
                    );


                if (parsed is Color parsedColor)
                {
                    color =
                        Color.FromRgb(
                            parsedColor.R,
                            parsedColor.G,
                            parsedColor.B
                        );


                    return true;
                }
            }
            catch
            {
            }


            return false;
        }


        // =====================================================
        // DEFINE A COR ATUAL
        // =====================================================

        private void SetCurrentColor(
            Color color,
            bool addToRecent,
            bool syncPicker)
        {
            color =
                Color.FromRgb(
                    color.R,
                    color.G,
                    color.B
                );


            _currentBrush =
                new SolidColorBrush(
                    color
                );


            CurrentColorIndicator.Background =
                _currentBrush;


            if (syncPicker)
            {
                SyncColorPickerFromColor(
                    color
                );
            }
            else
            {
                UpdateColorDetails(
                    color
                );
            }


            if (addToRecent)
            {
                AddRecentColor(
                    color
                );
            }
        }


        private Color GetCurrentColor()
        {
            if (_currentBrush is SolidColorBrush solidBrush)
            {
                return solidBrush.Color;
            }


            return Colors.Black;
        }


        private void SyncColorPickerFromColor(
            Color color)
        {
            if (_updatingColorPicker)
                return;


            _updatingColorPicker =
                true;


            RgbToHsv(
                color,
                out _currentHue,
                out _currentSaturation,
                out _currentValue
            );


            UpdateColorMatrixHueLayer();


            UpdateColorDetails(
                color
            );


            double matrixWidth =
                GetActualOrDeclaredWidth(
                    ColorMatrix,
                    270
                );


            double matrixHeight =
                GetActualOrDeclaredHeight(
                    ColorMatrix,
                    180
                );


            PositionColorMatrixSelector(
                _currentSaturation *
                matrixWidth,

                (1.0 - _currentValue) *
                matrixHeight
            );


            double hueWidth =
                GetActualOrDeclaredWidth(
                    HueBar,
                    270
                );


            PositionHueSelector(
                (_currentHue / 360.0) *
                hueWidth
            );


            _updatingColorPicker =
                false;
        }


        private void UpdateColorMatrixHueLayer()
        {
            if (ColorMatrixHueLayer == null)
                return;


            Color hueColor =
                HsvToRgb(
                    _currentHue,
                    1.0,
                    1.0
                );


            ColorMatrixHueLayer.Background =
                new SolidColorBrush(
                    hueColor
                );
        }


        private void UpdateColorDetails(
            Color color)
        {
            string hex =
                FormatColorHex(
                    color
                );


            CurrentColorHexText.Text =
                hex;


            ColorPickerPreview.Background =
                new SolidColorBrush(
                    color
                );


            HexColorTextBox.Text =
                hex;


            RgbColorText.Text =
                $"RGB {color.R}, {color.G}, {color.B}";
        }


        private static string FormatColorHex(
            Color color)
        {
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }


        private void PositionColorMatrixSelector(
            double x,
            double y)
        {
            if (ColorMatrixSelector == null)
                return;


            Canvas.SetLeft(
                ColorMatrixSelector,
                x -
                (
                    ColorMatrixSelector.Width /
                    2.0
                )
            );


            Canvas.SetTop(
                ColorMatrixSelector,
                y -
                (
                    ColorMatrixSelector.Height /
                    2.0
                )
            );
        }


        private void PositionHueSelector(
            double x)
        {
            if (HueSelector == null)
                return;


            Canvas.SetLeft(
                HueSelector,
                x -
                (
                    HueSelector.Width /
                    2.0
                )
            );
        }


        private static double GetActualOrDeclaredWidth(
            FrameworkElement element,
            double fallback)
        {
            if (element.ActualWidth > 0)
                return element.ActualWidth;


            if (
                !double.IsNaN(
                    element.Width
                ) &&
                element.Width > 0
            )
            {
                return element.Width;
            }


            return fallback;
        }


        private static double GetActualOrDeclaredHeight(
            FrameworkElement element,
            double fallback)
        {
            if (element.ActualHeight > 0)
                return element.ActualHeight;


            if (
                !double.IsNaN(
                    element.Height
                ) &&
                element.Height > 0
            )
            {
                return element.Height;
            }


            return fallback;
        }


        // =====================================================
        // CORES RECENTES
        // =====================================================

        private void AddRecentColor(
            Color color)
        {
            color =
                Color.FromRgb(
                    color.R,
                    color.G,
                    color.B
                );


            _recentColors.RemoveAll(
                existing =>
                    existing.R == color.R &&
                    existing.G == color.G &&
                    existing.B == color.B
            );


            _recentColors.Insert(
                0,
                color
            );


            if (_recentColors.Count > 8)
            {
                _recentColors.RemoveRange(
                    8,
                    _recentColors.Count - 8
                );
            }


            RebuildRecentColors();
        }


        private void RebuildRecentColors()
        {
            RecentColorsPanel.Children.Clear();


            foreach (Color color in _recentColors)
            {
                string hex =
                    FormatColorHex(
                        color
                    );


                Button button =
                    new Button
                    {
                        Background =
                            new SolidColorBrush(
                                color
                            ),

                        Tag =
                            hex,

                        ToolTip =
                            hex,

                        Style =
                            (Style)FindResource(
                                "ColorButton"
                            )
                    };


                button.Click +=
                    Color_Click;


                RecentColorsPanel.Children.Add(
                    button
                );
            }
        }


        // =====================================================
        // CONVERSÃO HSV <-> RGB
        // =====================================================

        private static void RgbToHsv(
            Color color,
            out double hue,
            out double saturation,
            out double value)
        {
            double r =
                color.R / 255.0;

            double g =
                color.G / 255.0;

            double b =
                color.B / 255.0;


            double max =
                Math.Max(
                    r,
                    Math.Max(
                        g,
                        b
                    )
                );


            double min =
                Math.Min(
                    r,
                    Math.Min(
                        g,
                        b
                    )
                );


            double delta =
                max - min;


            value =
                max;


            saturation =
                max <= 0
                    ? 0
                    : delta / max;


            if (delta <= 0.000001)
            {
                hue =
                    0;

                return;
            }


            if (Math.Abs(max - r) < 0.000001)
            {
                hue =
                    60.0 *
                    (
                        ((g - b) / delta) %
                        6.0
                    );
            }
            else if (
                Math.Abs(
                    max - g
                ) <
                0.000001
            )
            {
                hue =
                    60.0 *
                    (
                        ((b - r) / delta) +
                        2.0
                    );
            }
            else
            {
                hue =
                    60.0 *
                    (
                        ((r - g) / delta) +
                        4.0
                    );
            }


            if (hue < 0)
            {
                hue +=
                    360.0;
            }
        }


        private static Color HsvToRgb(
            double hue,
            double saturation,
            double value)
        {
            hue =
                ((hue % 360.0) + 360.0) %
                360.0;


            saturation =
                Math.Clamp(
                    saturation,
                    0.0,
                    1.0
                );


            value =
                Math.Clamp(
                    value,
                    0.0,
                    1.0
                );


            double chroma =
                value *
                saturation;


            double x =
                chroma *
                (
                    1.0 -
                    Math.Abs(
                        ((hue / 60.0) % 2.0) -
                        1.0
                    )
                );


            double m =
                value -
                chroma;


            double r1;
            double g1;
            double b1;


            if (hue < 60)
            {
                r1 = chroma;
                g1 = x;
                b1 = 0;
            }
            else if (hue < 120)
            {
                r1 = x;
                g1 = chroma;
                b1 = 0;
            }
            else if (hue < 180)
            {
                r1 = 0;
                g1 = chroma;
                b1 = x;
            }
            else if (hue < 240)
            {
                r1 = 0;
                g1 = x;
                b1 = chroma;
            }
            else if (hue < 300)
            {
                r1 = x;
                g1 = 0;
                b1 = chroma;
            }
            else
            {
                r1 = chroma;
                g1 = 0;
                b1 = x;
            }


            byte r =
                (byte)Math.Round(
                    (r1 + m) *
                    255.0
                );


            byte g =
                (byte)Math.Round(
                    (g1 + m) *
                    255.0
                );


            byte b =
                (byte)Math.Round(
                    (b1 + m) *
                    255.0
                );


            return Color.FromRgb(
                r,
                g,
                b
            );
        }


        // =====================================================
        // CONTA-GOTAS
        // =====================================================

        private void EyedropperButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();


            ColorPickerPopup.IsOpen =
                false;


            _isEyedropperActive =
                true;


            EyedropperMagnifier.Visibility =
                Visibility.Collapsed;


            AnnotationCanvas.Cursor =
                Cursors.Cross;


            ToolInfoText.Text =
                "Conta-gotas: mova sobre a imagem e clique no pixel desejado";
        }


        private void EndEyedropper()
        {
            _isEyedropperActive =
                false;


            EyedropperMagnifier.Visibility =
                Visibility.Collapsed;


            AnnotationCanvas.Cursor =
                Cursors.Cross;


            SetTool(
                _currentTool
            );
        }


        private void AnnotationCanvas_MouseLeave(
            object sender,
            MouseEventArgs e)
        {
            if (_isEyedropperActive)
            {
                EyedropperMagnifier.Visibility =
                    Visibility.Collapsed;
            }
        }


        private void EditorWindow_PreviewKeyDown(
            object sender,
            KeyEventArgs e)
        {
            // Esc durante "Recortar" volta à ferramenta anterior
            if (
                e.Key == Key.Escape &&
                _currentTool == EditorTool.Crop &&
                _activeTextBox == null
            )
            {
                CancelCropDrag();

                SetTool(
                    _toolBeforeCrop
                );

                e.Handled =
                    true;

                return;
            }

            if (
                _isEyedropperActive &&
                e.Key == Key.Escape
            )
            {
                EndEyedropper();


                e.Handled =
                    true;

                return;
            }


            // Digitando (texto, código da cor): teclas normais
            if (Keyboard.FocusedElement is TextBox)
                return;

            if (HandleShortcut(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
                e.Handled = true;
        }


        // =====================================================
        // ATALHOS DE TECLADO
        // =====================================================

        private bool HandleShortcut(
            Key key,
            ModifierKeys modifiers)
        {
            RoutedEventArgs args =
                new RoutedEventArgs();

            if (modifiers == ModifierKeys.Control)
            {
                switch (key)
                {
                    case Key.Z: Undo_Click(this, args); return true;
                    case Key.Y: Redo_Click(this, args); return true;
                    case Key.C: Copy_Click(this, args); return true;
                    case Key.S: Save_Click(this, args); return true;
                    case Key.T: Pin_Click(this, args); return true;

                    case Key.D0:
                    case Key.NumPad0: ZoomFit_Click(this, args); return true;

                    case Key.D1:
                    case Key.NumPad1: ZoomReset_Click(this, args); return true;

                    case Key.OemPlus:
                    case Key.Add: ZoomIn_Click(this, args); return true;

                    case Key.OemMinus:
                    case Key.Subtract: ZoomOut_Click(this, args); return true;
                }

                return false;
            }

            if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Z)
            {
                Redo_Click(this, args);
                return true;
            }

            if (modifiers != ModifierKeys.None)
                return false;

            if ((key == Key.Delete || key == Key.Back) && _selected != null)
            {
                DeleteSelected();
                return true;
            }

            if (key == Key.Escape && _selected != null)
            {
                ClearSelection();
                return true;
            }

            EditorTool? tool =
                key switch
                {
                    Key.P => EditorTool.Pen,
                    Key.H => EditorTool.Highlighter,
                    Key.R => EditorTool.Rectangle,
                    Key.E => EditorTool.Ellipse,
                    Key.A => EditorTool.Arrow,
                    Key.T => EditorTool.Text,
                    Key.N => EditorTool.Step,
                    Key.O => EditorTool.Hide,
                    Key.M => EditorTool.Mask,
                    Key.X => EditorTool.Crop,
                    Key.V => EditorTool.Select,
                    _ => null
                };

            if (tool is EditorTool chosen)
            {
                if (_isEyedropperActive)
                    EndEyedropper();

                CommitActiveText();

                SetTool(chosen);

                return true;
            }

            if (key == Key.I)
            {
                EyedropperButton_Click(this, args);
                return true;
            }

            return false;
        }


        // =====================================================
        // IMAGEM PARA AMOSTRAGEM DE PIXEL
        // =====================================================

        private void InitializeSamplingImage()
        {
            if (
                _originalImage.Format ==
                PixelFormats.Bgra32
            )
            {
                _samplingImage =
                    _originalImage;
            }
            else
            {
                FormatConvertedBitmap converted =
                    new FormatConvertedBitmap(
                        _originalImage,
                        PixelFormats.Bgra32,
                        null,
                        0
                    );


                converted.Freeze();


                _samplingImage =
                    converted;
            }


            _samplingStride =
                _samplingImage.PixelWidth *
                4;


            _samplingPixels =
                new byte[
                    _samplingStride *
                    _samplingImage.PixelHeight
                ];


            _samplingImage.CopyPixels(
                _samplingPixels,
                _samplingStride,
                0
            );


            _magnifierBitmap =
                new WriteableBitmap(
                    MagnifierPixelCount,
                    MagnifierPixelCount,
                    96,
                    96,
                    PixelFormats.Bgra32,
                    null
                );
        }


        private Color GetOriginalPixelColor(
            Point point)
        {
            int x =
                Math.Clamp(
                    (int)Math.Floor(
                        point.X
                    ),
                    0,
                    _samplingImage.PixelWidth - 1
                );


            int y =
                Math.Clamp(
                    (int)Math.Floor(
                        point.Y
                    ),
                    0,
                    _samplingImage.PixelHeight - 1
                );


            return GetOriginalPixelColor(
                x,
                y
            );
        }


        private Color GetOriginalPixelColor(
            int x,
            int y)
        {
            x =
                Math.Clamp(
                    x,
                    0,
                    _samplingImage.PixelWidth - 1
                );


            y =
                Math.Clamp(
                    y,
                    0,
                    _samplingImage.PixelHeight - 1
                );


            int index =
                (y * _samplingStride) +
                (x * 4);


            byte blue =
                _samplingPixels[
                    index
                ];


            byte green =
                _samplingPixels[
                    index + 1
                ];


            byte red =
                _samplingPixels[
                    index + 2
                ];


            return Color.FromRgb(
                red,
                green,
                blue
            );
        }


        private void UpdateEyedropperMagnifier(
            Point point)
        {
            int centerX =
                Math.Clamp(
                    (int)Math.Floor(
                        point.X
                    ),
                    0,
                    _samplingImage.PixelWidth - 1
                );


            int centerY =
                Math.Clamp(
                    (int)Math.Floor(
                        point.Y
                    ),
                    0,
                    _samplingImage.PixelHeight - 1
                );


            int half =
                MagnifierPixelCount /
                2;


            int destinationStride =
                MagnifierPixelCount *
                4;


            byte[] buffer =
                new byte[
                    destinationStride *
                    MagnifierPixelCount
                ];


            for (
                int outputY = 0;
                outputY < MagnifierPixelCount;
                outputY++
            )
            {
                int sourceY =
                    Math.Clamp(
                        centerY +
                        outputY -
                        half,
                        0,
                        _samplingImage.PixelHeight - 1
                    );


                for (
                    int outputX = 0;
                    outputX < MagnifierPixelCount;
                    outputX++
                )
                {
                    int sourceX =
                        Math.Clamp(
                            centerX +
                            outputX -
                            half,
                            0,
                            _samplingImage.PixelWidth - 1
                        );


                    int sourceIndex =
                        (sourceY * _samplingStride) +
                        (sourceX * 4);


                    int destinationIndex =
                        (outputY * destinationStride) +
                        (outputX * 4);


                    buffer[
                        destinationIndex
                    ] =
                        _samplingPixels[
                            sourceIndex
                        ];


                    buffer[
                        destinationIndex + 1
                    ] =
                        _samplingPixels[
                            sourceIndex + 1
                        ];


                    buffer[
                        destinationIndex + 2
                    ] =
                        _samplingPixels[
                            sourceIndex + 2
                        ];


                    buffer[
                        destinationIndex + 3
                    ] =
                        255;
                }
            }


            _magnifierBitmap.WritePixels(
                new Int32Rect(
                    0,
                    0,
                    MagnifierPixelCount,
                    MagnifierPixelCount
                ),
                buffer,
                destinationStride,
                0
            );


            Color pixelColor =
                GetOriginalPixelColor(
                    centerX,
                    centerY
                );


            MagnifierColorSwatch.Background =
                new SolidColorBrush(
                    pixelColor
                );


            MagnifierHexText.Text =
                FormatColorHex(
                    pixelColor
                );


            MagnifierRgbText.Text =
                $"RGB {pixelColor.R}, {pixelColor.G}, {pixelColor.B}";


            PositionEyedropperMagnifier(
                point
            );


            EyedropperMagnifier.Visibility =
                Visibility.Visible;
        }


        private void PositionEyedropperMagnifier(
            Point point)
        {
            const double offset =
                24;


            double magnifierWidth =
                EyedropperMagnifier.Width;


            double magnifierHeight =
                EyedropperMagnifier.ActualHeight > 0
                    ? EyedropperMagnifier.ActualHeight
                    : 190;


            double left =
                point.X +
                offset;


            double top =
                point.Y +
                offset;


            if (
                left +
                magnifierWidth >
                _cropRect.X + _cropRect.Width
            )
            {
                left =
                    point.X -
                    magnifierWidth -
                    offset;
            }


            if (
                top +
                magnifierHeight >
                _cropRect.Y + _cropRect.Height
            )
            {
                top =
                    point.Y -
                    magnifierHeight -
                    offset;
            }


            left =
                Math.Max(
                    _cropRect.X,
                    left
                );


            top =
                Math.Max(
                    _cropRect.Y,
                    top
                );


            Canvas.SetLeft(
                EyedropperMagnifier,
                left
            );


            Canvas.SetTop(
                EyedropperMagnifier,
                top
            );
        }


        // =====================================================
        // ESPESSURA
        // =====================================================

        // =====================================================
        // NÍVEL DO MASCARAMENTO
        // =====================================================

        private void MaskLevelComboBox_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (sender is not ComboBox comboBox)
                return;

            if (
                comboBox.SelectedIndex < 0 ||
                comboBox.SelectedIndex >= MaskLevels.Length
            )
            {
                return;
            }

            _maskLevelIndex =
                comboBox.SelectedIndex;

            // Pode disparar durante InitializeComponent
            if (
                ToolInfoText != null &&
                _currentTool == EditorTool.Mask
            )
            {
                ToolInfoText.Text =
                    MaskToolInfo();
            }
        }


        private string MaskToolInfo()
        {
            return
                $"Mascarar ({MaskLevels[_maskLevelIndex].Name}): " +
                "arraste sobre a área para pixelar";
        }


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
            // CONTA-GOTAS
            // =================================================

            if (_isEyedropperActive)
            {
                UpdateEyedropperMagnifier(
                    point
                );


                Color sampledColor =
                    GetOriginalPixelColor(
                        point
                    );


                SetCurrentColor(
                    sampledColor,
                    true,
                    true
                );


                EndEyedropper();


                e.Handled =
                    true;


                return;
            }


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


            // =================================================
            // SELECIONAR / MOVER
            // =================================================

            if (
                _currentTool ==
                EditorTool.Select
            )
            {
                FrameworkElement? hit =
                    FindAnnotationAt(point);

                SelectAnnotation(hit);

                if (hit != null)
                {
                    _isMovingSelection = true;
                    _moveStart = point;
                    _moveOrigin = GetOffset(hit);

                    AnnotationCanvas.CaptureMouse();
                }

                e.Handled =
                    true;

                return;
            }


            // =================================================
            // PASSOS (um clique, sem arrastar)
            // =================================================

            if (
                _currentTool ==
                EditorTool.Step
            )
            {
                AddStepMarker(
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
                                0,

                            Tag =
                                PrivacyElementTag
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


                // =============================================
                // MASCARAR (prévia enquanto arrasta)
                // =============================================

                case EditorTool.Mask:

                    Rectangle maskPreview =
                        new Rectangle
                        {
                            Fill =
                                new SolidColorBrush(
                                    Color.FromArgb(70, 91, 95, 239)
                                ),

                            Stroke =
                                new SolidColorBrush(
                                    Color.FromRgb(124, 130, 255)
                                ),

                            StrokeThickness =
                                1.5,

                            StrokeDashArray =
                                new DoubleCollection { 4, 3 }
                        };


                    _activeElement =
                        maskPreview;


                    AnnotationCanvas.Children.Add(
                        maskPreview
                    );


                    Canvas.SetLeft(
                        maskPreview,
                        _startPoint.X
                    );


                    Canvas.SetTop(
                        maskPreview,
                        _startPoint.Y
                    );

                    break;


                // =============================================
                // MARCA-TEXTO
                // =============================================

                case EditorTool.Highlighter:

                    Polyline highlight =
                        new Polyline
                        {
                            // Cor atual com ~40% de opacidade
                            Stroke =
                                new SolidColorBrush(
                                    WithAlpha(
                                        GetCurrentColor(),
                                        105
                                    )
                                ),

                            // Bem mais largo que a caneta
                            StrokeThickness =
                                Math.Max(
                                    14,
                                    _strokeThickness * 4
                                ),

                            StrokeLineJoin =
                                PenLineJoin.Round,

                            StrokeStartLineCap =
                                PenLineCap.Flat,

                            StrokeEndLineCap =
                                PenLineCap.Flat
                        };


                    highlight.Points.Add(
                        _startPoint
                    );


                    _activeElement =
                        highlight;


                    AnnotationCanvas.Children.Add(
                        highlight
                    );

                    break;


                // =============================================
                // RECORTAR (prévia enquanto arrasta)
                // =============================================

                case EditorTool.Crop:

                    Rectangle cropPreview =
                        new Rectangle
                        {
                            Fill =
                                new SolidColorBrush(
                                    Color.FromArgb(40, 255, 255, 255)
                                ),

                            Stroke =
                                Brushes.White,

                            StrokeThickness =
                                1.5,

                            StrokeDashArray =
                                new DoubleCollection { 5, 3 }
                        };


                    _activeElement =
                        cropPreview;


                    AnnotationCanvas.Children.Add(
                        cropPreview
                    );


                    Canvas.SetLeft(
                        cropPreview,
                        _startPoint.X
                    );


                    Canvas.SetTop(
                        cropPreview,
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
            Point currentPoint =
                ClampPoint(
                    e.GetPosition(
                        AnnotationCanvas
                    )
                );


            if (_isEyedropperActive)
            {
                UpdateEyedropperMagnifier(
                    currentPoint
                );


                return;
            }


            // Selecionar: arrastando a marcação ou só passando o mouse
            if (_currentTool == EditorTool.Select)
            {
                if (_isMovingSelection && _selected != null)
                {
                    SetOffset(
                        _selected,
                        _moveOrigin + (currentPoint - _moveStart));

                    UpdateSelectionBox();
                }
                else
                {
                    AnnotationCanvas.Cursor =
                        FindAnnotationAt(currentPoint) != null
                            ? Cursors.SizeAll
                            : Cursors.Arrow;
                }

                return;
            }


            if (
                !_isDrawing ||
                _activeElement == null
            )
            {
                return;
            }


            switch (_currentTool)
            {
                // =============================================
                // CANETA
                // =============================================

                case EditorTool.Pen:
                case EditorTool.Highlighter:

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
                case EditorTool.Mask:
                case EditorTool.Crop:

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
            // Fim do arrasto de uma marcação: entra no Desfazer
            if (_isMovingSelection)
            {
                _isMovingSelection = false;

                AnnotationCanvas.ReleaseMouseCapture();

                if (_selected is FrameworkElement moved)
                {
                    Vector from = _moveOrigin;
                    Vector to = GetOffset(moved);

                    if ((to - from).Length > 0.5)
                    {
                        PushHistory(
                            new HistoryEntry(
                                () => { SetOffset(moved, from); UpdateSelectionBox(); },
                                () => { SetOffset(moved, to); UpdateSelectionBox(); }));
                    }
                }

                return;
            }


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
                _currentTool != EditorTool.Highlighter &&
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


            // Recorte: a prévia some e o recorte é aplicado
            // (não entra no desfazer; use "Desfazer recorte")

            if (_currentTool == EditorTool.Crop)
            {
                AnnotationCanvas.Children.Remove(
                    _activeElement
                );


                _activeElement =
                    null;


                ApplyCropFromPoints(
                    _startPoint,
                    endPoint
                );


                return;
            }


            // Troca a prévia pelo mosaico definitivo

            if (_currentTool == EditorTool.Mask)
            {
                AnnotationCanvas.Children.Remove(
                    _activeElement
                );


                _activeElement =
                    CreatePixelatedMask(
                        _startPoint,
                        endPoint
                    );


                AnnotationCanvas.Children.Add(
                    _activeElement
                );
            }


            PushAdd(_activeElement);


            _activeElement =
                null;
        }


        // =====================================================
        // MASCARAR / MOSAICO
        // =====================================================
        //
        // Cada bloco recebe a cor média dos pixels originais
        // daquela região. O resultado é uma imagem nova: os
        // pixels originais não ficam no elemento, então o
        // mosaico não pode ser revertido na imagem salva ou
        // copiada.

        private Image CreatePixelatedMask(
            Point start,
            Point end)
        {
            int imageWidth =
                _samplingImage.PixelWidth;

            int imageHeight =
                _samplingImage.PixelHeight;


            int x0 =
                Math.Clamp(
                    (int)Math.Floor(Math.Min(start.X, end.X)),
                    0,
                    imageWidth - 1
                );

            int y0 =
                Math.Clamp(
                    (int)Math.Floor(Math.Min(start.Y, end.Y)),
                    0,
                    imageHeight - 1
                );

            int x1 =
                Math.Clamp(
                    (int)Math.Ceiling(Math.Max(start.X, end.X)),
                    x0 + 1,
                    imageWidth
                );

            int y1 =
                Math.Clamp(
                    (int)Math.Ceiling(Math.Max(start.Y, end.Y)),
                    y0 + 1,
                    imageHeight
                );


            int width =
                x1 - x0;

            int height =
                y1 - y0;


            // Áreas maiores recebem blocos maiores; o nível
            // escolhido define o quanto.
            MaskLevel level =
                MaskLevels[_maskLevelIndex];

            int blockSize =
                level.SingleBlock
                    ? Math.Max(width, height)
                    : Math.Clamp(
                        Math.Min(width, height) / level.Divisor,
                        level.MinBlock,
                        level.MaxBlock
                    );


            int outputStride =
                width * 4;

            byte[] output =
                new byte[outputStride * height];


            for (int blockY = 0; blockY < height; blockY += blockSize)
            {
                int blockHeight =
                    Math.Min(blockSize, height - blockY);

                for (int blockX = 0; blockX < width; blockX += blockSize)
                {
                    int blockWidth =
                        Math.Min(blockSize, width - blockX);


                    long blue = 0;
                    long green = 0;
                    long red = 0;

                    for (int y = 0; y < blockHeight; y++)
                    {
                        int rowIndex =
                            (y0 + blockY + y) * _samplingStride +
                            (x0 + blockX) * 4;

                        for (int x = 0; x < blockWidth; x++)
                        {
                            int index =
                                rowIndex + x * 4;

                            blue += _samplingPixels[index];
                            green += _samplingPixels[index + 1];
                            red += _samplingPixels[index + 2];
                        }
                    }


                    int count =
                        blockWidth * blockHeight;

                    byte averageBlue = (byte)(blue / count);
                    byte averageGreen = (byte)(green / count);
                    byte averageRed = (byte)(red / count);


                    for (int y = 0; y < blockHeight; y++)
                    {
                        int rowIndex =
                            (blockY + y) * outputStride +
                            blockX * 4;

                        for (int x = 0; x < blockWidth; x++)
                        {
                            int index =
                                rowIndex + x * 4;

                            output[index] = averageBlue;
                            output[index + 1] = averageGreen;
                            output[index + 2] = averageRed;
                            output[index + 3] = 255;
                        }
                    }
                }
            }


            BitmapSource mosaic =
                BitmapSource.Create(
                    width,
                    height,
                    96,
                    96,
                    PixelFormats.Bgra32,
                    null,
                    output,
                    outputStride
                );

            mosaic.Freeze();


            Image mask =
                new Image
                {
                    Source =
                        mosaic,

                    Width =
                        width,

                    Height =
                        height,

                    Stretch =
                        Stretch.Fill,

                    IsHitTestVisible =
                        false,

                    Tag =
                        PrivacyElementTag
                };


            RenderOptions.SetBitmapScalingMode(
                mask,
                BitmapScalingMode.NearestNeighbor
            );


            Canvas.SetLeft(
                mask,
                x0
            );

            Canvas.SetTop(
                mask,
                y0
            );


            return mask;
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
                        _textSize,

                    FontWeight =
                        _textBold ? FontWeights.SemiBold : FontWeights.Normal,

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
                        _cropRect.X,
                        _cropRect.X + _cropRect.Width -
                        textBox.Width
                    )
                );


            double top =
                Math.Min(
                    point.Y,
                    Math.Max(
                        _cropRect.Y,
                        _cropRect.Y + _cropRect.Height -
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

            FontWeight fontWeight =
                textBox.FontWeight;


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
                        fontWeight,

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


            PushAdd(textBlock);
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
            ClearSelection();

            if (_undoStack.Count == 0)
                return;

            HistoryEntry entry =
                _undoStack.Pop();

            entry.Undo();

            _redoStack.Push(entry);

            _dirty = true;

            UpdateHistoryButtons();
        }


        // =====================================================
        // REFAZER
        // =====================================================

        private void Redo_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();
            ClearSelection();

            if (_redoStack.Count == 0)
                return;

            HistoryEntry entry =
                _redoStack.Pop();

            entry.Redo();

            _undoStack.Push(entry);

            _dirty = true;

            UpdateHistoryButtons();
        }


        // =====================================================
        // LIMPAR (pode ser desfeito)
        // =====================================================

        private void Clear_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();
            ClearSelection();

            if (AnnotationCanvas.Children.Count == 0)
                return;

            List<UIElement> removed =
                AnnotationCanvas.Children.Cast<UIElement>().ToList();

            void RemoveAll() => AnnotationCanvas.Children.Clear();

            void RestoreAll()
            {
                foreach (UIElement element in removed)
                    AnnotationCanvas.Children.Add(element);
            }

            RemoveAll();

            PushHistory(new HistoryEntry(RestoreAll, RemoveAll));

            ShowToast("Marcações removidas. Use Desfazer (Ctrl + Z) para voltar.");
        }


        // =====================================================
        // HISTÓRICO: AUXILIARES
        // =====================================================

        private void PushHistory(
            HistoryEntry entry)
        {
            _undoStack.Push(entry);
            _redoStack.Clear();

            _dirty = true;

            UpdateHistoryButtons();
        }


        private void PushAdd(
            UIElement element)
        {
            PushHistory(
                new HistoryEntry(
                    () => AnnotationCanvas.Children.Remove(element),
                    () => AnnotationCanvas.Children.Add(element)));
        }


        private void UpdateHistoryButtons()
        {
            UndoButton.IsEnabled = _undoStack.Count > 0;
            RedoButton.IsEnabled = _redoStack.Count > 0;
        }


        // =====================================================
        // SELECIONAR, MOVER E APAGAR MARCAÇÕES
        // =====================================================

        private FrameworkElement? FindAnnotationAt(
            Point point)
        {
            for (int i = AnnotationCanvas.Children.Count - 1; i >= 0; i--)
            {
                if (AnnotationCanvas.Children[i] is not FrameworkElement element)
                    continue;

                if (ReferenceEquals(element, _activeTextBox))
                    continue;

                Rect bounds =
                    GetAnnotationBounds(element);

                bounds.Inflate(4, 4);

                if (bounds.Contains(point))
                    return element;
            }

            return null;
        }


        private Rect GetAnnotationBounds(
            FrameworkElement element)
        {
            try
            {
                Rect local =
                    VisualTreeHelper.GetDescendantBounds(element);

                if (local.IsEmpty)
                    local = new Rect(0, 0, element.ActualWidth, element.ActualHeight);

                return element
                    .TransformToAncestor(AnnotationCanvas)
                    .TransformBounds(local);
            }
            catch
            {
                return Rect.Empty;
            }
        }


        private static Vector GetOffset(
            UIElement element) =>
            element.RenderTransform is TranslateTransform t
                ? new Vector(t.X, t.Y)
                : new Vector(0, 0);


        private static void SetOffset(
            UIElement element,
            Vector offset)
        {
            element.RenderTransform =
                new TranslateTransform(offset.X, offset.Y);
        }


        private void SelectAnnotation(
            FrameworkElement? element)
        {
            _selected = element;

            UpdateSelectionBox();
        }


        private void ClearSelection()
        {
            _selected = null;
            _isMovingSelection = false;

            SelectionBox.Visibility =
                Visibility.Collapsed;
        }


        private void UpdateSelectionBox()
        {
            if (_selected == null || !AnnotationCanvas.Children.Contains(_selected))
            {
                ClearSelection();
                return;
            }

            AnnotationCanvas.UpdateLayout();

            Rect bounds =
                GetAnnotationBounds(_selected);

            if (bounds.IsEmpty)
            {
                ClearSelection();
                return;
            }

            bounds.Inflate(4, 4);

            Canvas.SetLeft(SelectionBox, bounds.X);
            Canvas.SetTop(SelectionBox, bounds.Y);
            SelectionBox.Width = bounds.Width;
            SelectionBox.Height = bounds.Height;
            SelectionBox.Visibility = Visibility.Visible;
        }


        private void DeleteSelected()
        {
            if (_selected == null)
                return;

            FrameworkElement element = _selected;

            int index =
                AnnotationCanvas.Children.IndexOf(element);

            ClearSelection();

            if (index < 0)
                return;

            AnnotationCanvas.Children.RemoveAt(index);

            PushHistory(
                new HistoryEntry(
                    () => AnnotationCanvas.Children.Insert(
                        Math.Min(index, AnnotationCanvas.Children.Count),
                        element),
                    () => AnnotationCanvas.Children.Remove(element)));
        }


        // =====================================================
        // LIMITA O MOUSE À IMAGEM
        // =====================================================

        private Point ClampPoint(
            Point point)
        {
            // Limita à parte visível (recorte)
            return new Point(
                Math.Clamp(
                    point.X,
                    _cropRect.X,
                    _cropRect.X + _cropRect.Width
                ),

                Math.Clamp(
                    point.Y,
                    _cropRect.Y,
                    _cropRect.Y + _cropRect.Height
                )
            );
        }


        // =====================================================
        // GERA IMAGEM FINAL
        // =====================================================

        private BitmapSource RenderEditedImage()
        {
            // A caixa de seleção não pode sair na imagem
            ClearSelection();

            EditorSurface.UpdateLayout();


            /*
             * Desenha a EditorSurface através de um VisualBrush
             * com Viewbox absoluto. Assim o resultado:
             *  - respeita o recorte (só a área escolhida);
             *  - ignora zoom e posição da superfície na tela;
             *  - sai sempre em tamanho real (1 pixel = 1 pixel).
             */
            VisualBrush brush =
                new VisualBrush(EditorSurface)
                {
                    ViewboxUnits =
                        BrushMappingMode.Absolute,

                    Viewbox =
                        new Rect(
                            _cropRect.X,
                            _cropRect.Y,
                            _cropRect.Width,
                            _cropRect.Height
                        ),

                    Stretch =
                        Stretch.Fill
                };


            DrawingVisual visual =
                new DrawingVisual();


            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawRectangle(
                    brush,
                    null,
                    new Rect(
                        0,
                        0,
                        _cropRect.Width,
                        _cropRect.Height
                    )
                );
            }


            RenderTargetBitmap bitmap =
                new RenderTargetBitmap(
                    _cropRect.Width,
                    _cropRect.Height,
                    96,
                    96,
                    PixelFormats.Pbgra32
                );


            bitmap.Render(
                visual
            );


            bitmap.Freeze();


            return bitmap;
        }


        // =====================================================
        // IMAGEM PARA O OCR
        // =====================================================
        //
        // O OCR usa a captura original (setas e textos do
        // editor atrapalhariam), mas as áreas ocultadas ou
        // mascaradas são cobertas: o que foi escondido não
        // deve aparecer no texto extraído.

        private BitmapSource RenderImageForOcr()
        {
            List<FrameworkElement> privacyElements =
                AnnotationCanvas.Children
                    .OfType<FrameworkElement>()
                    .Where(
                        element =>
                            Equals(element.Tag, PrivacyElementTag)
                    )
                    .ToList();


            if (privacyElements.Count == 0)
                return CropToVisibleArea(_originalImage);


            int width =
                _originalImage.PixelWidth;

            int height =
                _originalImage.PixelHeight;


            DrawingVisual visual =
                new DrawingVisual();


            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawImage(
                    _originalImage,
                    new Rect(0, 0, width, height)
                );


                foreach (FrameworkElement element in privacyElements)
                {
                    // Posição real (inclui marcações movidas)
                    Rect area =
                        GetAnnotationBounds(element);

                    if (area.IsEmpty)
                        continue;

                    // Cor sólida: até um mosaico poderia gerar
                    // letras soltas no reconhecimento
                    context.DrawRectangle(
                        Brushes.Black,
                        null,
                        area
                    );
                }
            }


            RenderTargetBitmap bitmap =
                new RenderTargetBitmap(
                    width,
                    height,
                    96,
                    96,
                    PixelFormats.Pbgra32
                );

            bitmap.Render(visual);

            bitmap.Freeze();


            return CropToVisibleArea(bitmap);
        }


        private BitmapSource CropToVisibleArea(
            BitmapSource image)
        {
            if (!IsCropped())
                return image;

            CroppedBitmap cropped =
                new CroppedBitmap(
                    image,
                    _cropRect
                );

            cropped.Freeze();

            return cropped;
        }


        // =====================================================
        // OCR / EXTRAIR TEXTO
        // =====================================================

        private async void Ocr_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                CommitActiveText();

                OcrButton.IsEnabled =
                    false;

                OcrButton.Content =
                    "Lendo...";

                ToolInfoText.Text =
                    "OCR: reconhecendo texto da captura...";

                /*
                 * O OCR usa a captura original, sem setas
                 * e textos do editor, mas com as áreas
                 * ocultadas/mascaradas cobertas.
                 */

                BitmapSource ocrImage =
                    RenderImageForOcr();

                string recognizedText =
                    await OcrService.ExtractTextAsync(
                        ocrImage
                    );

                OcrResultWindow resultWindow =
                    new OcrResultWindow(
                        recognizedText,
                        ocrImage
                    )
                    {
                        Owner = this,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        ShowInTaskbar = false
                    };

                resultWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Não foi possível reconhecer o texto da captura.\n\n" +
                    ex.Message,
                    "CapturaTela - OCR",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
            finally
            {
                OcrButton.Content =
                    "Extrair texto";

                OcrButton.IsEnabled =
                    true;

                // Volta a dica da ferramenta atual
                SetTool(
                    _currentTool
                );
            }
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


                if (!ClipboardHelper.SetImage(editedImage, excludeFromHistory: false))
                {
                    ShowToast(
                        "A área de transferência está em uso por outro programa",
                        false
                    );

                    return;
                }


                ShowToast(
                    "Imagem copiada para a área de transferência"
                );

                _dirty = false;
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
            SaveWithDialog();
        }


        /// <summary>Salva pela janela "Salvar como". Retorna se salvou.</summary>
        private bool SaveWithDialog()
        {
            try
            {
                CommitActiveText();


                AppSettings settings =
                    SettingsService.Current;

                string extension =
                    settings.LastSaveFormat == "jpg" ? "jpg" : "png";

                SaveFileDialog dialog =
                    new SaveFileDialog
                    {
                        Title =
                            "Salvar captura",

                        Filter =
                            "Imagem PNG (*.png)|*.png|Imagem JPG (*.jpg)|*.jpg",

                        FilterIndex =
                            extension == "jpg" ? 2 : 1,

                        AddExtension =
                            true,

                        FileName =
                            ImageStore.DefaultFileName(extension)
                    };

                if (
                    !string.IsNullOrWhiteSpace(settings.LastSaveFolder) &&
                    Directory.Exists(settings.LastSaveFolder)
                )
                {
                    dialog.InitialDirectory =
                        settings.LastSaveFolder;
                }


                bool? result =
                    dialog.ShowDialog();


                if (
                    result !=
                    true
                )
                {
                    return false;
                }


                BitmapSource editedImage =
                    RenderEditedImage();


                ImageStore.Save(
                    editedImage,
                    dialog.FileName
                );

                settings.LastSaveFolder =
                    System.IO.Path.GetDirectoryName(dialog.FileName);

                settings.LastSaveFormat =
                    dialog.FilterIndex == 2 ? "jpg" : "png";

                SettingsService.Save();


                ShowToast(
                    "Imagem salva: " +
                    System.IO.Path.GetFileName(
                        dialog.FileName
                    )
                );

                _dirty = false;

                return true;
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

                return false;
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
        // NOVO PRINT
        // =====================================================

        private void NewCapture_Click(
            object sender,
            RoutedEventArgs e)
        {
            /*
             * Usa o mesmo fluxo do atalho Ctrl + Shift + S.
             * A MainWindow agenda a nova captura e fecha
             * este editor; assim que ele fechar, a captura
             * começa sem a janela principal reaparecer.
             */
            if (!ConfirmDiscardChanges())
                return;

            _closeWithoutPrompt = true;

            if (Application.Current is App app)
            {
                app.RequestAreaCapture();
            }
            else
            {
                Close();
            }
        }


        // =====================================================
        // OPÇÕES DE TEXTO
        // =====================================================

        private void TextSizeComboBox_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (sender is ComboBox combo && combo.SelectedIndex >= 0 && combo.SelectedIndex < TextSizes.Length)
            {
                _textSize = TextSizes[combo.SelectedIndex];

                if (_activeTextBox != null)
                    _activeTextBox.FontSize = _textSize;
            }
        }


        private void BoldButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            _textBold = !_textBold;

            UpdateBoldButton();

            if (_activeTextBox != null)
            {
                _activeTextBox.FontWeight =
                    _textBold ? FontWeights.SemiBold : FontWeights.Normal;

                _activeTextBox.Focus();
            }
        }


        private void UpdateBoldButton()
        {
            if (BoldButton == null)
                return;

            BoldButton.Background =
                new SolidColorBrush(
                    _textBold
                        ? Color.FromRgb(91, 95, 239)
                        : Color.FromRgb(26, 29, 36));
        }


        // =====================================================
        // FIXAR NA TELA
        // =====================================================

        private void Pin_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                CommitActiveText();

                PinWindow.Pin(
                    RenderEditedImage()
                );
            }
            catch (Exception ex)
            {
                ShowToast(
                    "Não foi possível fixar: " + ex.Message,
                    false
                );
            }
        }


        // =====================================================
        // MASCARAR DADOS AUTOMATICAMENTE
        // =====================================================

        private async void AutoMask_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();

            object previousContent =
                AutoMaskButton.Content;

            AutoMaskButton.IsEnabled = false;
            AutoMaskButton.Content = "Procurando...";

            ToolInfoText.Text =
                "Mascarar dados: lendo o texto da captura...";

            try
            {
                List<OcrLineInfo> lines =
                    await OcrService.RecognizeWordsAsync(_originalImage);

                Rect visible =
                    new Rect(_cropRect.X, _cropRect.Y, _cropRect.Width, _cropRect.Height);

                List<SensitiveMatch> matches =
                    SensitiveDataDetector.Find(lines)
                        .Where(m => m.Bounds.IntersectsWith(visible))
                        .ToList();

                if (matches.Count == 0)
                {
                    ShowToast(
                        "Nenhum CPF, CNPJ, e-mail, telefone ou cartão encontrado",
                        false
                    );

                    return;
                }

                foreach (SensitiveMatch match in matches)
                {
                    // Uma folga em volta para cobrir o texto inteiro
                    Rect area = match.Bounds;
                    area.Inflate(4, 3);

                    Image mask =
                        CreatePixelatedMask(
                            area.TopLeft,
                            area.BottomRight
                        );

                    AnnotationCanvas.Children.Add(mask);

                    PushAdd(mask);
                }

                _redoStack.Clear();

                ShowToast(
                    $"Mascarado: {SensitiveDataDetector.Summarize(matches)}. Confira e use Desfazer se precisar."
                );
            }
            catch (Exception ex)
            {
                ShowToast(
                    "Não foi possível ler o texto: " + ex.Message,
                    false
                );
            }
            finally
            {
                AutoMaskButton.Content = previousContent;
                AutoMaskButton.IsEnabled = true;

                SetTool(
                    _currentTool
                );
            }
        }


        // =====================================================
        // PASSOS NUMERADOS
        // =====================================================

        private int NextStepNumber()
        {
            // Conta os passos que estão na tela: depois de um
            // "Desfazer", o próximo número volta junto.
            return AnnotationCanvas.Children
                .OfType<FrameworkElement>()
                .Count(
                    element =>
                        Equals(element.Tag, StepElementTag)
                ) + 1;
        }


        private void AddStepMarker(
            Point center)
        {
            int number =
                NextStepNumber();

            Color color =
                GetCurrentColor();

            double diameter =
                24 + _strokeThickness * 2;


            // Texto preto em cores claras, branco nas escuras
            double luminance =
                (0.299 * color.R +
                 0.587 * color.G +
                 0.114 * color.B) / 255.0;

            Brush textBrush =
                luminance > 0.62
                    ? Brushes.Black
                    : Brushes.White;


            Grid marker =
                new Grid
                {
                    Width =
                        diameter,

                    Height =
                        diameter,

                    Tag =
                        StepElementTag,

                    IsHitTestVisible =
                        false
                };


            marker.Children.Add(
                new Ellipse
                {
                    Fill =
                        new SolidColorBrush(color),

                    Stroke =
                        Brushes.White,

                    StrokeThickness =
                        Math.Max(1.5, diameter / 14)
                }
            );


            marker.Children.Add(
                new TextBlock
                {
                    Text =
                        number.ToString(),

                    Foreground =
                        textBrush,

                    FontWeight =
                        FontWeights.Bold,

                    FontSize =
                        diameter * (number >= 10 ? 0.42 : 0.52),

                    HorizontalAlignment =
                        HorizontalAlignment.Center,

                    VerticalAlignment =
                        VerticalAlignment.Center
                }
            );


            Canvas.SetLeft(
                marker,
                center.X - diameter / 2
            );

            Canvas.SetTop(
                marker,
                center.Y - diameter / 2
            );


            AnnotationCanvas.Children.Add(
                marker
            );

            PushAdd(marker);


            ToolInfoText.Text =
                $"Passos: clique para inserir o número {number + 1}";
        }


        private static Color WithAlpha(
            Color color,
            byte alpha)
        {
            return Color.FromArgb(
                alpha,
                color.R,
                color.G,
                color.B
            );
        }


        // =====================================================
        // RECORTE
        // =====================================================

        private bool IsCropped()
        {
            return
                _cropRect.X != 0 ||
                _cropRect.Y != 0 ||
                _cropRect.Width != _originalImage.PixelWidth ||
                _cropRect.Height != _originalImage.PixelHeight;
        }


        private void ApplyCropFromPoints(
            Point start,
            Point end)
        {
            int x0 =
                (int)Math.Round(Math.Min(start.X, end.X));

            int y0 =
                (int)Math.Round(Math.Min(start.Y, end.Y));

            int x1 =
                (int)Math.Round(Math.Max(start.X, end.X));

            int y1 =
                (int)Math.Round(Math.Max(start.Y, end.Y));


            // Já foi limitado ao recorte atual pelo ClampPoint
            if (
                x1 - x0 < 5 ||
                y1 - y0 < 5
            )
            {
                ShowToast(
                    "Área muito pequena para recortar",
                    false
                );

                return;
            }


            Int32Rect previousCrop =
                _cropRect;

            ApplyCrop(
                new Int32Rect(
                    x0,
                    y0,
                    x1 - x0,
                    y1 - y0
                )
            );

            PushCropHistory(previousCrop, _cropRect);


            SetTool(
                _toolBeforeCrop
            );


            ShowToast(
                $"Recortado para {x1 - x0} × {y1 - y0} pixels"
            );
        }


        private void ApplyCrop(
            Int32Rect crop)
        {
            _cropRect =
                crop;


            CropViewport.Width =
                crop.Width;

            CropViewport.Height =
                crop.Height;


            // Desloca a superfície para a área recortada
            // ficar no canto superior esquerdo da janela
            Canvas.SetLeft(
                EditorSurface,
                -crop.X
            );

            Canvas.SetTop(
                EditorSurface,
                -crop.Y
            );


            ResetCropButton.Visibility =
                IsCropped()
                    ? Visibility.Visible
                    : Visibility.Collapsed;


            UpdateImageInfo();
        }


        private void PushCropHistory(
            Int32Rect before,
            Int32Rect after)
        {
            if (before.Equals(after))
                return;

            PushHistory(
                new HistoryEntry(
                    () => ApplyCrop(before),
                    () => ApplyCrop(after)));
        }


        private void CancelCropDrag()
        {
            if (
                _isDrawing &&
                _activeElement != null
            )
            {
                AnnotationCanvas.Children.Remove(
                    _activeElement
                );
            }

            _isDrawing =
                false;

            _activeElement =
                null;

            AnnotationCanvas.ReleaseMouseCapture();
        }


        private void ResetCrop_Click(
            object sender,
            RoutedEventArgs e)
        {
            CommitActiveText();

            Int32Rect previousCrop =
                _cropRect;

            ApplyCrop(
                new Int32Rect(
                    0,
                    0,
                    _originalImage.PixelWidth,
                    _originalImage.PixelHeight
                )
            );

            PushCropHistory(previousCrop, _cropRect);

            ShowToast(
                "Recorte desfeito"
            );
        }


        private void UpdateImageInfo()
        {
            ImageInfoText.Text =
                IsCropped()
                    ? $"{_cropRect.Width} × {_cropRect.Height} pixels " +
                      $"(recortado de {_originalImage.PixelWidth} × {_originalImage.PixelHeight})"
                    : $"{_originalImage.PixelWidth} × {_originalImage.PixelHeight} pixels";
        }


        // =====================================================
        // ZOOM
        // =====================================================

        private void SetZoom(
            double zoom)
        {
            _zoom =
                Math.Clamp(
                    zoom,
                    ZoomSteps[0],
                    ZoomSteps[^1]
                );

            // 100% = 1 pixel da imagem por pixel físico da tela,
            // inclusive em monitores com escala (125%, 150%...)
            double dpiScale =
                DpiScale;

            ZoomTransform.ScaleX =
                _zoom / dpiScale;

            ZoomTransform.ScaleY =
                _zoom / dpiScale;

            ZoomResetButton.Content =
                $"{Math.Round(_zoom * 100)}%";
        }


        private void ZoomIn_Click(
            object sender,
            RoutedEventArgs e)
        {
            SetZoom(
                ZoomSteps.FirstOrDefault(
                    step => step > _zoom + 0.001,
                    ZoomSteps[^1]
                )
            );
        }


        private void ZoomOut_Click(
            object sender,
            RoutedEventArgs e)
        {
            SetZoom(
                ZoomSteps.LastOrDefault(
                    step => step < _zoom - 0.001,
                    ZoomSteps[0]
                )
            );
        }


        private void ZoomReset_Click(
            object sender,
            RoutedEventArgs e)
        {
            SetZoom(1.0);
        }


        private void ZoomFit_Click(
            object sender,
            RoutedEventArgs e)
        {
            SetZoom(
                CalculateFitZoom()
            );
        }


        private void FitZoomIfLarger()
        {
            double fit =
                CalculateFitZoom();

            SetZoom(
                Math.Min(1.0, fit)
            );
        }


        private double CalculateFitZoom()
        {
            // Margem (30) + moldura (10 de padding + 1 de borda)
            const double chrome =
                (30 + 11) * 2;

            double availableWidth =
                ImageScrollViewer.ViewportWidth - chrome;

            double availableHeight =
                ImageScrollViewer.ViewportHeight - chrome;

            if (
                availableWidth <= 0 ||
                availableHeight <= 0
            )
            {
                return 1.0;
            }

            return Math.Min(
                availableWidth * DpiScale / _cropRect.Width,
                availableHeight * DpiScale / _cropRect.Height
            );
        }


        private double DpiScale
        {
            get
            {
                double scale =
                    VisualTreeHelper.GetDpi(this).DpiScaleX;

                return scale > 0 ? scale : 1.0;
            }
        }


        private void ImageScrollViewer_PreviewMouseWheel(
            object sender,
            MouseWheelEventArgs e)
        {
            // Ctrl + roda = zoom; sem Ctrl, rolagem normal
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;

            if (e.Delta > 0)
                ZoomIn_Click(sender, e);
            else
                ZoomOut_Click(sender, e);

            e.Handled =
                true;
        }


        // =====================================================
        // AVISO DISCRETO (TOAST)
        // =====================================================

        private void ShowToast(
            string message,
            bool success = true)
        {
            ToastText.Text =
                message;

            ToastIcon.Text =
                success ? "✓" : "!";

            ToastIcon.Foreground =
                new SolidColorBrush(
                    success
                        ? Color.FromRgb(74, 222, 128)
                        : Color.FromRgb(251, 191, 36)
                );

            ToastBorder.Visibility =
                Visibility.Visible;

            ToastBorder.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(
                    1,
                    TimeSpan.FromMilliseconds(140)
                )
            );

            // Reinicia a contagem se já estava visível
            _toastTimer.Stop();
            _toastTimer.Start();
        }


        private void HideToast()
        {
            DoubleAnimation fadeOut =
                new DoubleAnimation(
                    0,
                    TimeSpan.FromMilliseconds(300)
                );

            fadeOut.Completed +=
                (_, _) =>
                {
                    // Só esconde se nenhum aviso novo começou
                    if (!_toastTimer.IsEnabled)
                    {
                        ToastBorder.Visibility =
                            Visibility.Collapsed;
                    }
                };

            ToastBorder.BeginAnimation(
                OpacityProperty,
                fadeOut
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