using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace CapturaTela.Services
{
    /// <summary>Janela ou monitor que pode ser capturado com um clique.</summary>
    public sealed record CaptureTarget(
        Int32Rect Bounds,
        string Title,
        bool IsMonitor);


    /// <summary>
    /// Lista as janelas visíveis (da frente para trás) e os monitores,
    /// em pixels físicos da tela. Usado pela seleção de área para
    /// destacar a janela sob o cursor.
    /// </summary>
    public static class WindowFinder
    {
        public static List<CaptureTarget> GetTargets()
        {
            List<CaptureTarget> targets = new();

            int ownProcess =
                Environment.ProcessId;

            EnumWindows(
                (hwnd, _) =>
                {
                    try
                    {
                        if (IsCandidate(hwnd, ownProcess, out Int32Rect bounds, out string title))
                            targets.Add(new CaptureTarget(bounds, title, false));
                    }
                    catch
                    {
                        // Janela fechou durante a enumeração
                    }

                    return true;
                },
                IntPtr.Zero
            );

            // Monitores por último: valem para a área de trabalho vazia
            EnumDisplayMonitors(
                IntPtr.Zero,
                IntPtr.Zero,
                (IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data) =>
                {
                    targets.Add(
                        new CaptureTarget(
                            ToInt32Rect(rect),
                            "Monitor",
                            true
                        )
                    );

                    return true;
                },
                IntPtr.Zero
            );

            return targets;
        }


        private static bool IsCandidate(
            IntPtr hwnd,
            int ownProcess,
            out Int32Rect bounds,
            out string title)
        {
            bounds = Int32Rect.Empty;
            title = "";

            if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
                return false;

            // Janelas "escondidas" pelo DWM (outras áreas de trabalho,
            // apps suspensos da Store)
            if (
                DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0 &&
                cloaked != 0
            )
            {
                return false;
            }

            GetWindowThreadProcessId(hwnd, out int processId);

            if (processId == ownProcess)
                return false;

            string className =
                GetClass(hwnd);

            // Área de trabalho: tratada pelos monitores
            if (className is "Progman" or "WorkerW")
                return false;

            long exStyle =
                GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();

            // Janelas totalmente transparentes a cliques (overlays)
            if ((exStyle & WsExTransparent) != 0 && (exStyle & WsExLayered) != 0)
                return false;

            // Limites visíveis (sem a borda invisível do Windows 10/11)
            RECT rect;

            if (DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out rect, Marshal.SizeOf<RECT>()) != 0)
            {
                if (!GetWindowRect(hwnd, out rect))
                    return false;
            }

            bounds =
                ToInt32Rect(rect);

            if (bounds.Width < 20 || bounds.Height < 20)
                return false;

            title =
                GetTitle(hwnd);

            return true;
        }


        private static Int32Rect ToInt32Rect(RECT rect) =>
            new Int32Rect(
                rect.Left,
                rect.Top,
                Math.Max(0, rect.Right - rect.Left),
                Math.Max(0, rect.Bottom - rect.Top)
            );


        private static string GetTitle(IntPtr hwnd)
        {
            int length =
                GetWindowTextLength(hwnd);

            if (length <= 0)
                return "";

            StringBuilder builder =
                new StringBuilder(length + 1);

            GetWindowText(hwnd, builder, builder.Capacity);

            return builder.ToString();
        }


        private static string GetClass(IntPtr hwnd)
        {
            StringBuilder builder =
                new StringBuilder(256);

            GetClassName(hwnd, builder, builder.Capacity);

            return builder.ToString();
        }


        // =====================================================
        // WINDOWS API
        // =====================================================

        private const int DwmwaExtendedFrameBounds = 9;
        private const int DwmwaCloaked = 14;
        private const int GwlExStyle = -20;
        private const long WsExTransparent = 0x00000020;
        private const long WsExLayered = 0x00080000;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr hwnd, out int processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    }
}
