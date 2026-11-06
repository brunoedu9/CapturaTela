using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace CapturaTela.Services
{
    public sealed class GlobalHotkeyService : IDisposable
    {
        private const int HotkeyId = 0x4354;

        private const int WmHotkey = 0x0312;

        private const uint ModControl = 0x0002;
        private const uint ModShift = 0x0004;
        private const uint ModNoRepeat = 0x4000;

        private readonly Window _window;
        private readonly Action _hotkeyPressed;

        private HwndSource? _source;
        private IntPtr _windowHandle;

        private bool _registered;

        public bool IsRegistered => _registered;

        public GlobalHotkeyService(
            Window window,
            Action hotkeyPressed)
        {
            _window = window;
            _hotkeyPressed = hotkeyPressed;

            Initialize();
        }

        private void Initialize()
        {
            WindowInteropHelper helper = new(_window);

            _windowHandle = helper.EnsureHandle();

            _source = HwndSource.FromHwnd(_windowHandle);

            _source?.AddHook(WndProc);
        }

        public bool Register()
        {
            if (_registered)
                return true;

            int virtualKey =
                KeyInterop.VirtualKeyFromKey(Key.S);

            _registered = RegisterHotKey(
                _windowHandle,
                HotkeyId,
                ModControl | ModShift | ModNoRepeat,
                (uint)virtualKey);

            return _registered;
        }

        public void Unregister()
        {
            if (!_registered)
                return;

            UnregisterHotKey(
                _windowHandle,
                HotkeyId);

            _registered = false;
        }

        private IntPtr WndProc(
            IntPtr hwnd,
            int msg,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (msg == WmHotkey &&
                wParam.ToInt32() == HotkeyId)
            {
                handled = true;

                _hotkeyPressed();
            }

            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Unregister();

            if (_source != null)
            {
                _source.RemoveHook(WndProc);
                _source = null;
            }
        }

        [DllImport(
            "user32.dll",
            SetLastError = true)]
        private static extern bool RegisterHotKey(
            IntPtr hWnd,
            int id,
            uint fsModifiers,
            uint vk);

        [DllImport(
            "user32.dll",
            SetLastError = true)]
        private static extern bool UnregisterHotKey(
            IntPtr hWnd,
            int id);
    }
}