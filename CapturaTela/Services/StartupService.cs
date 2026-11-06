using Microsoft.Win32;
using System;
using System.Diagnostics;

namespace CapturaTela.Services
{
    public static class StartupService
    {
        private const string AppName = "CapturaTela";

        private const string RunRegistryPath =
            @"Software\Microsoft\Windows\CurrentVersion\Run";


        public static bool IsEnabled()
        {
            using RegistryKey? key =
                Registry.CurrentUser.OpenSubKey(
                    RunRegistryPath,
                    false);

            string? value =
                key?.GetValue(AppName) as string;

            return !string.IsNullOrWhiteSpace(value);
        }


        public static void SetEnabled(bool enabled)
        {
            using RegistryKey key =
                Registry.CurrentUser.CreateSubKey(
                    RunRegistryPath,
                    true);

            if (enabled)
            {
                string? executablePath =
                    Environment.ProcessPath;

                if (string.IsNullOrWhiteSpace(executablePath))
                {
                    executablePath =
                        Process
                            .GetCurrentProcess()
                            .MainModule?
                            .FileName;
                }

                if (string.IsNullOrWhiteSpace(executablePath))
                {
                    throw new InvalidOperationException(
                        "Não foi possível localizar o executável do CapturaTela."
                    );
                }

                /*
                 * --minimized informa ao CapturaTela
                 * que ele foi iniciado junto com o Windows.
                 *
                 * Nesse caso ele inicia diretamente
                 * na bandeja.
                 */

                string command =
                    $"\"{executablePath}\" --minimized";

                key.SetValue(
                    AppName,
                    command,
                    RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(
                    AppName,
                    false);
            }
        }
    }
}