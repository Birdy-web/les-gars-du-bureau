using System.Globalization;

namespace Ouvrier;

/// <summary>Compteurs du rapport de chantier (aujourd'hui et depuis le début), sauvés dans stats.ini.</summary>
class Stats
{
    static string FilePath => Brand.DataFile("stats.ini");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Lignes du rapport, dans l'ordre d'affichage.</summary>
    public static readonly string[] Keys =
    {
        "réparations", "dégâts réparés", "chantiers", "icônes déménagées", "pauses", "siestes",
        "discussions", "bagarres gagnées", "tirs réussis", "icônes reçues", "vols planés", "coups de pied",
        "icônes poussées", "voyages en télescopique", "buts marqués", "matchs gagnés", "jongles", "retournés", "plaqués au bord", "mètres parcourus",
    };

    readonly Dictionary<string, double> total = new(), today = new();
    DateTime day = DateTime.Today;
    bool dirty;
    float saveT;

    public static Stats Load()
    {
        var s = new Stats();
        try
        {
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var kv = line.Split('=', 2);
                if (kv.Length != 2) continue;
                if (kv[0] == "day") { if (DateTime.TryParse(kv[1], Inv, DateTimeStyles.None, out var d)) s.day = d; continue; }
                if (!double.TryParse(kv[1], NumberStyles.Float, Inv, out var v)) continue;
                if (kv[0].StartsWith("jour|")) s.today[kv[0][5..]] = v; else s.total[kv[0]] = v;
            }
        }
        catch { }
        s.Roll();
        return s;
    }

    void Roll()
    {
        if (day == DateTime.Today) return;
        day = DateTime.Today;
        today.Clear();
        dirty = true;
    }

    public void Add(string who, string what, double n = 1)
    {
        Roll();
        string k = who + "|" + what;
        total[k] = total.GetValueOrDefault(k) + n;
        today[k] = today.GetValueOrDefault(k) + n;
        dirty = true;
    }

    public double Get(string who, string what, bool onlyToday) => (onlyToday ? today : total).GetValueOrDefault(who + "|" + what);

    public void Tick(float dt)
    {
        saveT += dt;
        if (saveT >= 120) { saveT = 0; Save(); }
    }

    public void Save()
    {
        if (!dirty) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var lines = new List<string> { "day=" + day.ToString("yyyy-MM-dd", Inv) };
            lines.AddRange(total.Select(kv => $"{kv.Key}={kv.Value.ToString("0.##", Inv)}"));
            lines.AddRange(today.Select(kv => $"jour|{kv.Key}={kv.Value.ToString("0.##", Inv)}"));
            File.WriteAllLines(FilePath, lines);
            dirty = false;
        }
        catch { }
    }

    /// <summary>Le rapport, en texte à colonnes (police à chasse fixe).</summary>
    public string Report(IReadOnlyList<string> names)
    {
        Roll();
        var sb = new System.Text.StringBuilder();
        foreach (var (title, onlyToday) in new[] { ($"AUJOURD'HUI ({DateTime.Today:dd/MM/yyyy})", true), ("DEPUIS LE DÉBUT", false) })
        {
            sb.AppendLine(title);
            sb.Append("".PadRight(22));
            foreach (var n in names) sb.Append(n.PadLeft(10));
            sb.AppendLine();
            foreach (var k in Keys)
            {
                var vals = names.Select(n => Get(n, k, onlyToday)).ToList();
                if (vals.All(v => v == 0)) continue;
                string label = char.ToUpper(k[0]) + k[1..];
                sb.Append(("  " + label).PadRight(22));
                foreach (var v in vals) sb.Append((k == "mètres parcourus" ? v.ToString("0", CultureInfo.CurrentCulture) : v.ToString("0")).PadLeft(10));
                sb.AppendLine();
            }
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }
}
