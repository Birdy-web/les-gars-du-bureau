using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ouvrier;

/// <summary>
/// Mises à jour automatiques : une minute après le démarrage puis toutes les 6 heures, on regarde la dernière
/// version publiée sur GitHub. Si elle est plus récente, on télécharge son setup (empreinte SHA-256 vérifiée),
/// l'équipe rentre proprement, le setup s'installe sans fenêtre et la relance.
/// Seulement pour la version installée (pas pendant le développement) et si le réglage est actif.
/// </summary>
static class Updater
{
    public const string Repo = "Birdy-web/les-gars-du-bureau";
    public const string RepoUrl = "https://github.com/" + Repo;
    const string Api = "https://api.github.com/repos/" + Repo + "/releases/latest";
    const string AssetName = Brand.Id + "-Setup.exe";
    static readonly TimeSpan Every = TimeSpan.FromHours(6);

    static float wait = 60;
    static bool busy;
    static readonly HttpClient http = MakeClient();

    /// <summary>Dernier résultat, affiché dans les Réglages.</summary>
    public static string Status { get; private set; } = "Pas encore vérifié";
    public static bool Busy => busy;

    static string Dir => Path.Combine(Path.GetTempPath(), Brand.Id + "-update");

    static HttpClient MakeClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd(Brand.Id + "-Updater/" + Installer.Version);
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    /// <summary>Appelé à chaque image avec le temps réellement écoulé.</summary>
    public static void Tick(App app, float real)
    {
        if (busy || !app.Cfg.AutoUpdate) return;
        wait -= real;
        if (wait > 0) return;
        wait = (float)Every.TotalSeconds;
        if (!Installer.RunningInstalled) { Status = "Version de développement : pas de mise à jour automatique"; return; }
        _ = Check(app, manual: false);
    }

    /// <summary>Vérifie (et installe) tout de suite.</summary>
    public static Task CheckNow(App app) => busy ? Task.CompletedTask : Check(app, manual: true);

    static async Task Check(App app, bool manual)
    {
        busy = true;
        try
        {
            Status = "Recherche d'une nouvelle version…";
            using var doc = JsonDocument.Parse(await http.GetStringAsync(Api));
            var root = doc.RootElement;
            string tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!System.Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) throw new Exception("version illisible : " + tag);
            var current = System.Version.Parse(Installer.Version);
            if (latest <= current) { Status = $"À jour (v{Installer.Version}) — vérifié à {DateTime.Now:HH:mm}"; return; }

            JsonElement asset = default;
            foreach (var a in root.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("name").GetString() == AssetName) { asset = a; break; }
            if (asset.ValueKind != JsonValueKind.Object) throw new Exception("pas de setup dans la version " + tag);
            string url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (!url.StartsWith(RepoUrl + "/releases/download/", StringComparison.Ordinal)) throw new Exception("adresse de téléchargement inattendue");
            long size = asset.GetProperty("size").GetInt64();
            string digest = asset.TryGetProperty("digest", out var dg) ? dg.GetString() : null; // « sha256:… »

            if (!Installer.RunningInstalled) { Status = $"v{latest.ToString(3)} disponible (version de développement : rien d'installé)"; return; }
            if (!manual && !app.Cfg.AutoUpdate) return;

            Status = $"Téléchargement de la v{latest.ToString(3)}…";
            Directory.CreateDirectory(Dir);
            string file = Path.Combine(Dir, AssetName);
            await using (var src = await http.GetStreamAsync(url))
            await using (var dst = File.Create(file))
                await src.CopyToAsync(dst);
            if (new FileInfo(file).Length != size) throw new Exception("téléchargement incomplet");
            if (digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                string got = await Task.Run(() => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));
                if (!got.Equals(digest[7..], StringComparison.OrdinalIgnoreCase)) { File.Delete(file); throw new Exception("empreinte SHA-256 différente"); }
            }

            Log($"v{latest.ToString(3)} téléchargée, installation");
            Status = $"Installation de la v{latest.ToString(3)}…";
            app.Tip("Nouvelle version " + latest.ToString(3), "L'équipe rentre deux secondes, le temps de se mettre à jour.");
            await Task.Delay(2500);
            Process.Start(new ProcessStartInfo(file, "--update") { UseShellExecute = false, WorkingDirectory = Dir });
            app.Quit();
        }
        catch (Exception ex)
        {
            Status = "Échec de la vérification : " + ex.Message;
            Log(Status);
            wait = 3600; // on réessaie dans une heure
        }
        finally { busy = false; }
    }

    /// <summary>Retire le setup téléchargé une fois la mise à jour faite.</summary>
    public static void Cleanup()
    {
        try
        {
            if (Directory.Exists(Dir) && !(Environment.ProcessPath ?? "").StartsWith(Dir, StringComparison.OrdinalIgnoreCase))
                Directory.Delete(Dir, true);
        }
        catch { }
    }

    public static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(Brand.DataDir);
            File.AppendAllText(Brand.DataFile("update.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}\n");
        }
        catch { }
    }
}
