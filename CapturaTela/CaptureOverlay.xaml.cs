using CapturaTela.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CapturaTela
{
    /*
     * Tela de seleção de área.
     *
     * - Passe o mouse: a janela (ou o monitor) sob o cursor fica
     *   destacada; um clique captura só ela.
     * - Arraste: desenha uma área livre.
     * - Depois de soltar, a área pode ser ajustada pelas alças,
     *   movida (arrastando por dentro) ou pelas setas do teclado.
     *   Enter, duplo clique ou "Capturar" confirmam.
     * - A lupa mostra os pixels sob o cursor, a posição e a cor.
     *
     * Coordenadas: o canvas trabalha em DIPs da janela; a imagem e o
     * resultado são em pixels físicos. A janela é posicionada direto
     * em pixels físicos (SetWindowPos), o que mantém tudo alinhado
     * mesmo com monitores em escalas diferentes.
     */
    /// <summary>O que fazer com a área escolhida.</summary>
    public enum OverlayAction
    {
        // Fluxo normal: editor (ou ações rápidas)
        Capture,
        Copy,
        Save,
        Text,
        Pin
    }


    public partial class CaptureOverlay : Window
    {
        private enum Mode
        {
            Hover,
            Drawing,
            Adjusting,
            Moving,
            Resizing
        }

        [Flags]
        private enum Edge
        {
            None = 0,
            Left = 1,
            Top = 2,
            Right = 4,
            Bottom = 8
        }


        private const int MagnifierCells = 15;

        private const double HandleSize = 9;

        private const double DragThreshold = 3;


        private readonly BitmapSource _desktop;

        private readonly Int32Rect _bounds;

        private readonly List<CaptureTarget> _targets;

        private readonly bool _confirmOnRelease;

        private readonly string _baseInstruction;

        private byte[] _pixels;

        private readonly int _stride;

        private readonly WriteableBitmap _magnifierBitmap;

        private readonly byte[] _magnifierBuffer =
            new byte[MagnifierCells * MagnifierCells * 4];

        private readonly Dictionary<Edge, Rectangle> _handles = new();


        private Mode _mode = Mode.Hover;

        private Rect _selection = Rect.Empty;

        private Point _dragStart;

        private Rect _selectionAtDragStart;

        private Edge _activeEdges;

        private bool _dragged;

        private CaptureTarget? _hovered;


        /// <summary>Imagem da área escolhida (pixels físicos).</summary>
        public BitmapSource? SelectedImage { get; private set; }

        /// <summary>Área escolhida, em coordenadas absolutas da tela.</summary>
        public Int32Rect SelectedArea { get; private set; }

        /// <summary>Ação escolhida na barra da seleção.</summary>
        public OverlayAction SelectedAction { get; private set; } = OverlayAction.Capture;

        private bool _showMagnifier =
            SettingsService.Current.ShowMagnifier;


        public CaptureOverlay(
            BitmapSource desktop,
            Int32Rect desktopBounds,
            List<CaptureTarget>? targets = null,
            bool confirmOnRelease = false,
            string? instruction = null)
        {
            InitializeComponent();

            _desktop = desktop;
            _bounds = desktopBounds;
            _targets = targets ?? new List<CaptureTarget>();
            _confirmOnRelease = confirmOnRelease;

            _baseInstruction =
                instruction ??
                "Arraste para selecionar   •   clique para capturar a janela   •   L esconde a lupa   •   Esc cancela";

            DesktopImage.Source =
                _desktop;

            // Pixels para a lupa
            BitmapSource bgra =
                _desktop.Format == PixelFormats.Bgra32
                    ? _desktop
                    : new FormatConvertedBitmap(_desktop, PixelFormats.Bgra32, null, 0);

            _stride = bgra.PixelWidth * 4;
            _pixels = new byte[_stride * bgra.PixelHeight];
            bgra.CopyPixels(_pixels, _stride, 0);

            _magnifierBitmap =
                new WriteableBitmap(MagnifierCells, MagnifierCells, 96, 96, PixelFormats.Bgra32, null);

            MagnifierImage.Source =
                _magnifierBitmap;

            CreateHandles();

            InstructionText.Text =
                _baseInstruction;

            Closed += (_, _) => ReleaseMemory();
        }


        /// <summary>
        /// Solta a imagem da tela e a cópia dos pixels da lupa (dezenas
        /// de MB com vários monitores) assim que a seleção fecha.
        /// </summary>
        private void ReleaseMemory()
        {
            _pixels = Array.Empty<byte>();

            DesktopImage.Source = null;
            MagnifierImage.Source = null;

            _targets.Clear();
            _hovered = null;
        }


        // =====================================================
        // POSICIONAMENTO EM PIXELS FÍSICOS
        // =====================================================

        private void Window_SourceInitialized(
            object? sender,
            EventArgs e)
        {
            HwndSource? source =
                HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);

            source?.AddHook(WndProc);

            PlaceOverVirtualScreen();
        }


        private void Window_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            PlaceOverVirtualScreen();

            UpdateLayout();

            Activate();
            Focus();

            UpdateDims(Rect.Empty);

            PositionInstruction();

            // Destaca o que está sob o cursor desde o início
            Point position =
                Mouse.GetPosition(OverlayCanvas);

            UpdateHover(ClampPoint(position));
            UpdateMagnifier(ClampPoint(position));
        }


        private void PlaceOverVirtualScreen()
        {
            IntPtr handle =
                new WindowInteropHelper(this).Handle;

            if (handle == IntPtr.Zero)
                return;

            SetWindowPos(
                handle,
                HwndTopmost,
                _bounds.X,
                _bounds.Y,
                _bounds.Width,
                _bounds.Height,
                SwpNoActivate
            );
        }


        private IntPtr WndProc(
            IntPtr hwnd,
            int msg,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            // A janela cobre monitores com escalas diferentes: impede
            // o WPF de redimensioná-la quando o DPI "muda"
            if (msg == WmDpiChanged)
                handled = true;

            return IntPtr.Zero;
        }


        // Escala DIP do canvas -> pixel físico
        private double ScaleX =>
            OverlayCanvas.ActualWidth > 0
                ? _desktop.PixelWidth / OverlayCanvas.ActualWidth
                : 1;

        private double ScaleY =>
            OverlayCanvas.ActualHeight > 0
                ? _desktop.PixelHeight / OverlayCanvas.ActualHeight
                : 1;


        private Rect ToCanvas(
            Int32Rect area)
        {
            double left = Math.Max(area.X, _bounds.X);
            double top = Math.Max(area.Y, _bounds.Y);
            double right = Math.Min(area.X + area.Width, _bounds.X + _bounds.Width);
            double bottom = Math.Min(area.Y + area.Height, _bounds.Y + _bounds.Height);

            if (right <= left || bottom <= top)
                return Rect.Empty;

            return new Rect(
                (left - _bounds.X) / ScaleX,
                (top - _bounds.Y) / ScaleY,
                (right - left) / ScaleX,
                (bottom - top) / ScaleY
            );
        }


        private Int32Rect ToPixels(
            Rect selection)
        {
            int x = (int)Math.Round(selection.X * ScaleX);
            int y = (int)Math.Round(selection.Y * ScaleY);
            int right = (int)Math.Round(selection.Right * ScaleX);
            int bottom = (int)Math.Round(selection.Bottom * ScaleY);

            x = Math.Clamp(x, 0, _desktop.PixelWidth - 1);
            y = Math.Clamp(y, 0, _desktop.PixelHeight - 1);
            right = Math.Clamp(right, x + 1, _desktop.PixelWidth);
            bottom = Math.Clamp(bottom, y + 1, _desktop.PixelHeight);

            return new Int32Rect(x, y, right - x, bottom - y);
        }


        // =====================================================
        // MOUSE
        // =====================================================

        private void Window_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            Point point =
                ClampPoint(e.GetPosition(OverlayCanvas));

            bool hasSelection =
                !_selection.IsEmpty;

            // Duplo clique dentro da seleção confirma
            if (
                e.ClickCount == 2 &&
                hasSelection &&
                _selection.Contains(point)
            )
            {
                Confirm();
                return;
            }

            _dragStart = point;
            _selectionAtDragStart = _selection;
            _dragged = false;

            if (hasSelection)
            {
                Edge edges =
                    HitTestHandles(point);

                if (edges != Edge.None)
                {
                    _mode = Mode.Resizing;
                    _activeEdges = edges;
                }
                else if (_selection.Contains(point))
                {
                    _mode = Mode.Moving;
                }
                else
                {
                    // Fora da seleção: começa outra
                    _mode = Mode.Drawing;
                }
            }
            else
            {
                _mode = Mode.Drawing;
            }

            SelectionToolbar.Visibility =
                Visibility.Collapsed;

            CaptureMouse();
        }


        private void Window_MouseMove(
            object sender,
            MouseEventArgs e)
        {
            Point point =
                ClampPoint(e.GetPosition(OverlayCanvas));

            switch (_mode)
            {
                case Mode.Hover:

                    UpdateHover(point);
                    break;


                case Mode.Drawing:

                    if (!_dragged && (point - _dragStart).Length >= DragThreshold)
                    {
                        _dragged = true;
                        HideHover();
                    }

                    if (_dragged)
                    {
                        _selection =
                            new Rect(_dragStart, point);

                        UpdateSelectionVisuals();
                    }

                    break;


                case Mode.Moving:

                    MoveSelection(point - _dragStart);
                    break;


                case Mode.Resizing:

                    ResizeSelection(point);
                    break;


                case Mode.Adjusting:

                    UpdateCursor(point);
                    break;
            }

            if (_mode == Mode.Moving)
                Magnifier.Visibility = Visibility.Collapsed;
            else
                UpdateMagnifier(point);
        }


        private void Window_MouseLeftButtonUp(
            object sender,
            MouseButtonEventArgs e)
        {
            if (_mode is Mode.Hover or Mode.Adjusting)
                return;

            ReleaseMouseCapture();

            if (_mode == Mode.Drawing && !_dragged)
            {
                // Clique sem arrastar: janela/monitor sob o cursor
                _selection =
                    _hovered != null
                        ? ToCanvas(_hovered.Bounds)
                        : _selectionAtDragStart;
            }

            HideHover();

            if (_selection.IsEmpty || _selection.Width < 4 || _selection.Height < 4)
            {
                ResetSelection();
                return;
            }

            if (_confirmOnRelease)
            {
                Confirm();
                return;
            }

            _mode = Mode.Adjusting;

            UpdateSelectionVisuals();

            InstructionText.Text =
                "Ajuste pelas alças ou setas   •   Enter ou duplo clique para capturar   •   Esc cancela";
        }


        private void Window_MouseRightButtonUp(
            object sender,
            MouseButtonEventArgs e)
        {
            // Botão direito: desfaz a seleção; sem seleção, cancela
            if (!_selection.IsEmpty)
                ResetSelection();
            else
                Cancel();
        }


        // =====================================================
        // TECLADO
        // =====================================================

        private void Window_KeyDown(
            object sender,
            KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    Cancel();
                    e.Handled = true;
                    return;

                case Key.L:
                    // Liga/desliga a lupa (fica lembrado)
                    _showMagnifier = !_showMagnifier;
                    SettingsService.Current.ShowMagnifier = _showMagnifier;
                    SettingsService.Save();

                    if (_showMagnifier)
                        UpdateMagnifier(ClampPoint(Mouse.GetPosition(OverlayCanvas)));
                    else
                        Magnifier.Visibility = Visibility.Collapsed;

                    e.Handled = true;
                    return;

                case Key.Enter:
                    if (!_selection.IsEmpty)
                        Confirm();
                    e.Handled = true;
                    return;
            }

            if (_selection.IsEmpty || _mode != Mode.Adjusting)
                return;

            // Atalhos das ações da barra
            if (Keyboard.Modifiers == ModifierKeys.None)
            {
                OverlayAction? action =
                    e.Key switch
                    {
                        Key.C => OverlayAction.Copy,
                        Key.S => OverlayAction.Save,
                        Key.T => OverlayAction.Text,
                        Key.F => OverlayAction.Pin,
                        _ => null
                    };

                if (action is OverlayAction chosen)
                {
                    Confirm(chosen);
                    e.Handled = true;
                    return;
                }
            }

            // Setas: move 1 pixel; Shift + setas: redimensiona
            double dx = 1 / ScaleX;
            double dy = 1 / ScaleY;

            Vector delta =
                e.Key switch
                {
                    Key.Left => new Vector(-dx, 0),
                    Key.Right => new Vector(dx, 0),
                    Key.Up => new Vector(0, -dy),
                    Key.Down => new Vector(0, dy),
                    _ => new Vector(0, 0)
                };

            if (delta.Length == 0)
                return;

            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                Rect resized =
                    new Rect(
                        _selection.X,
                        _selection.Y,
                        Math.Max(4, _selection.Width + delta.X),
                        Math.Max(4, _selection.Height + delta.Y));

                _selection =
                    ClampRect(resized);
            }
            else
            {
                _selectionAtDragStart = _selection;
                MoveSelection(delta);
            }

            UpdateSelectionVisuals();

            e.Handled = true;
        }


        // =====================================================
        // BOTÕES
        // =====================================================

        private void ConfirmButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            Confirm();
        }


        private void ActionButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (
                sender is Button button &&
                Enum.TryParse(button.Tag?.ToString(), out OverlayAction action)
            )
            {
                Confirm(action);
            }
        }


        private void CancelButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            Cancel();
        }


        private void Confirm(
            OverlayAction action = OverlayAction.Capture)
        {
            if (_selection.IsEmpty)
                return;

            SelectedAction = action;

            try
            {
                Int32Rect pixels =
                    ToPixels(_selection);

                CroppedBitmap cropped =
                    new CroppedBitmap(_desktop, pixels);

                cropped.Freeze();

                SelectedImage = cropped;

                SelectedArea =
                    new Int32Rect(
                        pixels.X + _bounds.X,
                        pixels.Y + _bounds.Y,
                        pixels.Width,
                        pixels.Height);

                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Não foi possível recortar a área selecionada.\n\n" + ex.Message,
                    "CapturaTela",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                ResetSelection();
            }
        }


        private void Cancel()
        {
            DialogResult = false;
        }


        // =====================================================
        // SELEÇÃO
        // =====================================================

        private void MoveSelection(
            Vector offset)
        {
            Rect moved =
                _selectionAtDragStart;

            moved.Offset(offset);

            // Mantém dentro da tela sem mudar o tamanho
            double x = Math.Clamp(moved.X, 0, Math.Max(0, OverlayCanvas.ActualWidth - moved.Width));
            double y = Math.Clamp(moved.Y, 0, Math.Max(0, OverlayCanvas.ActualHeight - moved.Height));

            _selection =
                new Rect(x, y, moved.Width, moved.Height);

            UpdateSelectionVisuals();
        }


        private void ResizeSelection(
            Point point)
        {
            double left = _selectionAtDragStart.Left;
            double top = _selectionAtDragStart.Top;
            double right = _selectionAtDragStart.Right;
            double bottom = _selectionAtDragStart.Bottom;

            if (_activeEdges.HasFlag(Edge.Left)) left = point.X;
            if (_activeEdges.HasFlag(Edge.Right)) right = point.X;
            if (_activeEdges.HasFlag(Edge.Top)) top = point.Y;
            if (_activeEdges.HasFlag(Edge.Bottom)) bottom = point.Y;

            // Rect normaliza se as bordas se cruzarem
            _selection =
                new Rect(new Point(left, top), new Point(right, bottom));

            UpdateSelectionVisuals();
        }


        private void ResetSelection()
        {
            ReleaseMouseCapture();

            _mode = Mode.Hover;
            _selection = Rect.Empty;

            SelectionRectangle.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            SelectionToolbar.Visibility = Visibility.Collapsed;

            foreach (Rectangle handle in _handles.Values)
                handle.Visibility = Visibility.Collapsed;

            InstructionText.Text = _baseInstruction;

            Cursor = Cursors.Cross;

            UpdateDims(Rect.Empty);

            UpdateHover(ClampPoint(Mouse.GetPosition(OverlayCanvas)));
        }


        private void UpdateSelectionVisuals()
        {
            if (_selection.IsEmpty)
                return;

            Rect r = _selection;

            Canvas.SetLeft(SelectionRectangle, r.X);
            Canvas.SetTop(SelectionRectangle, r.Y);
            SelectionRectangle.Width = r.Width;
            SelectionRectangle.Height = r.Height;
            SelectionRectangle.Visibility = Visibility.Visible;

            UpdateDims(r);

            // Tamanho em pixels reais
            Int32Rect pixels =
                ToPixels(r);

            SizeText.Text =
                $"{pixels.Width} × {pixels.Height}";

            SizeBadge.Visibility = Visibility.Visible;
            SizeBadge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            double badgeY =
                r.Y - SizeBadge.DesiredSize.Height - 6;

            if (badgeY < 4)
                badgeY = r.Y + 6;

            Canvas.SetLeft(SizeBadge, Math.Clamp(r.X, 4, Math.Max(4, OverlayCanvas.ActualWidth - SizeBadge.DesiredSize.Width - 4)));
            Canvas.SetTop(SizeBadge, badgeY);

            // Alças (só ao ajustar)
            bool showHandles =
                _mode != Mode.Drawing;

            foreach (var (edge, handle) in _handles)
            {
                handle.Visibility =
                    showHandles ? Visibility.Visible : Visibility.Collapsed;

                Point center =
                    HandleCenter(edge, r);

                Canvas.SetLeft(handle, center.X - HandleSize / 2);
                Canvas.SetTop(handle, center.Y - HandleSize / 2);
            }

            // Barra de ações abaixo da seleção (ou acima, ou dentro)
            if (_mode == Mode.Adjusting)
            {
                SelectionToolbar.Visibility = Visibility.Visible;
                SelectionToolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

                Size size = SelectionToolbar.DesiredSize;

                double x = Math.Clamp(r.Right - size.Width, 4, Math.Max(4, OverlayCanvas.ActualWidth - size.Width - 4));
                double y = r.Bottom + 8;

                if (y + size.Height > OverlayCanvas.ActualHeight - 4)
                    y = r.Top - size.Height - 8;

                if (y < 4)
                    y = r.Bottom - size.Height - 8;

                Canvas.SetLeft(SelectionToolbar, x);
                Canvas.SetTop(SelectionToolbar, y);
            }
            else
            {
                SelectionToolbar.Visibility = Visibility.Collapsed;
            }
        }


        // =====================================================
        // ALÇAS
        // =====================================================

        private void CreateHandles()
        {
            Edge[] edges =
            {
                Edge.Left | Edge.Top, Edge.Top, Edge.Right | Edge.Top,
                Edge.Left, Edge.Right,
                Edge.Left | Edge.Bottom, Edge.Bottom, Edge.Right | Edge.Bottom
            };

            foreach (Edge edge in edges)
            {
                Rectangle handle =
                    new Rectangle
                    {
                        Width = HandleSize,
                        Height = HandleSize,
                        Fill = Brushes.White,
                        Stroke = new SolidColorBrush(Color.FromRgb(91, 95, 239)),
                        StrokeThickness = 1.5,
                        Visibility = Visibility.Collapsed,
                        IsHitTestVisible = false
                    };

                // Antes da barra de ações e da lupa
                OverlayCanvas.Children.Insert(
                    OverlayCanvas.Children.IndexOf(SizeBadge),
                    handle);

                _handles[edge] = handle;
            }
        }


        private static Point HandleCenter(
            Edge edge,
            Rect r)
        {
            double x =
                edge.HasFlag(Edge.Left) ? r.Left :
                edge.HasFlag(Edge.Right) ? r.Right :
                r.Left + r.Width / 2;

            double y =
                edge.HasFlag(Edge.Top) ? r.Top :
                edge.HasFlag(Edge.Bottom) ? r.Bottom :
                r.Top + r.Height / 2;

            return new Point(x, y);
        }


        private Edge HitTestHandles(
            Point point)
        {
            const double tolerance = 7;

            foreach (Edge edge in _handles.Keys)
            {
                Point center =
                    HandleCenter(edge, _selection);

                if (
                    Math.Abs(point.X - center.X) <= tolerance &&
                    Math.Abs(point.Y - center.Y) <= tolerance
                )
                {
                    return edge;
                }
            }

            // Bordas (entre as alças)
            Edge result = Edge.None;

            bool insideY = point.Y >= _selection.Top - tolerance && point.Y <= _selection.Bottom + tolerance;
            bool insideX = point.X >= _selection.Left - tolerance && point.X <= _selection.Right + tolerance;

            if (insideY && Math.Abs(point.X - _selection.Left) <= 4) result |= Edge.Left;
            if (insideY && Math.Abs(point.X - _selection.Right) <= 4) result |= Edge.Right;
            if (insideX && Math.Abs(point.Y - _selection.Top) <= 4) result |= Edge.Top;
            if (insideX && Math.Abs(point.Y - _selection.Bottom) <= 4) result |= Edge.Bottom;

            return result;
        }


        private void UpdateCursor(
            Point point)
        {
            Edge edges =
                HitTestHandles(point);

            Cursor =
                edges switch
                {
                    Edge.Left | Edge.Top or Edge.Right | Edge.Bottom => Cursors.SizeNWSE,
                    Edge.Right | Edge.Top or Edge.Left | Edge.Bottom => Cursors.SizeNESW,
                    Edge.Left or Edge.Right => Cursors.SizeWE,
                    Edge.Top or Edge.Bottom => Cursors.SizeNS,
                    _ when _selection.Contains(point) => Cursors.SizeAll,
                    _ => Cursors.Cross
                };
        }


        // =====================================================
        // JANELA SOB O CURSOR
        // =====================================================

        private void UpdateHover(
            Point point)
        {
            if (_confirmOnRelease && _targets.Count == 0)
                return;

            double physicalX = _bounds.X + point.X * ScaleX;
            double physicalY = _bounds.Y + point.Y * ScaleY;

            CaptureTarget? target =
                _targets.FirstOrDefault(
                    t =>
                        physicalX >= t.Bounds.X &&
                        physicalX < t.Bounds.X + t.Bounds.Width &&
                        physicalY >= t.Bounds.Y &&
                        physicalY < t.Bounds.Y + t.Bounds.Height);

            if (target == null)
            {
                HideHover();
                UpdateDims(Rect.Empty);
                return;
            }

            if (ReferenceEquals(target, _hovered))
                return;

            _hovered = target;

            Rect rect =
                ToCanvas(target.Bounds);

            if (rect.IsEmpty)
            {
                HideHover();
                return;
            }

            Canvas.SetLeft(HoverRectangle, rect.X);
            Canvas.SetTop(HoverRectangle, rect.Y);
            HoverRectangle.Width = rect.Width;
            HoverRectangle.Height = rect.Height;
            HoverRectangle.Visibility = Visibility.Visible;

            UpdateDims(rect);

            string name =
                target.IsMonitor
                    ? "Monitor"
                    : string.IsNullOrWhiteSpace(target.Title) ? "Janela" : target.Title;

            HoverLabelText.Text =
                $"{name}  •  {target.Bounds.Width} × {target.Bounds.Height}";

            HoverLabel.Visibility = Visibility.Visible;

            HoverLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            Canvas.SetLeft(HoverLabel, Math.Clamp(rect.X + 8, 4, Math.Max(4, OverlayCanvas.ActualWidth - HoverLabel.DesiredSize.Width - 4)));
            Canvas.SetTop(HoverLabel, Math.Max(4, rect.Y + 8));
        }


        private void HideHover()
        {
            _hovered = null;

            HoverRectangle.Visibility = Visibility.Collapsed;
            HoverLabel.Visibility = Visibility.Collapsed;
        }


        // =====================================================
        // ESCURECIMENTO
        // =====================================================

        private void UpdateDims(
            Rect r)
        {
            double width = OverlayCanvas.ActualWidth;
            double height = OverlayCanvas.ActualHeight;

            if (r.IsEmpty)
            {
                SetRectangle(DimTop, 0, 0, width, height);
                SetRectangle(DimLeft, 0, 0, 0, 0);
                SetRectangle(DimRight, 0, 0, 0, 0);
                SetRectangle(DimBottom, 0, 0, 0, 0);
                return;
            }

            SetRectangle(DimTop, 0, 0, width, r.Top);
            SetRectangle(DimLeft, 0, r.Top, r.Left, r.Height);
            SetRectangle(DimRight, r.Right, r.Top, width - r.Right, r.Height);
            SetRectangle(DimBottom, 0, r.Bottom, width, height - r.Bottom);
        }


        private static void SetRectangle(
            Rectangle rectangle,
            double left,
            double top,
            double width,
            double height)
        {
            Canvas.SetLeft(rectangle, left);
            Canvas.SetTop(rectangle, top);

            rectangle.Width = Math.Max(0, width);
            rectangle.Height = Math.Max(0, height);
        }


        // =====================================================
        // LUPA
        // =====================================================

        private void UpdateMagnifier(
            Point point)
        {
            if (_pixels.Length == 0)
                return;

            if (!_showMagnifier)
            {
                Magnifier.Visibility = Visibility.Collapsed;
                return;
            }

            int centerX = (int)Math.Floor(point.X * ScaleX);
            int centerY = (int)Math.Floor(point.Y * ScaleY);

            int half = MagnifierCells / 2;

            for (int row = 0; row < MagnifierCells; row++)
            {
                for (int column = 0; column < MagnifierCells; column++)
                {
                    int x = centerX - half + column;
                    int y = centerY - half + row;

                    int target = (row * MagnifierCells + column) * 4;

                    if (x < 0 || y < 0 || x >= _desktop.PixelWidth || y >= _desktop.PixelHeight)
                    {
                        _magnifierBuffer[target] = 20;
                        _magnifierBuffer[target + 1] = 20;
                        _magnifierBuffer[target + 2] = 20;
                        _magnifierBuffer[target + 3] = 255;
                        continue;
                    }

                    int source = y * _stride + x * 4;

                    _magnifierBuffer[target] = _pixels[source];
                    _magnifierBuffer[target + 1] = _pixels[source + 1];
                    _magnifierBuffer[target + 2] = _pixels[source + 2];
                    _magnifierBuffer[target + 3] = 255;
                }
            }

            _magnifierBitmap.WritePixels(
                new Int32Rect(0, 0, MagnifierCells, MagnifierCells),
                _magnifierBuffer,
                MagnifierCells * 4,
                0);

            // Posição absoluta na tela e cor do pixel central
            MagnifierPositionText.Text =
                $"X {centerX + _bounds.X}   Y {centerY + _bounds.Y}";

            int centerIndex = (half * MagnifierCells + half) * 4;

            Color color =
                Color.FromRgb(
                    _magnifierBuffer[centerIndex + 2],
                    _magnifierBuffer[centerIndex + 1],
                    _magnifierBuffer[centerIndex]);

            MagnifierSwatch.Background = new SolidColorBrush(color);
            MagnifierColorText.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";

            Magnifier.Visibility = Visibility.Visible;

            Magnifier.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            Size size = Magnifier.DesiredSize;

            double left = point.X + 22;
            double top = point.Y + 22;

            if (left + size.Width > OverlayCanvas.ActualWidth - 4)
                left = point.X - size.Width - 22;

            if (top + size.Height > OverlayCanvas.ActualHeight - 4)
                top = point.Y - size.Height - 22;

            Canvas.SetLeft(Magnifier, Math.Max(4, left));
            Canvas.SetTop(Magnifier, Math.Max(4, top));
        }


        // =====================================================
        // AUXILIARES
        // =====================================================

        private void PositionInstruction()
        {
            // No topo do monitor onde está o cursor
            GetCursorPos(out POINT cursor);

            CaptureTarget? monitor =
                _targets.FirstOrDefault(
                    t =>
                        t.IsMonitor &&
                        cursor.X >= t.Bounds.X && cursor.X < t.Bounds.X + t.Bounds.Width &&
                        cursor.Y >= t.Bounds.Y && cursor.Y < t.Bounds.Y + t.Bounds.Height);

            if (monitor == null)
                return;

            Rect area =
                ToCanvas(monitor.Bounds);

            InstructionBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            InstructionBorder.HorizontalAlignment =
                HorizontalAlignment.Left;

            InstructionBorder.Margin =
                new Thickness(
                    Math.Max(0, area.X + (area.Width - InstructionBorder.DesiredSize.Width) / 2),
                    area.Y + 25,
                    0,
                    0);
        }


        private Point ClampPoint(
            Point point)
        {
            return new Point(
                Math.Clamp(point.X, 0, Math.Max(0, OverlayCanvas.ActualWidth)),
                Math.Clamp(point.Y, 0, Math.Max(0, OverlayCanvas.ActualHeight)));
        }


        private Rect ClampRect(
            Rect rect)
        {
            double x = Math.Clamp(rect.X, 0, OverlayCanvas.ActualWidth);
            double y = Math.Clamp(rect.Y, 0, OverlayCanvas.ActualHeight);
            double right = Math.Clamp(rect.Right, x, OverlayCanvas.ActualWidth);
            double bottom = Math.Clamp(rect.Bottom, y, OverlayCanvas.ActualHeight);

            return new Rect(new Point(x, y), new Point(right, bottom));
        }


        // =====================================================
        // WINDOWS API
        // =====================================================

        private const int WmDpiChanged = 0x02E0;

        private static readonly IntPtr HwndTopmost = new(-1);

        private const uint SwpNoActivate = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);
    }
}
