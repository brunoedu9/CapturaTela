using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Text;

namespace CapturaTela.Services
{
    /*
     * Atualização automática pelo GitHub Releases
     * (mesmo modelo do updater do Prumo).
     *
     * - Instalado pelo instalador: verifica ao abrir e a cada 6 h,
     *   baixa em segundo plano e instala ao reiniciar (ou ao sair).
     * - Fora do instalador (Visual Studio, pasta publicada): não
     *   consegue se substituir; só avisa e abre a página de download.
     * - Para testar com outro servidor, defina a variável de ambiente
     *   CAPTURATELA_UPDATE_URL com uma URL que devolva o mesmo JSON
     *   da API "releases/latest" do GitHub.
     *
     * As versões são publicadas num repositório PÚBLICO separado
     * (o código pode continuar privado): basta criar uma release com
     * a tag vX.Y.Z e anexar o CapturaTela-Setup-X.Y.Z.exe.
     */

    public enum UpdateState
    {
        Idle,
        Checking,
        UpToDate,
        Downloading,
        Ready,
        AvailableManual,
        Error
    }


    public sealed record UpdateStatus(
        UpdateState State,
        string? Version = null,
        int Percent = 0,
        string? Message = null,
        bool Manual = false,
        string? ReleaseUrl = null);


    public enum UpdateAttemptResult
    {
        None,
        Updated,
        Blocked
    }


    public sealed class UpdateService : IDisposable
    {
        public const string ReleasesRepo =
            "brunoedu9/capturatela-releases";

        public const string ReleasesPage =
            "https://github.com/" + ReleasesRepo + "/releases/latest";

        private const string LatestReleaseApi =
            "https://api.github.com/repos/" + ReleasesRepo + "/releases/latest";

        private const string TestUrlVariable =
            "CAPTURATELA_UPDATE_URL";

        private const string InstallerPrefix =
            "CapturaTela-Setup-";

        private static readonly TimeSpan FirstCheckDelay =
            TimeSpan.FromSeconds(8);

        private static readonly TimeSpan CheckInterval =
            TimeSpan.FromHours(6);


        private static readonly string DataFolder =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CapturaTela"
            );

        private static readonly string DownloadFolder =
            Path.Combine(DataFolder, "updates");

        private static readonly string AttemptFile =
            Path.Combine(DataFolder, "update-attempt.json");

        private static readonly string LogFile =
            Path.Combine(DataFolder, "logs", "atualizacao.log");


        private readonly HttpClient _http;

        private readonly DispatcherTimer _firstTimer;

        private readonly DispatcherTimer _intervalTimer;

        private string? _installerPath;

        private string? _releaseUrl;

        private readonly Dispatcher _dispatcher =
            Dispatcher.CurrentDispatcher;

        // Nova tentativa (sem internet, limite do GitHub, ao acordar)
        private readonly DispatcherTimer _retryTimer;

        private bool _manual;


        public UpdateStatus Status { get; private set; } =
            new UpdateStatus(UpdateState.Idle);

        public event Action<UpdateStatus>? StatusChanged;


        public static Version CurrentVersion =>
            Assembly.GetExecutingAssembly().GetName().Version
            ?? new Version(1, 0, 0);

        public static string CurrentVersionText =>
            FormatVersion(CurrentVersion);

        /// <summary>
        /// Instalado pelo instalador (Inno Setup deixa o unins000.exe
        /// na pasta). Só assim é possível se atualizar sozinho.
        /// </summary>
        public static bool IsInstalled =>
            File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

        private static string TestUrl =>
            Environment.GetEnvironmentVariable(TestUrlVariable) ?? "";


        public UpdateService()
        {
            _http =
                new HttpClient
                {
                    Timeout = TimeSpan.FromMinutes(10)
                };

            // Cliente genérico: a API do GitHub exige User-Agent
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                $"CapturaTela-Updater/{CurrentVersionText}");

            _http.DefaultRequestHeaders.Accept.ParseAdd(
                "application/vnd.github+json");

            _firstTimer =
                new DispatcherTimer { Interval = FirstCheckDelay };

            _firstTimer.Tick +=
                async (_, _) =>
                {
                    _firstTimer.Stop();
                    await CheckAsync(false);
                };

            _intervalTimer =
                new DispatcherTimer { Interval = CheckInterval };

            _intervalTimer.Tick +=
                async (_, _) => await CheckAsync(false);

