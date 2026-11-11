using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace CapturaTela.Services
{
    /// <summary>
    /// Atalhos globais (funcionam com o app em segundo plano).
    /// Todos usam Ctrl + Shift + tecla.
    /// </summary>
    public sealed class GlobalHotkeyService : IDisposable
    {
        private const int WmHotkey = 0x0312;

        private const uint ModControl = 0x0002;
        private const uint ModShift = 0x0004;
        private const uint ModNoRepeat = 0x4000;


        private readonly IntPtr _windowHandle;

        private HwndSource? _source;

        // id -> (tecla, ação)
        private readonly Dictionary<int, (Key Key, Action Action)> _definitions = new();

        private readonly HashSet<int> _registered = new();


        public GlobalHotkeyService(
            Window window)
        {
            _windowHandle =
                new WindowInteropHelper(window).EnsureHandle();

            _source = HwndSource.FromHwnd(_windowHandle);
            _source?.AddHook(WndProc);
        }


        /// <summary>Define um atalho Ctrl + Shift + tecla (ainda sem registrar).</summary>
        public void Define(
            int id,
            Key key,
            Action action)
        {
            _definitions[id] = (key, action);
        }


        /// <summary>Registra todos os atalhos definidos. Retorna os que falharam.</summary>
        public List<int> RegisterAll()
        {
            List<int> failed = new();

            foreach (var (id, definition) in _definitions)
            {
                if (_registered.Contains(id))
                    continue;

                bool ok =
                    RegisterHotKey(
                        _windowHandle,
                        id,
                        ModControl | ModShift | ModNoRepeat,
                        (uint)KeyInterop.VirtualKeyFromKey(definition.Key));

                if (ok)
                    _registered.Add(id);
                else
                    failed.Add(id);
            }

            return failed;
        }


        public void UnregisterAll()
        {
            foreach (int id in _registered)
                UnregisterHotKey(_windowHandle, id);

            _registered.Clear();
        }


        public bool IsRegistered(int id) =>
            _registered.Contains(id);


        private IntPtr WndProc(
            IntPtr hwnd,
            int msg,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (
                msg == WmHotkey &&
                _registered.Contains(wParam.ToInt32()) &&
                _definitions.TryGetValue(wParam.ToInt32(), out var definition)
            )
            {
                handled = true;
                definition.Action();
            }

            return IntPtr.Zero;
        }


        public void Dispose()
        {
            UnregisterAll();

            if (_source != null)
            {
                _source.RemoveHook(WndProc);
                _source = null;
            }
        }


        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
