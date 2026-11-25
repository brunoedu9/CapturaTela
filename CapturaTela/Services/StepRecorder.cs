using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CapturaTela.Services
{
    /// <summary>
    /// Um passo do procedimento: print (com o clique destacado),
    /// descrição e observação. Também pode ser um passo só de texto
    /// (título de seção), sem imagem.
    ///
    /// Memória: o print fica guardado compactado (PNG, ~10-20x menor)
    /// e só é aberto quando exibido ou exportado. A lista da revisão
    /// usa uma miniatura pequena. Assim gravações longas ficam leves.
    /// </summary>
    public sealed class RecordedStep : INotifyPropertyChanged
    {
        private const int ThumbnailWidth = 168;

        private byte[]? _png;
        private BitmapSource? _pendingRaw;   // print ainda não compactado
        private WeakReference<BitmapSource>? _originalCache;
        private WeakReference<BitmapSource>? _imageCache;
        private BitmapSource? _thumbnail;

        private System.Windows.Point? _clickPoint;
        private bool _zoomed;
        private string _description;
        private string _note = "";
        private int _number;

        public RecordedStep(
            BitmapSource? image,
            string description,
            System.Windows.Point? clickPoint = null)
        {
            _pendingRaw = image;
            _clickPoint = clickPoint;
            _description = description;

            if (image != null)
                ImageVersion = 1;
        }

        /// <summary>Passo só de texto (título de seção).</summary>
        public static RecordedStep Section(string text) =>
            new RecordedStep(null, text) { IsSection = true };

        /// <summary>Passo a partir de um PNG já compactado (rascunho).</summary>
        public static RecordedStep FromPng(
            byte[] png,
            string description,
            System.Windows.Point? clickPoint,
            Guid id,
            DateTime time)
        {
            RecordedStep step =
                new RecordedStep(null, description, clickPoint) { Id = id, Time = time };

            step._png = png;
            step.ImageVersion = 1;

            return step;
        }


        public Guid Id { get; init; } = Guid.NewGuid();

        public bool IsSection { get; init; }

        public DateTime Time { get; init; } = DateTime.Now;

        /// <summary>Muda a cada imagem nova (o rascunho só regrava o que mudou).</summary>
        public int ImageVersion { get; private set; }

        public bool HasImage =>
            _png != null || _pendingRaw != null;


        /// <summary>Print completo (janela ou tela), já com o clique destacado.</summary>
        public BitmapSource? OriginalImage
        {
            get
            {
                if (_pendingRaw != null)
                    return _pendingRaw;

                if (_png == null)
                    return null;

                if (_originalCache != null && _originalCache.TryGetTarget(out BitmapSource? cached))
                    return cached;

                BitmapSource decoded = Decode(_png);
                _originalCache = new WeakReference<BitmapSource>(decoded);

                return decoded;
            }
            set
            {
                SetOriginal(value);

                Raise(nameof(OriginalImage));
                Raise(nameof(Image));
                Raise(nameof(Thumbnail));
                Raise(nameof(CanZoom));
            }
        }

        /// <summary>PNG compactado do print (para o rascunho).</summary>
        public byte[]? PngData
        {
            get
            {
                Compact();
                return _png;
            }
        }

        /// <summary>Compacta o print agora (mesma imagem, sem mudar a versão).</summary>
        public void Compact()
        {
            if (_pendingRaw is not BitmapSource raw)
                return;

            _png = Encode(raw);
            _pendingRaw = null;
            _originalCache = new WeakReference<BitmapSource>(raw);
        }


        private BitmapSource? _encoding;

        /// <summary>
        /// Compacta o print em segundo plano (durante a gravação, para
        /// não pesar nem atrasar o próximo clique). Chamar na thread da tela.
        /// </summary>
        public void CompactInBackground()
        {
            if (_pendingRaw is not BitmapSource raw || ReferenceEquals(_encoding, raw))
                return;

            if (!raw.IsFrozen || SynchronizationContext.Current == null)
            {
                Compact();
                return;
            }

            _encoding = raw;

            Task.Run(() => Encode(raw))
                .ContinueWith(
                    t =>
                    {
                        if (ReferenceEquals(_encoding, raw))
                            _encoding = null;

                        // Só aplica se o print não mudou nesse meio tempo
                        if (t.Status == TaskStatus.RanToCompletion && ReferenceEquals(_pendingRaw, raw))
                        {
                            _png = t.Result;
                            _pendingRaw = null;
                            _originalCache = new WeakReference<BitmapSource>(raw);
                        }
                    },
                    TaskScheduler.FromCurrentSynchronizationContext());
        }


        /// <summary>Troca o print gravado (ex.: com o clique destacado) e compacta depois.</summary>
        public void SetRecordedImage(BitmapSource image)
        {
            _pendingRaw = image;
            _png = null;
            _originalCache = null;
            _imageCache = null;
            _thumbnail = null;
            ImageVersion++;

            Raise(nameof(OriginalImage));
            Raise(nameof(Image));
            Raise(nameof(Thumbnail));
            Raise(nameof(CanZoom));

            CompactInBackground();
        }


        /// <summary>Local do clique dentro do print (para o zoom).</summary>
        public System.Windows.Point? ClickPoint
        {
            get => _clickPoint;
            set
            {
                _clickPoint = value;
                InvalidateDerived();
                Raise(nameof(ClickPoint));
                Raise(nameof(CanZoom));
            }
        }

        /// <summary>Mostrar só a região em volta do clique.</summary>
        public bool Zoomed
        {
            get => _zoomed;
            set
            {
                if (_zoomed == value)
                    return;

                _zoomed = value;
                InvalidateDerived();
                Raise(nameof(Zoomed));
            }
        }

        public bool CanZoom =>
            _clickPoint != null && HasImage;

        /// <summary>Imagem que vai para a revisão e para o PDF.</summary>
        public BitmapSource? Image
        {
            get
            {
                if (!_zoomed || _clickPoint is not System.Windows.Point click)
                    return OriginalImage;

                if (_imageCache != null && _imageCache.TryGetTarget(out BitmapSource? cached))
                    return cached;

                if (OriginalImage is not BitmapSource original)
                    return null;

                BitmapSource zoomed = ZoomAround(original, click);
                _imageCache = new WeakReference<BitmapSource>(zoomed);

                return zoomed;
            }
        }

        /// <summary>Miniatura leve para a lista da revisão.</summary>
        public BitmapSource? Thumbnail
        {
            get
            {
                if (_thumbnail != null || !HasImage)
                    return _thumbnail;

                if (Image is BitmapSource image)
                    _thumbnail = MakeThumbnail(image);

                return _thumbnail;
            }
        }

        public string Description { get => _description; set => Set(ref _description, value); }

        public string Note { get => _note; set => Set(ref _note, value); }

        public int Number
        {
            get => _number;
            set
            {
                Set(ref _number, value);
                Raise(nameof(NumberText));
            }
        }

        public string NumberText =>
            IsSection ? "§" : _number.ToString();


        /// <summary>Imagem editada no editor: passa a ser a original (sem zoom).</summary>
        public void SetEditedImage(BitmapSource image)
        {
            _zoomed = false;
            _clickPoint = null;
            OriginalImage = image;
            Raise(nameof(Zoomed));
            Raise(nameof(CanZoom));
        }


        private void SetOriginal(BitmapSource? image)
        {
            _pendingRaw = null;
            _png = image == null ? null : Encode(image);
            _originalCache = image == null ? null : new WeakReference<BitmapSource>(image);
            _imageCache = null;
            _thumbnail = null;
            ImageVersion++;
        }


        private void InvalidateDerived()
        {
            _imageCache = null;
            _thumbnail = null;
            Raise(nameof(Image));
            Raise(nameof(Thumbnail));
        }


        // =====================================================
        // IMAGEM: COMPACTAR, ABRIR, MINIATURA, ZOOM
        // =====================================================

        private static byte[] Encode(BitmapSource image)
        {
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));

            using System.IO.MemoryStream stream = new System.IO.MemoryStream();
            encoder.Save(stream);

            return stream.ToArray();
        }


        private static BitmapSource Decode(byte[] png, int decodeWidth = 0)
        {
            BitmapImage image = new BitmapImage();

            using System.IO.MemoryStream stream = new System.IO.MemoryStream(png);

            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;

            if (decodeWidth > 0)
                image.DecodePixelWidth = decodeWidth;

            image.EndInit();
            image.Freeze();

            return image;
        }


        // Cópia pequena e independente (não segura a imagem grande)
        private static BitmapSource MakeThumbnail(BitmapSource image)
        {
            double scale = Math.Min(1.0, (double)ThumbnailWidth / image.PixelWidth);

            BitmapSource scaled =
                scale < 1.0
                    ? new TransformedBitmap(image, new ScaleTransform(scale, scale))
                    : image;

            FormatConvertedBitmap bgra =
                new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);

            int stride = bgra.PixelWidth * 4;
            byte[] pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);

            BitmapSource thumbnail =
                BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);

            thumbnail.Freeze();

            return thumbnail;
        }


        // Região em volta do clique (~metade da largura, proporção 16:10)
        private static BitmapSource ZoomAround(
            BitmapSource image,
            System.Windows.Point click)
        {
            int w = Math.Min(image.PixelWidth, Math.Max(520, image.PixelWidth / 2));
            int h = Math.Min(image.PixelHeight, Math.Max(320, (int)(w * 0.62)));

            int x = Math.Clamp((int)click.X - w / 2, 0, image.PixelWidth - w);
            int y = Math.Clamp((int)click.Y - h / 2, 0, image.PixelHeight - h);

            if (w >= image.PixelWidth && h >= image.PixelHeight)
                return image;

            CroppedBitmap cropped = new CroppedBitmap(image, new Int32Rect(x, y, w, h));
            cropped.Freeze();

            return cropped;
        }


        public event PropertyChangedEventHandler? PropertyChanged;

        private void Raise(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value))
                return;

            field = value;
            Raise(name!);
        }
    }


    /*
     * Gravador de passos (substituto moderno do psr.exe do Windows).
     *
     * - Cada clique vira um passo: print do monitor com o local do
     *   clique destacado e uma descrição automática ("Clique no botão
     *   'Salvar' na janela 'Bloco de Notas'"), obtida pela automação
     *   de interface do Windows.
     * - Atalhos (Ctrl + C, Alt + F4...) e teclas como Enter também
     *   viram passos.
     * - Digitação: por padrão o texto digitado NÃO é gravado; o passo
     *   diz só "Digite o texto no campo 'Nome'". Com a opção ligada,
     *   registra o valor ("Preencha o campo 'Nome' com 'Maria'").
     *   Campo de senha NUNCA é lido: "Digite a senha".
     * - Menus viram caminho ("Clique em 'Arquivo › Salvar como'"),
     *   arrastar vira um passo com seta, e a rolagem (opcional) também.
     * - Ruído é descartado: clique repetido no mesmo lugar, área vazia
     *   da área de trabalho e clique só para trazer a janela à frente.
     * - Cliques e teclas nas janelas do próprio CapturaTela são
     *   ignorados.
     */
    public sealed class StepRecorder : IDisposable
    {
        public ObservableCollection<RecordedStep> Steps { get; } = new();

        public bool IsRecording { get; private set; }

        public bool IsPaused { get; private set; }

        /// <summary>
        /// true: print do monitor inteiro. false (padrão): só a janela
        /// onde aconteceu o clique (mais legível no PDF).
        /// </summary>
        public bool WholeScreen { get; set; }

        public event Action? StepsChanged;


        private readonly Dispatcher _dispatcher =
            Dispatcher.CurrentDispatcher;

        private readonly int _ownProcess =
            Environment.ProcessId;

        // Os delegates precisam ficar referenciados enquanto o gancho existir
        private readonly HookProc _mouseProc;
        private readonly HookProc _keyboardProc;

        private IntPtr _mouseHook;
        private IntPtr _keyboardHook;

        // Duplo clique: dois cliques próximos e rápidos viram um passo
        private RecordedStep? _lastClickStep;
        private POINT _lastClickPoint;
        private DateTime _lastClickTime;

        // Último clique de qualquer botão (filtro de cliques repetidos)
        private POINT _lastAnyPoint;
        private DateTime _lastAnyTime;
        private bool _lastAnyRight;

        // Botão esquerdo pressionado (para reconhecer arrastar)
        private RecordedStep? _downStep;
        private POINT _downPoint;
        private Int32Rect _downArea;
        private BitmapSource? _downShot;
        private RecordedStep? _noiseCandidate;
        private readonly HashSet<RecordedStep> _dragged = new();

        // Caminho do menu aberto ("Arquivo › Salvar como")
        private readonly object _menuLock = new();
        private List<string>? _menuPath;
        private DateTime _menuTime;

        // Sessão de digitação em andamento
        private bool _typing;
        private string _typingTarget = "";
        private bool _typingPassword;
        private AutomationElement? _typingElement;
        private string? _typedValue;
        private int _typingSession;
        private bool _readPending;
        private bool _readAgain;
        private readonly DispatcherTimer _typingTimer;

        // Rolagem em andamento (1 baixo, -1 cima, 2 direita, -2 esquerda)
        private int _scrollDir;
        private POINT _scrollPoint;
        private readonly DispatcherTimer _scrollTimer;


        /// <summary>
        /// Registrar o valor digitado nos campos (opcional, desligado
        /// por padrão). Campos de senha NUNCA são registrados.
        /// </summary>
        public bool RecordTypedText { get; set; }

        /// <summary>Registrar a rolagem da página como passo (opcional).</summary>
        public bool RecordScroll { get; set; }


        public StepRecorder()
        {
            _mouseProc = MouseHookCallback;
            _keyboardProc = KeyboardHookCallback;

            _typingTimer =
                new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
                {
                    Interval = TimeSpan.FromSeconds(1.5)
                };

            _typingTimer.Tick += (_, _) => FinishTyping();

            _scrollTimer =
                new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
                {
                    Interval = TimeSpan.FromSeconds(1.2)
                };

            _scrollTimer.Tick += (_, _) => FinishScroll();
        }


        // =====================================================
        // CONTROLE
        // =====================================================

        public void Start()
        {
            if (IsRecording)
                return;

            IntPtr module =
                GetModuleHandle(null);

            _mouseHook = SetWindowsHookEx(WhMouseLl, _mouseProc, module, 0);
            _keyboardHook = SetWindowsHookEx(WhKeyboardLl, _keyboardProc, module, 0);

            if (_mouseHook == IntPtr.Zero)
                throw new InvalidOperationException("O Windows não permitiu acompanhar os cliques.");

            IsRecording = true;
            IsPaused = false;
        }


        public void Pause()
        {
            FinishTyping();
            FinishScroll();
            _downStep = null;
            IsPaused = true;
        }


        public void Resume() =>
            IsPaused = false;


        public void Stop()
        {
            FinishTyping();
            FinishScroll();

            if (_mouseHook != IntPtr.Zero)
                UnhookWindowsHookEx(_mouseHook);

            if (_keyboardHook != IntPtr.Zero)
                UnhookWindowsHookEx(_keyboardHook);

            _mouseHook = IntPtr.Zero;
            _keyboardHook = IntPtr.Zero;
            _downStep = null;
            _downShot = null;

            IsRecording = false;
        }


        public void Dispose() =>
            Stop();


        /// <summary>Remove o último passo (clique sem querer).</summary>
        public bool RemoveLast()
        {
            if (Steps.Count == 0)
                return false;

            _lastClickStep = null;
            _downStep = null;
            Steps.RemoveAt(Steps.Count - 1);
            StepsChanged?.Invoke();

            return true;
        }


        /// <summary>Comentário digitado durante a gravação, no último passo.</summary>
        public void AddNoteToLast(string note)
        {
            if (Steps.Count == 0 || string.IsNullOrWhiteSpace(note))
                return;

            RecordedStep last = Steps[^1];

            last.Note =
                string.IsNullOrWhiteSpace(last.Note)
                    ? note.Trim()
                    : last.Note + " " + note.Trim();

            StepsChanged?.Invoke();
        }


        // =====================================================
        // MOUSE
        // =====================================================

        private IntPtr MouseHookCallback(
            int code,
            IntPtr wParam,
            IntPtr lParam)
        {
            if (code >= 0 && IsRecording && !IsPaused)
            {
                int message = wParam.ToInt32();

                if (message is WmLButtonDown or WmRButtonDown or WmLButtonUp or WmMouseWheel or WmMouseHWheel)
                {
                    MSLLHOOKSTRUCT data =
                        Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);

                    try
                    {
                        switch (message)
                        {
                            case WmLButtonDown:
                            case WmRButtonDown:
                                OnClick(data.pt, message == WmRButtonDown);
                                break;

                            case WmLButtonUp:
                                OnLeftUp(data.pt);
                                break;

                            default:
                                OnWheel(data.pt, (short)(data.mouseData >> 16), message == WmMouseHWheel);
                                break;
                        }
                    }
                    catch
                    {
                        // Um passo com problema não pode travar o mouse
                    }
                }
            }

            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }


        private void OnClick(
            POINT point,
            bool rightButton)
        {
            _downStep = null;

            if (BelongsToUs(point))
                return;

            FinishTyping();

            DateTime now = DateTime.Now;

            // Segundo clique do duplo clique: atualiza o passo anterior
            if (
                !rightButton &&
                _lastClickStep != null &&
                (now - _lastClickTime).TotalMilliseconds < GetDoubleClickTime() &&
                Math.Abs(point.X - _lastClickPoint.X) <= 4 &&
                Math.Abs(point.Y - _lastClickPoint.Y) <= 4
            )
            {
                RecordedStep previous = _lastClickStep;
                _lastClickStep = null;
                _lastAnyTime = now;

                _dispatcher.BeginInvoke(new Action(() =>
                    previous.Description = previous.Description.Replace("Clique ", "Clique duas vezes ")));

                return;
            }

            // Ruído: o mesmo clique repetido no mesmo lugar logo em seguida
            // (clique triplo, insistência num botão que demora a responder)
            bool repeated =
                rightButton == _lastAnyRight &&
                (now - _lastAnyTime).TotalMilliseconds < 1500 &&
                Math.Abs(point.X - _lastAnyPoint.X) <= 6 &&
                Math.Abs(point.Y - _lastAnyPoint.Y) <= 6;

            _lastAnyPoint = point;
            _lastAnyTime = now;
            _lastAnyRight = rightButton;

            if (repeated)
                return;

            // Clique numa janela que não estava na frente: pode ser só
            // para trazê-la para frente (vira ruído se cair em área vazia)
            IntPtr clickedRoot = GetAncestor(WindowFromPoint(point), GaRoot);
            IntPtr foregroundRoot = GetAncestor(GetForegroundWindow(), GaRoot);
            bool activation = clickedRoot != IntPtr.Zero && clickedRoot != foregroundRoot;

            // O print é feito AGORA, antes de o programa reagir ao clique
            Int32Rect area =
                WholeScreen
                    ? MonitorBounds(MonitorFromPoint(point, MonitorDefaultToNearest))
                    : WindowAreaAt(point);

            BitmapSource? shot =
                CaptureArea(area);

            if (shot == null)
                return;

            // Rolagem antes deste clique vira o passo anterior (mesmo print)
            if (_scrollDir != 0)
                FinishScroll(shot);

            int clickX = point.X - area.X;
            int clickY = point.Y - area.Y;

            RecordedStep step =
                new RecordedStep(
                    shot,
                    rightButton ? "Clique com o botão direito na área indicada" : "Clique na área indicada",
                    new System.Windows.Point(clickX, clickY));

            // O círculo do clique é desenhado depois, fora do caminho do mouse
            _dispatcher.BeginInvoke(
                new Action(() =>
                {
                    if (!_dragged.Contains(step))
                        step.SetRecordedImage(Highlight(shot, clickX, clickY));
                }),
                DispatcherPriority.Background);

            if (!rightButton)
            {
                _lastClickStep = step;
                _lastClickPoint = point;
                _lastClickTime = now;

                _downStep = step;
                _downPoint = point;
                _downArea = area;
                _downShot = shot;
            }

            AddStep(step);

            // Descrição pela automação de interface (fora da thread do mouse)
            Task.Run(() => DescribeClick(point, rightButton, activation))
                .ContinueWith(
                    t =>
                    {
                        if (t.Status != TaskStatus.RanToCompletion)
                            return;

                        ClickInfo info = t.Result;

                        _dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_dragged.Contains(step))
                                return;

                            if (info.Noise)
                            {
                                // Ainda com o botão pressionado: decide ao soltar
                                // (se arrastar, não é ruído)
                                if (ReferenceEquals(_downStep, step))
                                    _noiseCandidate = step;
                                else
                                    RemoveStep(step);

                                return;
                            }

                            if (info.Text is string text)
                                step.Description = text;
                        }));
                    });
        }


        // Soltou o botão esquerdo: se o mouse andou, foi "arrastar"
        private void OnLeftUp(
            POINT point)
        {
            RecordedStep? step = _downStep;
            _downStep = null;

            if (step == null)
                return;

            int dx = point.X - _downPoint.X;
            int dy = point.Y - _downPoint.Y;

            if (dx * dx + dy * dy < 14 * 14)
            {
                // Clique comum: se era ruído, sai agora
                if (ReferenceEquals(_noiseCandidate, step))
                {
                    _noiseCandidate = null;
                    _dispatcher.BeginInvoke(new Action(() => RemoveStep(step)));
                }

                return;
            }

            if (ReferenceEquals(_noiseCandidate, step))
                _noiseCandidate = null;

            _lastClickStep = null;

            BitmapSource? shot = _downShot;
            _downShot = null;

            System.Windows.Point from = new System.Windows.Point(_downPoint.X - _downArea.X, _downPoint.Y - _downArea.Y);
            System.Windows.Point to = new System.Windows.Point(point.X - _downArea.X, point.Y - _downArea.Y);
            POINT start = _downPoint;

            _dispatcher.BeginInvoke(new Action(() =>
            {
                _dragged.Add(step);

                if (shot != null)
                    step.SetRecordedImage(DrawDrag(shot, from, to));

                step.Description = "Arraste o item indicado até a posição marcada";
            }), DispatcherPriority.Background);

            Task.Run(() => DescribeDrag(start, point))
                .ContinueWith(
                    t =>
                    {
                        if (t.Status == TaskStatus.RanToCompletion && t.Result is string text)
                            _dispatcher.BeginInvoke(new Action(() => step.Description = text), DispatcherPriority.Background);
                    });
        }


        // Roda do mouse: rolagens seguidas no mesmo sentido viram um passo
        private void OnWheel(
            POINT point,
            int delta,
            bool horizontal)
        {
            if (!RecordScroll || delta == 0 || BelongsToUs(point))
                return;

            FinishTyping();

            int direction =
                horizontal
                    ? (delta > 0 ? 2 : -2)
                    : (delta < 0 ? 1 : -1);

            if (_scrollDir != 0 && direction != _scrollDir)
                FinishScroll();

            _scrollDir = direction;
            _scrollPoint = point;

            _scrollTimer.Stop();
            _scrollTimer.Start();
        }


        private void FinishScroll(
            BitmapSource? shot = null)
        {
            _scrollTimer.Stop();

            if (_scrollDir == 0)
                return;

            int direction = _scrollDir;
            POINT point = _scrollPoint;
            _scrollDir = 0;

            if (!IsRecording)
                return;

            // Print do resultado da rolagem
            shot ??= CaptureArea(WholeScreen ? MonitorBounds(MonitorFromPoint(point, MonitorDefaultToNearest)) : WindowAreaAt(point));

            if (shot == null)
                return;

            string where =
                direction switch
                {
                    1 => "para baixo",
                    -1 => "para cima",
                    2 => "para a direita",
                    _ => "para a esquerda"
                };

            string description = $"Role a página {where}";

            string title =
                WindowTitle(GetAncestor(WindowFromPoint(point), GaRootOwner));

            if (!string.IsNullOrWhiteSpace(title))
                description += $" na janela “{Trim(title)}”";

            AddStep(new RecordedStep(shot, description));
        }


        // =====================================================
        // TECLADO
        // =====================================================

        private IntPtr KeyboardHookCallback(
            int code,
            IntPtr wParam,
            IntPtr lParam)
        {
            if (code >= 0 && IsRecording && !IsPaused)
            {
                int message = wParam.ToInt32();

                if (message is WmKeyDown or WmSysKeyDown)
                {
                    KBDLLHOOKSTRUCT data =
                        Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

                    try
                    {
                        OnKey((int)data.vkCode);
                    }
                    catch
                    {
                        // Nunca travar o teclado
                    }
                }
            }

            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }


        private void OnKey(
            int vk)
        {
            // Teclas modificadoras sozinhas não são passos
            if (vk is 0x10 or 0x11 or 0x12 or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x5B or 0x5C or 0x14)
                return;

            IntPtr foreground =
                GetForegroundWindow();

            GetWindowThreadProcessId(foreground, out int processId);

            if (processId == _ownProcess)
                return;

            bool ctrl = IsDown(0x11);
            bool alt = IsDown(0x12);
            bool win = IsDown(0x5B) || IsDown(0x5C);
            bool shift = IsDown(0x10);

            // Ctrl + Shift + F8 / F9 / F10: atalhos do próprio CapturaTela
            if (ctrl && shift && vk is 0x77 or 0x78 or 0x79)
                return;

            if (_scrollDir != 0)
                FinishScroll();

            string? keyName =
                KeyName(vk);

            // Atalho (Ctrl/Alt/Win + tecla)
            if (ctrl || alt || win)
            {
                FinishTyping();

                string combo =
                    (ctrl ? "Ctrl + " : "") +
                    (alt ? "Alt + " : "") +
                    (win ? "Windows + " : "") +
                    (shift ? "Shift + " : "") +
                    (keyName ?? CharName(vk));

                AddKeyStep($"Pressione {combo}", foreground);
                return;
            }

            // Teclas especiais viram passo próprio
            if (keyName != null && vk is not (0x20 or 0x08 or 0x2E))
            {
                FinishTyping();
                AddKeyStep($"Pressione {keyName}", foreground);
                return;
            }

            // Digitação comum: por padrão só marca que está digitando
            // (o texto em si só é lido se o usuário ligou a opção)
            if (!_typing)
            {
                _typing = true;
                _typingTarget = "";
                _typingPassword = false;
                _typingElement = null;
                _typedValue = null;

                int session = ++_typingSession;

                Task.Run(DescribeFocusedField)
                    .ContinueWith(
                        t =>
                        {
                            if (t.Status != TaskStatus.RanToCompletion)
                                return;

                            _dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (session != _typingSession)
                                    return;

                                _typingTarget = t.Result.Name;
                                _typingPassword = t.Result.IsPassword;
                                _typingElement = t.Result.IsPassword ? null : t.Result.Element;

                                ScheduleValueRead();
                            }));
                        });
            }
            else
            {
                ScheduleValueRead();
            }

            _dispatcher.BeginInvoke(new Action(() =>
            {
                _typingTimer.Stop();
                _typingTimer.Start();
            }));
        }


        // Lê o valor do campo (em segundo plano, juntando várias teclas)
        private void ScheduleValueRead()
        {
            if (!RecordTypedText || _typingPassword || _typingElement is not AutomationElement element)
                return;

            if (_readPending)
            {
                _readAgain = true;
                return;
            }

            _readPending = true;
            _readAgain = false;

            int session = _typingSession;

            Task.Run(async () =>
                {
                    await Task.Delay(120);
                    return ReadFieldValue(element);
                })
                .ContinueWith(
                    t =>
                    {
                        _dispatcher.BeginInvoke(new Action(() =>
                        {
                            _readPending = false;

                            if (session != _typingSession)
                                return;

                            if (t.Status == TaskStatus.RanToCompletion && t.Result != null)
                                _typedValue = t.Result;

                            if (_readAgain)
                                ScheduleValueRead();
                        }));
                    });
        }


        private void FinishTyping()
        {
            if (!_typing)
                return;

            _typing = false;

            string target = _typingTarget;
            bool password = _typingPassword;
            string? value = RecordTypedText && !password ? _typedValue : null;

            _typingSession++;
            _typingElement = null;
            _typedValue = null;

            _dispatcher.BeginInvoke(new Action(() =>
            {
                _typingTimer.Stop();

                // Print do resultado da digitação
                BitmapSource? shot =
                    CaptureForegroundMonitor(out _);

                if (shot == null)
                    return;

                string field = Trim(target);

                string description =
                    password
                        ? "Digite a senha"
                        : !string.IsNullOrWhiteSpace(value)
                            ? string.IsNullOrWhiteSpace(field)
                                ? $"Digite “{value}”"
                                : $"Preencha o campo “{field}” com “{value}”"
                            : string.IsNullOrWhiteSpace(field)
                                ? "Digite o texto"
                                : $"Digite o texto no campo “{field}”";

                AddStep(new RecordedStep(shot, description));
            }), DispatcherPriority.Send);
        }


        private void AddKeyStep(
            string description,
            IntPtr window)
        {
            BitmapSource? shot =
                CaptureForegroundMonitor(out _);

            if (shot == null)
                return;

            string title =
                WindowTitle(window);

            if (!string.IsNullOrWhiteSpace(title))
                description += $" na janela “{Trim(title)}”";

            AddStep(new RecordedStep(shot, description));
        }


        private void AddStep(
            RecordedStep step)
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                step.Number = Steps.Count + 1;
                Steps.Add(step);
                StepsChanged?.Invoke();
            }));

            // Compacta depois do destaque do clique (mesma prioridade, na fila)
            _dispatcher.BeginInvoke(new Action(step.CompactInBackground), DispatcherPriority.Background);
        }


        // Passo que era ruído (clique em área vazia, só para focar)
        private void RemoveStep(
            RecordedStep step)
        {
            int index = Steps.IndexOf(step);

            if (index < 0)
                return;

            if (ReferenceEquals(_lastClickStep, step))
                _lastClickStep = null;

            Steps.RemoveAt(index);

            for (int i = index; i < Steps.Count; i++)
                Steps[i].Number = i + 1;

            StepsChanged?.Invoke();
        }


        // =====================================================
        // DESCRIÇÃO AUTOMÁTICA (UI Automation)
        // =====================================================

        private sealed record ClickInfo(string? Text, bool Noise);


        private ClickInfo DescribeClick(
            POINT point,
            bool rightButton,
            bool activation)
        {
            try
            {
                IntPtr rootWindow =
                    GetAncestor(WindowFromPoint(point), GaRoot);

                string rootClass =
                    ClassName(rootWindow);

                bool shell =
                    rootClass is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

                AutomationElement element =
                    AutomationElement.FromPoint(new System.Windows.Point(point.X, point.Y));

                string name =
                    element.Current.Name;

                ControlType type =
                    element.Current.ControlType;

                // Sem nome: tenta o elemento "pai" (ex.: ícone dentro do botão)
                if (string.IsNullOrWhiteSpace(name))
                {
                    AutomationElement? parent =
                        TreeWalker.ControlViewWalker.GetParent(element);

                    if (parent != null && !string.IsNullOrWhiteSpace(parent.Current.Name) && parent.Current.ControlType != ControlType.Window)
                    {
                        name = parent.Current.Name;
                        type = parent.Current.ControlType;
                        element = parent;
                    }
                }

                // Texto/ícone dentro de um controle (item de menu, botão,
                // aba...): descreve o controle, não o texto interno
                if (type == ControlType.Text || type == ControlType.Image)
                {
                    AutomationElement? ancestor = TreeWalker.ControlViewWalker.GetParent(element);

                    for (int level = 0; ancestor != null && level < 3; level++)
                    {
                        ControlType ancestorType = ancestor.Current.ControlType;

                        if (IsInteractive(ancestorType))
                        {
                            element = ancestor;
                            type = ancestorType;

                            if (!string.IsNullOrWhiteSpace(ancestor.Current.Name))
                                name = ancestor.Current.Name;

                            break;
                        }

                        if (ancestorType == ControlType.Window)
                            break;

                        ancestor = TreeWalker.ControlViewWalker.GetParent(ancestor);
                    }
                }

                // Área vazia: fundo de janela, painel sem nome, barra de título
                bool blank =
                    type == ControlType.Pane ||
                    type == ControlType.Window ||
                    type == ControlType.TitleBar ||
                    (shell && (type == ControlType.List || string.IsNullOrWhiteSpace(name)));

                // Ruído: área vazia da área de trabalho/barra de tarefas, ou
                // clique só para trazer a janela para frente
                if (!rightButton && blank && (shell || activation || type == ControlType.TitleBar))
                    return new ClickInfo(null, true);

                string action =
                    rightButton ? "Clique com o botão direito" : "Clique";

                // Item de menu: descreve o caminho ("Arquivo › Salvar como")
                if (type == ControlType.MenuItem && !string.IsNullOrWhiteSpace(name))
                    return new ClickInfo(DescribeMenuClick(element, name, action, point), false);

                lock (_menuLock)
                    _menuPath = null;

                string window =
                    TopWindowName(element);

                var (noun, article) =
                    Noun(type);

                string target;

                if (!string.IsNullOrWhiteSpace(name) && !blank)
                {
                    target = noun.Length > 0
                        ? $"{article} {noun} “{Trim(name)}”"
                        : $"em “{Trim(name)}”";
                }
                else if (!string.IsNullOrWhiteSpace(window))
                {
                    return new ClickInfo($"{action} na janela “{Trim(window)}”", false);
                }
                else
                {
                    return new ClickInfo(null, false);
                }

                if (!string.IsNullOrWhiteSpace(window) && !string.Equals(window, name, StringComparison.OrdinalIgnoreCase))
                    target += $" na janela “{Trim(window)}”";

                return new ClickInfo($"{action} {target}", false);
            }
            catch
            {
                return new ClickInfo(null, false);
            }
        }


        private static bool IsInteractive(ControlType type) =>
            type == ControlType.MenuItem ||
            type == ControlType.Button ||
            type == ControlType.SplitButton ||
            type == ControlType.TabItem ||
            type == ControlType.Hyperlink ||
            type == ControlType.CheckBox ||
            type == ControlType.RadioButton ||
            type == ControlType.ListItem ||
            type == ControlType.TreeItem ||
            type == ControlType.DataItem;


        private string DescribeMenuClick(
            AutomationElement element,
            string name,
            string action,
            POINT point)
        {
            List<string> path = new();
            bool topLevel = false;

            // Itens de menu "pais" (submenus abertos)
            try
            {
                AutomationElement? parent = TreeWalker.ControlViewWalker.GetParent(element);

                if (parent != null && parent.Current.ControlType == ControlType.MenuBar)
                    topLevel = true;

                int guard = 0;

                while (parent != null && guard++ < 12)
                {
                    ControlType type = parent.Current.ControlType;

                    if (type == ControlType.MenuItem && !string.IsNullOrWhiteSpace(parent.Current.Name))
                        path.Insert(0, parent.Current.Name);

                    if (type == ControlType.MenuBar || type == ControlType.Window)
                        break;

                    parent = TreeWalker.ControlViewWalker.GetParent(parent);
                }
            }
            catch
            {
                // Sem caminho: usa o último menu clicado
            }

            lock (_menuLock)
            {
                // Nem todo programa expõe os "pais": usa o menu clicado há pouco
                if (path.Count == 0 && !topLevel && _menuPath != null && (DateTime.Now - _menuTime).TotalSeconds < 8)
                    path.AddRange(_menuPath);

                path.Add(name);

                _menuPath = new List<string>(path);
                _menuTime = DateTime.Now;
            }

            string text =
                path.Count > 1
                    ? $"{action} em “{string.Join(" › ", path.Select(MenuName))}”"
                    : $"{action} no menu “{MenuName(name)}”";

            string window =
                WindowTitle(GetAncestor(WindowFromPoint(point), GaRootOwner));

            if (!string.IsNullOrWhiteSpace(window))
                text += $" na janela “{Trim(window)}”";

            return text;
        }


        // "_Arquivo" / "&Arquivo" → "Arquivo"; sem a tecla de atalho ("Ctrl+S")
        private static string MenuName(
            string name)
        {
            string clean = name.Replace("&", "").Replace("_", "");

            int tab = clean.IndexOf('\t');

            if (tab > 0)
                clean = clean[..tab];

            return Trim(clean);
        }


        private static string? DescribeDrag(
            POINT from,
            POINT to)
        {
            try
            {
                AutomationElement source =
                    AutomationElement.FromPoint(new System.Windows.Point(from.X, from.Y));

                ControlType sourceType = source.Current.ControlType;
                string sourceName = source.Current.Name ?? "";

                // Arrastar dentro de texto = selecionar
                if (sourceType == ControlType.Edit || sourceType == ControlType.Document)
                    return "Selecione o trecho indicado arrastando o mouse";

                IntPtr root = GetAncestor(WindowFromPoint(to), GaRoot);
                string window = WindowTitle(GetAncestor(WindowFromPoint(from), GaRoot));

                if (sourceType == ControlType.TitleBar)
                {
                    return string.IsNullOrWhiteSpace(window)
                        ? "Arraste a janela para a nova posição"
                        : $"Arraste a janela “{Trim(window)}” para a nova posição";
                }

                AutomationElement target =
                    AutomationElement.FromPoint(new System.Windows.Point(to.X, to.Y));

                string targetName = target.Current.Name ?? "";
                ControlType targetType = target.Current.ControlType;

                string what =
                    string.IsNullOrWhiteSpace(sourceName) || sourceType == ControlType.Pane || sourceType == ControlType.Window
                        ? "o item indicado"
                        : $"“{Trim(sourceName)}”";

                string where =
                    !string.IsNullOrWhiteSpace(targetName) &&
                    !string.Equals(targetName, sourceName, StringComparison.OrdinalIgnoreCase) &&
                    targetType != ControlType.Window
                        ? $"até “{Trim(targetName)}”"
                        : "até a posição marcada";

                string text = $"Arraste {what} {where}";

                string targetWindow = WindowTitle(root);

                if (!string.IsNullOrWhiteSpace(targetWindow) && !string.Equals(targetWindow, targetName, StringComparison.OrdinalIgnoreCase))
                    text += $" na janela “{Trim(targetWindow)}”";

                return text;
            }
            catch
            {
                return null;
            }
        }


        private static (string Name, bool IsPassword, AutomationElement? Element) DescribeFocusedField()
        {
            try
            {
                AutomationElement? element =
                    AutomationElement.FocusedElement;

                if (element == null)
                    return ("", false, null);

                ControlType type =
                    element.Current.ControlType;

                // Só cita o nome quando o foco é de fato um campo de texto
                bool isField =
                    type == ControlType.Edit ||
                    type == ControlType.Document ||
                    type == ControlType.ComboBox;

                // O valor só é lido em campos de uma linha (não em documentos)
                bool readable =
                    type == ControlType.Edit || type == ControlType.ComboBox;

                return (isField ? element.Current.Name ?? "" : "", element.Current.IsPassword, readable ? element : null);
            }
            catch
            {
                return ("", false, null);
            }
        }


        // Valor atual do campo (nunca de senha); curto e numa linha só
        private static string? ReadFieldValue(
            AutomationElement element)
        {
            try
            {
                if (element.Current.IsPassword)
                    return null;

                if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
                    return null;

                string value =
                    ((ValuePattern)pattern).Current.Value ?? "";

                value = value.Replace("\r", " ").Replace("\n", " ").Trim();

                if (value.Length == 0)
                    return null;

                return value.Length > 120 ? value[..120] + "…" : value;
            }
            catch
            {
                return null;
            }
        }


        private static string TopWindowName(
            AutomationElement element)
        {
            try
            {
                AutomationElement current = element;
                AutomationElement? parent = TreeWalker.ControlViewWalker.GetParent(current);

                while (parent != null && parent != AutomationElement.RootElement)
                {
                    current = parent;
                    parent = TreeWalker.ControlViewWalker.GetParent(current);
                }

                return current.Current.Name ?? "";
            }
            catch
            {
                return "";
            }
        }


        // Nome do controle e o artigo ("no botão", "na aba")
        private static (string Noun, string Article) Noun(
            ControlType type)
        {
            if (type == ControlType.Button || type == ControlType.SplitButton) return ("botão", "no");
            if (type == ControlType.MenuItem) return ("item de menu", "no");
            if (type == ControlType.TabItem) return ("aba", "na");
            if (type == ControlType.Hyperlink) return ("link", "no");
            if (type == ControlType.CheckBox) return ("caixa de seleção", "na");
            if (type == ControlType.RadioButton) return ("opção", "na");
            if (type == ControlType.Edit) return ("campo", "no");
            if (type == ControlType.ComboBox) return ("lista", "na");
            if (type == ControlType.ListItem || type == ControlType.TreeItem || type == ControlType.DataItem) return ("item", "no");
            if (type == ControlType.Document) return ("documento", "no");
            if (type == ControlType.Image) return ("imagem", "na");
            if (type == ControlType.Text) return ("texto", "no");
            return ("", "");
        }


        private static string Trim(
            string text)
        {
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();

            return text.Length > 70 ? text[..70] + "…" : text;
        }


        // =====================================================
        // PRINTS
        // =====================================================

        private BitmapSource? CaptureForegroundMonitor(
            out Int32Rect bounds)
        {
            IntPtr foreground =
                GetForegroundWindow();

            bounds =
                WholeScreen
                    ? MonitorBounds(MonitorFromWindow(foreground, MonitorDefaultToNearest))
                    : WindowArea(foreground, MonitorBounds(MonitorFromWindow(foreground, MonitorDefaultToNearest)));

            return CaptureArea(bounds);
        }


        private static BitmapSource? CaptureArea(
            Int32Rect area)
        {
            if (area.Width < 2 || area.Height < 2)
                return null;

            return ScreenCapture.CaptureRegion(area);
        }


        /// <summary>
        /// Área da janela onde está o ponto. Em menus e listas que
        /// abrem por cima, inclui também a janela "dona", para não
        /// perder o contexto. Sempre dentro do monitor.
        /// </summary>
        private static Int32Rect WindowAreaAt(
            POINT point)
        {
            Int32Rect monitor =
                MonitorBounds(MonitorFromPoint(point, MonitorDefaultToNearest));

            IntPtr clicked =
                GetAncestor(WindowFromPoint(point), GaRoot);

            return WindowArea(clicked, monitor);
        }


        private static Int32Rect WindowArea(
            IntPtr window,
            Int32Rect monitor)
        {
            if (window == IntPtr.Zero)
                return monitor;

            string cls = ClassName(window);

            // Área de trabalho e barra de tarefas: monitor inteiro
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                return monitor;

            Int32Rect rect = VisibleRect(window);

            // Menu/lista suspensa: junta com a janela principal do programa
            IntPtr owner = GetAncestor(window, GaRootOwner);

            if (owner != IntPtr.Zero && owner != window)
                rect = Union(rect, VisibleRect(owner));

            rect = Intersect(rect, monitor);

            if (rect.Width < 40 || rect.Height < 40)
                return monitor;

            // Exatamente a janela (sem pedaços do que está atrás)
            return rect;
        }


        private static Int32Rect VisibleRect(
            IntPtr window)
        {
            if (DwmGetWindowAttribute(window, DwmwaExtendedFrameBounds, out RECT r, Marshal.SizeOf<RECT>()) != 0)
                GetWindowRect(window, out r);

            return new Int32Rect(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
        }


        private static Int32Rect Union(Int32Rect a, Int32Rect b)
        {
            if (a.Width == 0 || a.Height == 0) return b;
            if (b.Width == 0 || b.Height == 0) return a;

            int left = Math.Min(a.X, b.X), top = Math.Min(a.Y, b.Y);
            int right = Math.Max(a.X + a.Width, b.X + b.Width), bottom = Math.Max(a.Y + a.Height, b.Y + b.Height);

            return new Int32Rect(left, top, right - left, bottom - top);
        }


        private static Int32Rect Intersect(Int32Rect a, Int32Rect b)
        {
            int left = Math.Max(a.X, b.X), top = Math.Max(a.Y, b.Y);
            int right = Math.Min(a.X + a.Width, b.X + b.Width), bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);

            return right > left && bottom > top
                ? new Int32Rect(left, top, right - left, bottom - top)
                : new Int32Rect(0, 0, 0, 0);
        }


        private static string ClassName(IntPtr window)
        {
            var builder = new System.Text.StringBuilder(256);
            GetClassName(window, builder, builder.Capacity);
            return builder.ToString();
        }


        /// <summary>Desenha um círculo vermelho onde foi o clique.</summary>
        private static BitmapSource Highlight(
            BitmapSource image,
            int x,
            int y)
        {
            DrawingVisual visual = new DrawingVisual();

            double radius =
                Math.Max(18, image.PixelWidth / 80.0);

            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight));

                context.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(50, 255, 59, 48)),
                    new Pen(new SolidColorBrush(Color.FromRgb(255, 59, 48)), Math.Max(3, radius / 6)),
                    new System.Windows.Point(x, y),
                    radius,
                    radius);
            }

            RenderTargetBitmap bitmap =
                new RenderTargetBitmap(image.PixelWidth, image.PixelHeight, 96, 96, PixelFormats.Pbgra32);

            bitmap.Render(visual);
            bitmap.Freeze();

            return bitmap;
        }


        /// <summary>Arrastar: círculo na origem e seta até o destino.</summary>
        private static BitmapSource DrawDrag(
            BitmapSource image,
            System.Windows.Point from,
            System.Windows.Point to)
        {
            double w = image.PixelWidth, h = image.PixelHeight;

            to = new System.Windows.Point(Math.Clamp(to.X, 4, w - 4), Math.Clamp(to.Y, 4, h - 4));

            double radius = Math.Max(14, w / 100.0);
            double thickness = Math.Max(3, radius / 4);

            Color red = Color.FromRgb(255, 59, 48);
            SolidColorBrush brush = new SolidColorBrush(red);
            Pen pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

            DrawingVisual visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawImage(image, new Rect(0, 0, w, h));

                context.DrawEllipse(new SolidColorBrush(Color.FromArgb(50, 255, 59, 48)), pen, from, radius, radius);

                Vector direction = to - from;
                double length = direction.Length;

                if (length > radius * 2)
                {
                    direction.Normalize();

                    System.Windows.Point start = from + direction * radius;
                    context.DrawLine(pen, start, to);

                    // Ponta da seta
                    double head = Math.Max(14, thickness * 4.5);
                    Vector normal = new Vector(-direction.Y, direction.X);

                    System.Windows.Point baseCenter = to - direction * head;

                    StreamGeometry arrow = new StreamGeometry();

                    using (StreamGeometryContext g = arrow.Open())
                    {
                        g.BeginFigure(to, true, true);
                        g.LineTo(baseCenter + normal * head * 0.55, true, false);
                        g.LineTo(baseCenter - normal * head * 0.55, true, false);
                    }

                    arrow.Freeze();
                    context.DrawGeometry(brush, null, arrow);
                }
            }

            RenderTargetBitmap bitmap =
                new RenderTargetBitmap(image.PixelWidth, image.PixelHeight, 96, 96, PixelFormats.Pbgra32);

            bitmap.Render(visual);
            bitmap.Freeze();

            return bitmap;
        }


        // =====================================================
        // AUXILIARES
        // =====================================================

        private bool BelongsToUs(
            POINT point)
        {
            IntPtr window =
                WindowFromPoint(point);

            GetWindowThreadProcessId(window, out int processId);

            return processId == _ownProcess;
        }


        private static bool IsDown(int vk) =>
            (GetAsyncKeyState(vk) & 0x8000) != 0;


        private static string? KeyName(int vk) =>
            vk switch
            {
                0x0D => "Enter",
                0x09 => "Tab",
                0x1B => "Esc",
                0x20 => "Espaço",
                0x08 => "Backspace",
                0x2E => "Delete",
                0x25 => "Seta para a esquerda",
                0x26 => "Seta para cima",
                0x27 => "Seta para a direita",
                0x28 => "Seta para baixo",
                0x21 => "Page Up",
                0x22 => "Page Down",
                0x24 => "Home",
                0x23 => "End",
                >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
                _ => null
            };


        private static string CharName(int vk)
        {
            if (vk is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A)
                return ((char)vk).ToString();

            return $"tecla {vk}";
        }


        private static string WindowTitle(
            IntPtr window)
        {
            int length = GetWindowTextLength(window);

            if (length <= 0)
                return "";

            var builder = new System.Text.StringBuilder(length + 1);
            GetWindowText(window, builder, builder.Capacity);

            return builder.ToString();
        }


        private static Int32Rect MonitorBounds(
            IntPtr monitor)
        {
            MONITORINFO info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };

            GetMonitorInfo(monitor, ref info);

            return new Int32Rect(
                info.rcMonitor.Left,
                info.rcMonitor.Top,
                info.rcMonitor.Right - info.rcMonitor.Left,
                info.rcMonitor.Bottom - info.rcMonitor.Top);
        }


        // =====================================================
        // WINDOWS API
        // =====================================================

        private const int WhKeyboardLl = 13;
        private const int WhMouseLl = 14;
        private const int WmLButtonDown = 0x0201;
        private const int WmRButtonDown = 0x0204;
        private const int WmLButtonUp = 0x0202;
        private const int WmMouseWheel = 0x020A;
        private const int WmMouseHWheel = 0x020E;
        private const int WmKeyDown = 0x0100;
        private const int WmSysKeyDown = 0x0104;
        private const uint MonitorDefaultToNearest = 2;

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr hMod, uint threadId);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string? name);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr hwnd, out int processId);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vk);

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT point, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int max);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hwnd);

        private const uint GaRoot = 2;
        private const uint GaRootOwner = 3;
        private const int DwmwaExtendedFrameBounds = 9;

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
    }
}