            _retryTimer =
                new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };

            _retryTimer.Tick +=
                async (_, _) =>
                {
                    _retryTimer.Stop();
                    await CheckAsync(false);
                };
        }


        // =====================================================
        // INÍCIO
        // =====================================================

        public void Start()
        {
            Log("info", $"iniciado | versão {CurrentVersionText} | instalado: {IsInstalled}" +
                (TestUrl.Length > 0 ? $" | servidor de teste: {TestUrl}" : ""));

            CleanupInstalledDownloads();

            // Depois de suspender/hibernar: verifica de novo
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            _firstTimer.Start();
            _intervalTimer.Start();
        }


        /// <summary>Data e hora da última verificação que deu certo.</summary>
        public static DateTime? LastChecked =>
            SettingsService.Current.LastUpdateCheck;


        private void OnPowerModeChanged(
            object sender,
            PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume)
                return;

            // Espera a rede voltar
            _dispatcher.BeginInvoke(new Action(() => ScheduleRetry(TimeSpan.FromSeconds(30), "computador acordou")));
        }


        private void ScheduleRetry(
            TimeSpan delay,
            string reason)
        {
            _retryTimer.Stop();
            _retryTimer.Interval = delay;
            _retryTimer.Start();

            Log("info", $"nova verificação em {delay.TotalMinutes:0.#} min ({reason})");
        }


        /// <summary>
        /// Apaga instaladores que já foram instalados (o arquivo ficava
        /// ocupando ~60 MB até sair outra versão) e downloads incompletos.
        /// </summary>
        private static void CleanupInstalledDownloads()
        {
            try
            {
                if (!Directory.Exists(DownloadFolder))
                    return;

                foreach (string file in Directory.GetFiles(DownloadFolder))
                {
                    string name = Path.GetFileNameWithoutExtension(file);

                    bool partial =
                        file.EndsWith(".part", StringComparison.OrdinalIgnoreCase);

                    bool alreadyInstalled =
                        name.StartsWith(InstallerPrefix, StringComparison.OrdinalIgnoreCase) &&
                        TryParseVersion(name[InstallerPrefix.Length..], out Version fileVersion) &&
                        !IsNewer(fileVersion, CurrentVersion);

                    if (partial || alreadyInstalled)
                    {
                        TryDelete(file);
                        Log("info", $"removido: {Path.GetFileName(file)}");
                    }
                }
            }
            catch
            {
                // limpeza nunca atrapalha
            }
        }


        // =====================================================
        // VERIFICAR
        // =====================================================

        public async Task CheckAsync(
            bool byUser)
        {
            // Já baixando ou pronto: só repete o estado
            if (
                Status.State is UpdateState.Downloading
                    or UpdateState.Ready
                    or UpdateState.Checking
            )
            {
                if (byUser)
                    Publish(Status with { Manual = true });

                return;
            }

            _manual = byUser;

            Publish(new UpdateStatus(UpdateState.Checking));

            try
            {
                string url =
                    TestUrl.Length > 0
                        ? TestUrl
                        : LatestReleaseApi;

                using HttpResponseMessage response =
                    await _http.GetAsync(url);

                // O GitHub limita consultas sem login (60 por hora)
                if (
                    response.StatusCode is HttpStatusCode.TooManyRequests ||
                    response.StatusCode == HttpStatusCode.Forbidden &&
                    response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) &&
                    remaining.FirstOrDefault() == "0"
                )
                {
                    Log("aviso", "limite de consultas do GitHub atingido");

                    ScheduleRetry(TimeSpan.FromHours(1), "limite do GitHub");

                    Publish(new UpdateStatus(
                        UpdateState.Error,
                        Message: "o GitHub pediu para aguardar; nova tentativa em 1 hora"));

                    return;
                }

                // Respondeu: conta como verificação feita
                RememberCheck();

                // Repositório sem releases (ou ainda não criado)
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    Log("info", "nenhuma versão publicada");

                    Publish(new UpdateStatus(
                        UpdateState.UpToDate,
                        CurrentVersionText,
                        Message: "Nenhuma versão publicada ainda"));

                    return;
                }

                response.EnsureSuccessStatusCode();

                string json =
                    await response.Content.ReadAsStringAsync();

                ReleaseInfo? release =
                    ParseRelease(json);

                if (release == null)
                    throw new InvalidOperationException("Resposta inesperada do GitHub.");

                if (!IsNewer(release.Version, CurrentVersion))
                {
                    Log("info", $"atualizado (última: {FormatVersion(release.Version)})");

                    Publish(new UpdateStatus(
                        UpdateState.UpToDate,
                        CurrentVersionText));

                    return;
                }

                string newVersion =
                    FormatVersion(release.Version);

                Log("info", $"nova versão encontrada: {newVersion}");

                // Fora do instalador (ou release sem instalador):
                // só avisa e oferece a página de download
                _releaseUrl = release.PageUrl;

                if (!IsInstalled || release.InstallerUrl == null)
                {
                    Publish(new UpdateStatus(
                        UpdateState.AvailableManual,
                        newVersion,
                        ReleaseUrl: _releaseUrl));

                    return;
                }

                await DownloadAsync(release, newVersion);
            }
            catch (Exception ex)
            {
                Log("erro", ex.Message);

                // Sem internet (ou GitHub fora): tenta de novo em 30 min,
                // em vez de esperar o ciclo de 6 horas
                if (ex is HttpRequestException or TaskCanceledException)
                    ScheduleRetry(TimeSpan.FromMinutes(30), "sem conexão");

                Publish(new UpdateStatus(
                    UpdateState.Error,
                    Message: ShortMessage(ex)));
            }
        }


        private static void RememberCheck()
        {
            SettingsService.Current.LastUpdateCheck = DateTime.Now;
            SettingsService.Save();
        }


        // =====================================================
        // BAIXAR
        // =====================================================

        private async Task DownloadAsync(
            ReleaseInfo release,
            string version)
        {
            Directory.CreateDirectory(DownloadFolder);

            string target =
                Path.Combine(DownloadFolder, release.InstallerName!);

            // Remove instaladores antigos
            foreach (string file in Directory.GetFiles(DownloadFolder))
            {
                if (!string.Equals(file, target, StringComparison.OrdinalIgnoreCase))
                    TryDelete(file);
            }

            // Já baixado numa verificação anterior?
            if (
                File.Exists(target) &&
                release.Sha256 != null &&
                string.Equals(ComputeSha256(target), release.Sha256, StringComparison.OrdinalIgnoreCase)
            )
            {
                SetReady(target, version);
                return;
            }

            Publish(new UpdateStatus(UpdateState.Downloading, version, 0));

            string partial =
                target + ".part";

            using (HttpResponseMessage response =
                await _http.GetAsync(
                    release.InstallerUrl,
                    HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();

                long total =
                    response.Content.Headers.ContentLength
                    ?? release.InstallerSize;

                await using Stream input =
                    await response.Content.ReadAsStreamAsync();

                await using FileStream output =
                    new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None);

                byte[] buffer = new byte[81920];
                long received = 0;
                int lastPercent = -1;
                int read;

                while ((read = await input.ReadAsync(buffer)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read));

                    received += read;

                    if (total > 0)
                    {
                        int percent =
                            (int)(received * 100 / total);

                        if (percent != lastPercent)
                        {
                            lastPercent = percent;

                            Publish(new UpdateStatus(UpdateState.Downloading, version, percent));
                        }
                    }
                }
            }

            // Confere o SHA-256 informado pelo GitHub
            if (release.Sha256 != null)
            {
                string actual =
                    ComputeSha256(partial);

                if (!string.Equals(actual, release.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(partial);

                    throw new InvalidOperationException(
                        "O arquivo baixado não confere (SHA-256 diferente). Tente novamente mais tarde.");
                }
            }

            TryDelete(target);
            File.Move(partial, target);

            SetReady(target, version);
        }


        private void SetReady(
            string installerPath,
            string version)
        {
            _installerPath =
                installerPath;

            Log("info", $"versão {version} pronta para instalar");

            Publish(new UpdateStatus(UpdateState.Ready, version, ReleaseUrl: _releaseUrl));
        }


        // =====================================================
        // INSTALAR
        // =====================================================

        /// <summary>
        /// Inicia o instalador em modo silencioso. Quem chama deve
        /// encerrar o app logo em seguida.
        /// </summary>
        public bool Install(
            bool relaunch)
        {
            if (
                Status.State != UpdateState.Ready ||
                _installerPath == null ||
                !File.Exists(_installerPath)
            )
            {
                return false;
            }

            try
            {
                RememberAttempt(Status.Version ?? "");

                Log("info", $"instalando a versão {Status.Version} (reabrir: {relaunch})");

                Process.Start(
                    new ProcessStartInfo
                    {
                        FileName = _installerPath,

                        // /relaunch é lido pelo installer\CapturaTela.iss
                        Arguments =
                            "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- " +
                            $"/relaunch={(relaunch ? 1 : 0)}",

                        UseShellExecute = true
                    });

                return true;
            }
            catch (Exception ex)
            {
                Log("erro", "falha ao iniciar o instalador: " + ex.Message);

                Publish(new UpdateStatus(
                    UpdateState.Error,
                    Message: "Não foi possível iniciar o instalador."));

                return false;
            }
        }


        // =====================================================
        // ÚLTIMA TENTATIVA DE INSTALAÇÃO
        // =====================================================
        //
        // Antes de instalar, anotamos a versão esperada. Se o app
        // abrir de novo ainda na versão antiga, a instalação não
        // aconteceu — no Windows 11, quase sempre porque o Controle
        // Inteligente de Aplicativos bloqueou o instalador.

        public static (UpdateAttemptResult Result, string Version, bool SmartAppControl) CheckLastAttempt()
        {
            try
            {
                if (!File.Exists(AttemptFile))
                    return (UpdateAttemptResult.None, "", false);

                using JsonDocument document =
                    JsonDocument.Parse(File.ReadAllText(AttemptFile));

                TryDelete(AttemptFile);

                JsonElement root =
                    document.RootElement;

                string expected =
                    root.GetProperty("version").GetString() ?? "";

                DateTimeOffset at =
                    DateTimeOffset.FromUnixTimeMilliseconds(root.GetProperty("at").GetInt64());

                if (
                    expected.Length == 0 ||
                    DateTimeOffset.UtcNow - at > TimeSpan.FromDays(3) ||
                    !TryParseVersion(expected, out Version expectedVersion)
                )
                {
                    return (UpdateAttemptResult.None, "", false);
                }

                if (!IsNewer(expectedVersion, CurrentVersion))
                {
                    Log("info", $"atualização instalada: {root.GetProperty("from").GetString()} -> {CurrentVersionText}");

                    return (UpdateAttemptResult.Updated, CurrentVersionText, false);
                }

                bool sac =
                    IsSmartAppControlOn();

                Log("aviso", $"a instalação da versão {expected} não aconteceu; continua na {CurrentVersionText} | Controle Inteligente de Aplicativos ligado: {sac}");

                return (UpdateAttemptResult.Blocked, expected, sac);
            }
            catch
            {
                return (UpdateAttemptResult.None, "", false);
            }
        }


        private static void RememberAttempt(
            string version)
        {
            try
            {
                Directory.CreateDirectory(DataFolder);

                File.WriteAllText(
                    AttemptFile,
                    JsonSerializer.Serialize(new
                    {
                        version,
                        from = CurrentVersionText,
                        at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    }));
            }
            catch
            {
                // não pode atrapalhar a instalação
            }
        }


        private static bool IsSmartAppControlOn()
        {
            try
            {
                using RegistryKey? key =
                    Registry.LocalMachine.OpenSubKey(
                        @"SYSTEM\CurrentControlSet\Control\CI\Policy");

                return key?.GetValue("VerifiedAndReputablePolicyState") is int value && value == 1;
            }
            catch
            {
                return false;
            }
        }


        // =====================================================
        // LEITURA DA RELEASE
        // =====================================================

        private sealed record ReleaseInfo(
            Version Version,
            string? InstallerName,
            string? InstallerUrl,
            long InstallerSize,
            string? Sha256)
        {
            /// <summary>Página da versão no GitHub (notas, "o que há de novo").</summary>
            public string? PageUrl { get; init; }
        }


        private static ReleaseInfo? ParseRelease(
            string json)
        {
            using JsonDocument document =
                JsonDocument.Parse(json);

            JsonElement root =
                document.RootElement;

            if (
                !root.TryGetProperty("tag_name", out JsonElement tag) ||
                !TryParseVersion(tag.GetString() ?? "", out Version version)
            )
            {
                return null;
            }

            string? pageUrl =
                root.TryGetProperty("html_url", out JsonElement html) && html.ValueKind == JsonValueKind.String
                    ? html.GetString()
                    : null;

            if (
                root.TryGetProperty("draft", out JsonElement draft) && draft.GetBoolean() ||
                root.TryGetProperty("prerelease", out JsonElement pre) && pre.GetBoolean()
            )
            {
                return null;
            }

            if (root.TryGetProperty("assets", out JsonElement assets))
            {
                foreach (JsonElement asset in assets.EnumerateArray())
                {
                    string name =
                        asset.GetProperty("name").GetString() ?? "";

                    if (
                        !name.StartsWith(InstallerPrefix, StringComparison.OrdinalIgnoreCase) ||
                        !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        continue;
                    }

                    // "digest": "sha256:abc..." (quando o GitHub informa)
                    string? sha256 = null;

                    if (
                        asset.TryGetProperty("digest", out JsonElement digest) &&
                        digest.ValueKind == JsonValueKind.String &&
                        digest.GetString() is string value &&
                        value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        sha256 = value["sha256:".Length..];
                    }

                    return new ReleaseInfo(
                        version,
                        Path.GetFileName(name),
                        asset.GetProperty("browser_download_url").GetString(),
                        asset.TryGetProperty("size", out JsonElement size) ? size.GetInt64() : 0,
                        sha256)
                    {
                        PageUrl = pageUrl
                    };
                }
            }

            return new ReleaseInfo(version, null, null, 0, null) { PageUrl = pageUrl };
        }


        // =====================================================
        // VERSÕES
        // =====================================================

        private static bool TryParseVersion(
            string text,
            out Version version)
        {
            string clean =
                text.Trim().TrimStart('v', 'V');

            // Ignora sufixos como "-beta"
            int dash = clean.IndexOf('-');

            if (dash >= 0)
                clean = clean[..dash];

            if (!clean.Contains('.'))
                clean += ".0";

            if (Version.TryParse(clean, out Version? parsed))
            {
                version = parsed;
                return true;
            }

            version = new Version(0, 0);
            return false;
        }


        // Compara só major.minor.patch
        private static bool IsNewer(
            Version candidate,
            Version current)
        {
            int[] a = { candidate.Major, Math.Max(candidate.Minor, 0), Math.Max(candidate.Build, 0) };
            int[] b = { current.Major, Math.Max(current.Minor, 0), Math.Max(current.Build, 0) };

            for (int i = 0; i < 3; i++)
            {
                if (a[i] != b[i])
                    return a[i] > b[i];
            }

            return false;
        }


        private static string FormatVersion(
            Version version)
        {
            return $"{version.Major}.{Math.Max(version.Minor, 0)}.{Math.Max(version.Build, 0)}";
        }


        // =====================================================
        // AUXILIARES
        // =====================================================

        private void Publish(
            UpdateStatus status)
        {
            Status =
                status with { Manual = status.Manual || _manual };

            StatusChanged?.Invoke(Status);
        }


        private static string ComputeSha256(
            string path)
        {
            using FileStream stream =
                File.OpenRead(path);

            return Convert.ToHexString(SHA256.HashData(stream));
        }


        private static string ShortMessage(
            Exception ex)
        {
            return ex switch
            {
                HttpRequestException => "sem conexão com o GitHub",
                TaskCanceledException => "o GitHub demorou para responder",
                _ => ex.Message.Length > 160 ? ex.Message[..160] + "…" : ex.Message
            };
        }


        private static void TryDelete(
            string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // arquivo em uso: fica para a próxima
            }
        }


        private static void Log(
            string level,
            string message)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);

                if (
                    File.Exists(LogFile) &&
                    new FileInfo(LogFile).Length > 512 * 1024
                )
                {
                    File.Move(LogFile, LogFile + ".1", true);
                }

                // Arquivo antigo sem a marcação UTF-8: regrava com ela
                if (File.Exists(LogFile))
                {
                    byte[] head = new byte[3];
                    int read;

                    using (FileStream probe = File.OpenRead(LogFile))
                        read = probe.Read(head, 0, 3);

                    if (!(read == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF))
                        File.WriteAllText(LogFile, File.ReadAllText(LogFile, Encoding.UTF8), new UTF8Encoding(true));
                }

                // Encoding.UTF8 grava a marcação (BOM) ao criar o arquivo
                File.AppendAllText(
                    LogFile,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
            catch
            {
                // registro não pode atrapalhar o app
            }
        }


        public void Dispose()
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;

            _firstTimer.Stop();
            _intervalTimer.Stop();
            _retryTimer.Stop();
            _http.Dispose();
        }
    }
}
