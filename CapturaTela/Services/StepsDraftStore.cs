using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CapturaTela.Services
{
    /// <summary>
    /// Rascunho automático do procedimento (gravação e revisão).
    ///
    /// Se o app fechar sem gerar o PDF (sem querer, queda de energia),
    /// ao abrir de novo ele oferece continuar de onde parou. O
    /// rascunho é apagado ao gerar o PDF ou ao descartar.
    ///
    /// Fica em %LOCALAPPDATA%\CapturaTela\steps-draft.
    /// </summary>
    public static class StepsDraftStore
    {
        public static readonly string Folder =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CapturaTela",
                "steps-draft");

        private static readonly string Manifest =
            Path.Combine(Folder, "rascunho.json");

        // Imagem já gravada de cada passo (para só regravar o que mudou)
        private static readonly Dictionary<Guid, int> Written = new();

        private static DispatcherTimer? _timer;
        private static Func<(string Title, string Intro, IList<RecordedStep> Steps)>? _pending;


        private sealed record DraftStep(
            Guid Id, bool IsSection, string Description, string Note,
            double? ClickX, double? ClickY, bool Zoomed, DateTime Time);

        private sealed record Draft(
            string Title, string Intro, DateTime Saved, List<DraftStep> Steps);


        public static bool Exists => File.Exists(Manifest);


        /// <summary>Agenda um salvamento (junta várias mudanças seguidas).</summary>
        public static void ScheduleSave(
            Func<(string Title, string Intro, IList<RecordedStep> Steps)> snapshot)
        {
            _pending = snapshot;

            if (_timer == null)
            {
                _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
                _timer.Tick += (_, _) => Flush();
            }

            _timer.Stop();
            _timer.Start();
        }


        /// <summary>Salva agora o que estiver agendado.</summary>
        public static void Flush()
        {
            _timer?.Stop();

            if (_pending == null)
                return;

            var (title, intro, steps) = _pending();
            _pending = null;

            try
            {
                Directory.CreateDirectory(Folder);

                foreach (RecordedStep step in steps)
                {
                    if (!step.HasImage)
                        continue;

                    if (Written.TryGetValue(step.Id, out int version) && version == step.ImageVersion)
                        continue;

                    // O print já está compactado em PNG: grava direto
                    if (step.PngData is not byte[] png)
                        continue;

                    File.WriteAllBytes(Path.Combine(Folder, $"{step.Id}.png"), png);
                    Written[step.Id] = step.ImageVersion;
                }

                Draft draft =
                    new Draft(
                        title,
                        intro,
                        DateTime.Now,
                        steps.Select(s => new DraftStep(
                            s.Id, s.IsSection, s.Description, s.Note,
                            s.ClickPoint?.X, s.ClickPoint?.Y, s.Zoomed, s.Time)).ToList());

                string temp = Manifest + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(draft));
                File.Move(temp, Manifest, true);

                // Imagens de passos excluídos
                HashSet<string> keep = steps.Select(s => $"{s.Id}.png").ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (string file in Directory.GetFiles(Folder, "*.png"))
                {
                    if (!keep.Contains(Path.GetFileName(file)))
                        TryDelete(file);
                }
            }
            catch
            {
                // Rascunho é uma rede de segurança: nunca atrapalha o uso
            }
        }


        /// <summary>Descrição curta do rascunho (para perguntar ao usuário).</summary>
        public static string? Describe()
        {
            try
            {
                Draft? draft = JsonSerializer.Deserialize<Draft>(File.ReadAllText(Manifest));

                if (draft == null)
                    return null;

                int count = draft.Steps.Count(s => !s.IsSection);

                return $"“{draft.Title}” • {count} {(count == 1 ? "passo" : "passos")} • salvo em {draft.Saved:dd/MM/yyyy} às {draft.Saved:HH:mm}";
            }
            catch
            {
                return null;
            }
        }


        public static (string Title, string Intro, List<RecordedStep> Steps)? Load()
        {
            try
            {
                Draft? draft = JsonSerializer.Deserialize<Draft>(File.ReadAllText(Manifest));

                if (draft == null)
                    return null;

                List<RecordedStep> steps = new();

                foreach (DraftStep d in draft.Steps)
                {
                    if (d.IsSection)
                    {
                        steps.Add(new RecordedStep(null, d.Description) { Id = d.Id, IsSection = true, Note = d.Note, Time = d.Time });
                        continue;
                    }

                    string file = Path.Combine(Folder, $"{d.Id}.png");

                    if (!File.Exists(file))
                        continue;

                    System.Windows.Point? click =
                        d.ClickX is double x && d.ClickY is double y ? new System.Windows.Point(x, y) : null;

                    RecordedStep step =
                        RecordedStep.FromPng(File.ReadAllBytes(file), d.Description, click, d.Id, d.Time);

                    step.Note = d.Note;
                    step.Zoomed = d.Zoomed;

                    Written[d.Id] = step.ImageVersion;
                    steps.Add(step);
                }

                return (draft.Title, draft.Intro, steps);
            }
            catch
            {
                return null;
            }
        }


        public static void Delete()
        {
            _timer?.Stop();
            _pending = null;
            Written.Clear();

            try
            {
                if (Directory.Exists(Folder))
                    Directory.Delete(Folder, true);
            }
            catch
            {
                // Arquivo em uso: fica para a próxima
            }
        }


        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch { }
        }
    }
}
