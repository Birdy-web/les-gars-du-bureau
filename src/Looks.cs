using System.Globalization;

namespace Ouvrier;

/// <summary>Caractère d'un ouvrier : change ce qu'il a envie de faire.</summary>
enum Mood { Equilibre, Bosseur, Flemmard, Bagarreur, Bavard }

/// <summary>Personnalisation des ouvriers : couleurs (avec leurs nuances), accessoires, caractère ; sauvée dans team.ini.</summary>
partial class Look
{
    public static readonly (Mood Mood, string Label, string Help)[] Moods =
    {
        (Mood.Equilibre, "Équilibré", "Un peu de tout : du boulot, des pauses, parfois une bêtise."),
        (Mood.Bosseur, "Bosseur", "Répare, balaie et range sans arrêt. Les pauses, c'est pour les autres."),
        (Mood.Flemmard, "Flemmard", "Pauses, siestes, hamac… il travaille quand il n'a plus le choix."),
        (Mood.Bagarreur, "Bagarreur", "Cherche la bagarre et s'énerve vite quand on le lance."),
        (Mood.Bavard, "Bavard", "Toujours une histoire à raconter à son collègue."),
    };

    /// <summary>Parties dont on choisit la couleur (les nuances sont calculées).</summary>
    public static readonly (string Part, string Label)[] Parts =
    {
        ("cap", "Casquette"), ("shirt", "T-shirt"), ("overall", "Salopette"), ("boot", "Bottes"),
        ("box", "Caisse à outils"), ("skin", "Peau"), ("hair", "Cheveux"),
    };

    public static Look ByKey(string key) => key == Momo.Key ? Momo : Gege;
    public static Look Default(string key) => key == "Momo" ? DefaultMomo() : DefaultGege();

    public Color Get(string part) => part switch
    {
        "cap" => Cap, "shirt" => Shirt, "overall" => Overall, "boot" => Boot, "box" => Box, "skin" => Skin, "hair" => Hair, _ => Color.Gray,
    };

    public void Set(string part, Color c)
    {
        c = Color.FromArgb(255, c);
        switch (part)
        {
            case "cap": Cap = c; CapShade = Shade(c, 0.78f); CapLight = Mix(c, Color.White, 0.45f); break;
            case "shirt": Shirt = c; break;
            case "overall": Overall = c; OverallDark = Shade(c, 0.7f); Cuff = Mix(c, Color.White, 0.4f); break;
            case "boot": Boot = c; break;
            case "box": Box = c; BoxDark = Shade(c, 0.7f); break;
            case "skin": Skin = c; SkinShade = Shade(c, 0.85f); break;
            case "hair": Hair = c; break;
        }
    }

    public void CopyFrom(Look o)
    {
        Name = o.Name;
        Skin = o.Skin; SkinShade = o.SkinShade; Hair = o.Hair; Cap = o.Cap; CapShade = o.CapShade; CapLight = o.CapLight;
        Shirt = o.Shirt; Overall = o.Overall; OverallDark = o.OverallDark; Cuff = o.Cuff; Boot = o.Boot; Box = o.Box; BoxDark = o.BoxDark;
        Mustache = o.Mustache; Glasses = o.Glasses; Mood = o.Mood;
    }

    /// <summary>Tenue au hasard (couleurs vives, peau et cheveux plausibles).</summary>
    public void Randomize(Random r)
    {
        Color Vivid() => FromHsv(r.Next(360), 0.55f + (float)r.NextDouble() * 0.4f, 0.75f + (float)r.NextDouble() * 0.25f);
        Set("cap", Vivid()); Set("shirt", Vivid()); Set("overall", Vivid()); Set("box", Vivid());
        Set("boot", FromHsv(r.Next(20, 45), 0.5f + (float)r.NextDouble() * 0.4f, 0.5f + (float)r.NextDouble() * 0.45f));
        var skins = new[] { Color.FromArgb(250, 214, 178), Color.FromArgb(250, 206, 164), Color.FromArgb(226, 176, 132), Color.FromArgb(198, 142, 100), Color.FromArgb(160, 108, 72), Color.FromArgb(116, 76, 50) };
        var hairs = new[] { Color.FromArgb(34, 26, 22), Color.FromArgb(74, 44, 26), Color.FromArgb(130, 84, 40), Color.FromArgb(210, 160, 70), Color.FromArgb(170, 60, 30), Color.FromArgb(160, 160, 165) };
        Set("skin", skins[r.Next(skins.Length)]);
        Set("hair", hairs[r.Next(hairs.Length)]);
        Mustache = r.NextDouble() < 0.4;
        Glasses = r.NextDouble() < 0.3;
    }

    public static Color Shade(Color c, float k) => Color.FromArgb(c.A, (int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
    public static Color Mix(Color a, Color b, float k) =>
        Color.FromArgb(255, (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));

    static Color FromHsv(float h, float s, float v)
    {
        float c = v * s, x = c * (1 - MathF.Abs(h / 60f % 2 - 1)), m = v - c;
        var (r, g, b) = h < 60 ? (c, x, 0f) : h < 120 ? (x, c, 0f) : h < 180 ? (0f, c, x) : h < 240 ? (0f, x, c) : h < 300 ? (x, 0f, c) : (c, 0f, x);
        return Color.FromArgb(255, (int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    // ---------------- team.ini ----------------
    static string FilePath => Brand.DataFile("team.ini");
    static string Id(Look l) => l == Momo ? "momo" : "gege";

    /// <summary>Applique la personnalisation enregistrée (à appeler avant de créer les ouvriers).</summary>
    public static void LoadAll()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var kv = line.Split('=', 2);
                var k = kv[0].Split('.', 2);
                if (kv.Length != 2 || k.Length != 2) continue;
                var l = k[0] == "momo" ? Momo : k[0] == "gege" ? Gege : null;
                if (l == null) continue;
                string v = kv[1].Trim();
                switch (k[1])
                {
                    case "name": if (v.Length > 0) l.Name = v.Length > 16 ? v[..16] : v; break;
                    case "mustache": l.Mustache = v == "1"; break;
                    case "glasses": l.Glasses = v == "1"; break;
                    case "mood": if (Enum.TryParse<Mood>(v, out var m)) l.Mood = m; break;
                    default:
                        if (Parts.Any(p => p.Part == k[1]) && int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                            l.Set(k[1], Color.FromArgb(rgb));
                        break;
                }
            }
        }
        catch { }
    }

    public static void SaveAll()
    {
        try
        {
            var lines = new List<string>();
            foreach (var l in new[] { Gege, Momo })
            {
                string id = Id(l);
                lines.Add($"{id}.name={l.Name}");
                foreach (var (part, _) in Parts) lines.Add($"{id}.{part}={l.Get(part).ToArgb() & 0xFFFFFF:X6}");
                lines.Add($"{id}.mustache={(l.Mustache ? 1 : 0)}");
                lines.Add($"{id}.glasses={(l.Glasses ? 1 : 0)}");
                lines.Add($"{id}.mood={l.Mood}");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllLines(FilePath, lines);
        }
        catch { }
    }
}
