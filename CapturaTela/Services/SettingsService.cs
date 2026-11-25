using System;
using System.IO;
using System.Text.Json;

namespace CapturaTela.Services
{
    /// <summary>
    /// Preferências do usuário, guardadas em
    /// %LOCALAPPDATA%\CapturaTela\settings.json.
    /// </summary>
    public sealed class AppSettings
    {
        // ---------------- Captura ----------------

        public bool OpenEditorAfterCapture { get; set; } = true;

        public bool AutoSave { get; set; }

        public string AutoSaveFolder { get; set; } =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                "CapturaTela"
            );

        // "png" ou "jpg"
        public string AutoSaveFormat { get; set; } = "png";

        public bool KeepHistory { get; set; } = true;

        // Última área capturada, em pixels físicos da tela:
        // [x, y, largura, altura]
        public int[]? LastArea { get; set; }


        // ---------------- Editor ----------------

        public string? EditorColor { get; set; }

        public int ThicknessIndex { get; set; } = 1;

        public int MaskLevelIndex { get; set; } = 1;

        public string? LastSaveFolder { get; set; }

        // "png" ou "jpg" (último formato escolhido ao salvar)
        public string LastSaveFormat { get; set; } = "png";

        public int TextSizeIndex { get; set; } = 2;

        public bool TextBold { get; set; } = true;


        // ---------------- Interface ----------------

        // Lupa na seleção de área (tecla L alterna)
        public bool ShowMagnifier { get; set; } = true;

        // Cartão de boas-vindas já foi dispensado
        public bool OnboardingDone { get; set; }

        // Gravador de passos: print da tela inteira (false = só a janela clicada)
        public bool StepsWholeScreen { get; set; }

        // Gravador: registrar o valor digitado nos campos (nunca senhas)
        public bool StepsRecordText { get; set; }

        // Gravador: registrar a rolagem da página como passo
        public bool StepsRecordScroll { get; set; }

        // Dica da primeira gravação já mostrada
        public bool StepsHintShown { get; set; }

        // Última verificação de atualização que deu certo
        public DateTime? LastUpdateCheck { get; set; }
    }


    public static class SettingsService
    {
        private static readonly string SettingsFile =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CapturaTela",
                "settings.json"
            );

        private static readonly JsonSerializerOptions JsonOptions =
            new JsonSerializerOptions { WriteIndented = true };


        private static AppSettings? _current;

        public static AppSettings Current =>
            _current ??= Load();


        private static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    return JsonSerializer.Deserialize<AppSettings>(
                               File.ReadAllText(SettingsFile))
                           ?? new AppSettings();
                }
            }
            catch
            {
                // Arquivo corrompido: volta ao padrão
            }

            return new AppSettings();
        }


        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);

                // Grava num temporário e troca, para não corromper
                // o arquivo se o app fechar no meio
                string temp =
                    SettingsFile + ".tmp";

                File.WriteAllText(
                    temp,
                    JsonSerializer.Serialize(Current, JsonOptions));

                File.Move(temp, SettingsFile, true);
            }
            catch
            {
                // Preferências não podem derrubar o app
            }
        }
    }
}
