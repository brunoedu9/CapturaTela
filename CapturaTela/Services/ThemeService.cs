using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace CapturaTela.Services
{
    /// <summary>
    /// Tema claro/escuro da janela principal, seguindo a escolha do
    /// Windows (Configurações > Personalização > Cores). Troca na hora
    /// se o usuário mudar o tema com o app aberto.
    ///
    /// As cores ficam em recursos "Theme.*" usados com DynamicResource
    /// no MainWindow.xaml. O editor e a seleção são sempre escuros
    /// (padrão de editores de imagem).
    /// </summary>
    public static class ThemeService
    {
        private static readonly (string Key, string Light, string Dark)[] Tokens =
        {
            ("Theme.Background",    "#F7F8FA", "#0F1115"),
            ("Theme.Surface",       "#FFFFFF", "#171A20"),
            ("Theme.SurfaceSubtle", "#F8FAFC", "#1C1F26"),
            ("Theme.SurfaceMuted",  "#F1F5F9", "#22262E"),
            ("Theme.SurfaceHover",  "#FCFCFD", "#1E2128"),
            ("Theme.Border",        "#E2E8F0", "#2A2E37"),
            ("Theme.BorderStrong",  "#CBD5E1", "#3A3F4B"),
            ("Theme.TextPrimary",   "#0F172A", "#E8EAEE"),
            ("Theme.TextStrong",    "#334155", "#CDD2DA"),
            ("Theme.TextSecondary", "#475569", "#AAB1BD"),
            ("Theme.TextMuted",     "#64748B", "#949CAA"),
            // Mais escuro que o original (#94A3B8) para ter contraste legível
            ("Theme.TextFaint",     "#6B7787", "#7D8594"),
            ("Theme.Accent",        "#2563EB", "#4C82F7"),
            ("Theme.SuccessBg",     "#DCFCE7", "#143823"),
            ("Theme.SuccessIcon",   "#16A34A", "#4ADE80"),
        };

        // Cores de status definidas no código (App.xaml.cs)
        private static readonly Dictionary<string, string> DarkStatus =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["#15803D"] = "#4ADE80",
                ["#16A34A"] = "#4ADE80",
                ["#B45309"] = "#FBBF24",
                ["#D97706"] = "#F59E0B",
                ["#64748B"] = "#949CAA",
                ["#2563EB"] = "#60A5FA",
                ["#DCFCE7"] = "#143823",
                ["#FEF3C7"] = "#3D2A08",
                ["#F1F5F9"] = "#22262E",
            };


        public static bool IsDark { get; private set; }


        public static bool SystemUsesDarkTheme()
        {
            try
            {
                using RegistryKey? key =
                    Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");

                return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
            }
            catch
            {
                return false;
            }
        }


        /// <summary>Aplica as cores do tema atual nos recursos do app.</summary>
        public static void Apply(
            ResourceDictionary resources,
            bool? forceDark = null)
        {
            IsDark = forceDark ?? SystemUsesDarkTheme();

            foreach (var (key, light, dark) in Tokens)
                resources[key] = CreateBrush(IsDark ? dark : light);

            // Canto entre as barras de rolagem (padrão do Windows é cinza-claro)
            resources[SystemColors.ControlBrushKey] =
                CreateBrush(IsDark ? "#0F1115" : "#F7F8FA");
        }


        /// <summary>Cor de status ajustada ao tema (texto verde, âmbar...).</summary>
        public static Brush StatusBrush(
            string lightHex)
        {
            if (IsDark && DarkStatus.TryGetValue(lightHex, out string? dark))
                return CreateBrush(dark);

            return CreateBrush(lightHex);
        }


        /// <summary>Barra de título da janela principal no tema atual.</summary>
        public static void ApplyTitleBar(
            Window window)
        {
            DarkTitleBar.SetMode(
                window,
                IsDark,
                IsDark ? Color.FromRgb(15, 17, 21) : null);
        }


        /// <summary>Chama <paramref name="changed"/> quando o tema do Windows mudar.</summary>
        public static void Watch(
            Application app,
            Action changed)
        {
            SystemEvents.UserPreferenceChanged +=
                (_, e) =>
                {
                    if (e.Category != UserPreferenceCategory.General)
                        return;

                    app.Dispatcher.BeginInvoke(
                        new Action(() =>
                        {
                            bool wasDark = IsDark;

                            Apply(app.Resources);

                            if (wasDark != IsDark)
                                changed();
                        }));
                };
        }


        private static SolidColorBrush CreateBrush(
            string hex)
        {
            SolidColorBrush brush =
                new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

            brush.Freeze();

            return brush;
        }
    }
}
