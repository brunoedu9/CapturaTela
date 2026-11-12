using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    /// </summary>
    public sealed class RecordedStep : INotifyPropertyChanged
    {
        private BitmapSource? _originalImage;
        private BitmapSource? _image;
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
            _originalImage = image;
            _clickPoint = clickPoint;
            _description = description;
            UpdateImage();
        }

        /// <summary>Passo só de texto (título de seção).</summary>
        public static RecordedStep Section(string text) =>
            new RecordedStep(null, text) { IsSection = true };


        public Guid Id { get; init; } = Guid.NewGuid();

        public bool IsSection { get; init; }

        public DateTime Time { get; init; } = DateTime.Now;


        /// <summary>Print completo (janela ou tela), já com o clique destacado.</summary>
        public BitmapSource? OriginalImage
        {
            get => _originalImage;
            set
            {
                _originalImage = value;
                UpdateImage();
                Raise(nameof(OriginalImage));
            }
        }

        /// <summary>Local do clique dentro do print (para o zoom).</summary>
        public System.Windows.Point? ClickPoint
        {
            get => _clickPoint;
            set
            {
                _clickPoint = value;
                UpdateImage();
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
                UpdateImage();
                Raise(nameof(Zoomed));
            }
        }

        public bool CanZoom =>
            _clickPoint != null && _originalImage != null;

        /// <summary>Imagem que vai para a revisão e para o PDF.</summary>
        public BitmapSource? Image => _image;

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


        private void UpdateImage()
        {
            _image =
                _zoomed && _clickPoint is System.Windows.Point click && _originalImage != null
                    ? ZoomAround(_originalImage, click)
                    : _originalImage;

            Raise(nameof(Image));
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
     * - Digitação: o TEXTO DIGITADO NUNCA É GRAVADO. O passo diz só
     *   "Digite o texto no campo 'Nome'"; em campo de senha, "Digite
     *   a senha".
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

        // Sessão de digitação em andamento
        private bool _typing;
        private string _typingTarget = "";
        private bool _typingPassword;
        private readonly DispatcherTimer _typingTimer;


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
            IsPaused = true;
        }


        public void Resume() =>
            IsPaused = false;


        public void Stop()
        {
            FinishTyping();

            if (_mouseHook != IntPtr.Zero)
                UnhookWindowsHookEx(_mouseHook);

            if (_keyboardHook != IntPtr.Zero)
                UnhookWindowsHookEx(_keyboardHook);

            _mouseHook = IntPtr.Zero;
            _keyboardHook = IntPtr.Zero;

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

                if (message is WmLButtonDown or WmRButtonDown)
                {
                    MSLLHOOKSTRUCT data =
                        Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);

                    try
                    {
                        OnClick(data.pt, message == WmRButtonDown);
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
            if (BelongsToUs(point))
                return;

            FinishTyping();

            // Segundo clique do duplo clique: atualiza o passo anterior
            if (
                !rightButton &&
                _lastClickStep != null &&
                (DateTime.Now - _lastClickTime).TotalMilliseconds < GetDoubleClickTime() &&
                Math.Abs(point.X - _lastClickPoint.X) <= 4 &&
                Math.Abs(point.Y - _lastClickPoint.Y) <= 4
            )
            {
                RecordedStep previous = _lastClickStep;
                _lastClickStep = null;

                _dispatcher.BeginInvoke(new Action(() =>
                    previous.Description = previous.Description.Replace("Clique ", "Clique duas vezes ")));

                return;
            }

            // O print é feito AGORA, antes de o programa reagir ao clique
            Int32Rect area =
                WholeScreen
                    ? MonitorBounds(MonitorFromPoint(point, MonitorDefaultToNearest))
                    : WindowAreaAt(point);

            BitmapSource? shot =
                CaptureArea(area);

            if (shot == null)
                return;

            int clickX = point.X - area.X;
            int clickY = point.Y - area.Y;

            RecordedStep step =
                new RecordedStep(
                    shot,
                    rightButton ? "Clique com o botão direito na área indicada" : "Clique na área indicada",
                    new System.Windows.Point(clickX, clickY));

            // O círculo do clique é desenhado depois, fora do caminho do mouse
            _dispatcher.BeginInvoke(
                new Action(() => step.OriginalImage = Highlight(shot, clickX, clickY)),
                DispatcherPriority.Background);

            if (!rightButton)
            {
                _lastClickStep = step;
                _lastClickPoint = point;
                _lastClickTime = DateTime.Now;
            }

            AddStep(step);

            // Descrição pela automação de interface (fora da thread do mouse)
            Task.Run(() => DescribeClick(point, rightButton))
                .ContinueWith(
                    t =>
                    {
                        if (t.Status == TaskStatus.RanToCompletion && t.Result is string text)
                            _dispatcher.BeginInvoke(new Action(() => step.Description = text));
                    });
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

            // Ctrl + Shift + F9 / F10: atalhos do próprio gravador
            if (ctrl && shift && vk is 0x78 or 0x79)
                return;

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

            // Digitação comum: só marca que está digitando (sem guardar o texto)
            if (!_typing)
            {
                _typing = true;
                _typingTarget = "";
                _typingPassword = false;

                Task.Run(DescribeFocusedField)
                    .ContinueWith(
                        t =>
                        {
                            if (t.Status == TaskStatus.RanToCompletion)
                            {
                                _dispatcher.BeginInvoke(new Action(() =>
                                {
                                    _typingTarget = t.Result.Name;
                                    _typingPassword = t.Result.IsPassword;
                                }));
                            }
                        });
            }

            _dispatcher.BeginInvoke(new Action(() =>
            {
                _typingTimer.Stop();
                _typingTimer.Start();
            }));
        }


        private void FinishTyping()
        {
            if (!_typing)
                return;

            _typing = false;

            _dispatcher.BeginInvoke(new Action(() =>
            {
                _typingTimer.Stop();

                // Print do resultado da digitação
                BitmapSource? shot =
                    CaptureForegroundMonitor(out _);

                if (shot == null)
                    return;

                string description =
                    _typingPassword
                        ? "Digite a senha"
                        : string.IsNullOrWhiteSpace(_typingTarget)
                            ? "Digite o texto"
                            : $"Digite o texto no campo “{Trim(_typingTarget)}”";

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
        }


        // =====================================================
        // DESCRIÇÃO AUTOMÁTICA (UI Automation)
        // =====================================================

        private static string? DescribeClick(
            POINT point,
            bool rightButton)
        {
            try
            {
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
                    }
                }

                string window =
                    TopWindowName(element);

                string action =
                    rightButton ? "Clique com o botão direito" : "Clique";

                var (noun, article) =
                    Noun(type);

                string target;

                if (!string.IsNullOrWhiteSpace(name) && type != ControlType.Window && type != ControlType.Pane)
                {
                    target = noun.Length > 0
                        ? $"{article} {noun} “{Trim(name)}”"
                        : $"em “{Trim(name)}”";
                }
                else if (!string.IsNullOrWhiteSpace(window))
                {
                    return $"{action} na janela “{Trim(window)}”";
                }
                else
                {
                    return null;
                }

                if (!string.IsNullOrWhiteSpace(window) && !string.Equals(window, name, StringComparison.OrdinalIgnoreCase))
                    target += $" na janela “{Trim(window)}”";

                return $"{action} {target}";
            }
            catch
            {
                return null;
            }
        }


        private static (string Name, bool IsPassword) DescribeFocusedField()
        {
            try
            {
                AutomationElement? element =
                    AutomationElement.FocusedElement;

                if (element == null)
                    return ("", false);

                ControlType type =
                    element.Current.ControlType;

                // Só cita o nome quando o foco é de fato um campo de texto
                bool isField =
                    type == ControlType.Edit ||
                    type == ControlType.Document ||
                    type == ControlType.ComboBox;

                return (isField ? element.Current.Name ?? "" : "", element.Current.IsPassword);
            }
            catch
            {
                return ("", false);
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
