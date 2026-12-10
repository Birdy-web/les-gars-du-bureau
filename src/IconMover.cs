using System.Runtime.InteropServices;
using System.Text;

namespace Ouvrier;

/// <summary>
/// Déplace réellement les icônes du bureau (LVM_SETITEMPOSITION32 dans le ListView d'explorer).
/// Chaque déplacement passe par un <see cref="IconHandle"/> qui sait remettre l'icône à sa place.
/// </summary>
static class IconMover
{
    const uint LVM_FIRST = 0x1000;
    const uint LVM_GETITEMCOUNT = LVM_FIRST + 4;
    const uint LVM_GETITEMPOSITION = LVM_FIRST + 16;
    const uint LVM_SETITEMPOSITION32 = LVM_FIRST + 49;
    const uint LVM_SETEXTENDEDLISTVIEWSTYLE = LVM_FIRST + 54;
    const uint LVM_GETEXTENDEDLISTVIEWSTYLE = LVM_FIRST + 55;
    const uint LVM_GETITEMTEXTW = LVM_FIRST + 115;
    const uint LVM_GETITEMSPACING = LVM_FIRST + 51;
    const int LVS_EX_SNAPTOGRID = 0x80000;
    const int LVS_AUTOARRANGE = 0x100;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);

    static IntPtr lv, proc, mem;
    static int activeHandles;
    static bool snapWasOn;
    public static readonly List<IconHandle> Live = new();

    static bool Ensure()
    {
        var l = DesktopIcons.ListView;
        if (l == IntPtr.Zero) return false;
        if (l != lv || proc == IntPtr.Zero)
        {
            Close();
            lv = l;
            Native.GetWindowThreadProcessId(lv, out uint pid);
            proc = Native.OpenProcess(0x0008 | 0x0010 | 0x0020, false, pid);
            if (proc == IntPtr.Zero) return false;
            mem = Native.VirtualAllocEx(proc, IntPtr.Zero, (UIntPtr)4096, 0x3000, 0x04);
        }
        return mem != IntPtr.Zero;
    }

    public static void Close()
    {
        if (proc != IntPtr.Zero)
        {
            if (mem != IntPtr.Zero) Native.VirtualFreeEx(proc, mem, UIntPtr.Zero, 0x8000);
            Native.CloseHandle(proc);
        }
        proc = mem = IntPtr.Zero;
    }

    static long Send(uint msg, long w, IntPtr l)
    {
        Native.SendMessageTimeout(lv, msg, new IntPtr(w), l, 0x2 | 0x1, 300, out var r);
        return r.ToInt64();
    }

    /// <summary>Les icônes ne peuvent pas bouger si "Organisation automatique" est active.</summary>
    public static bool CanMove => Ensure() && (GetWindowLongPtr(lv, -16).ToInt64() & LVS_AUTOARRANGE) == 0;

    public static string GetText(int i)
    {
        if (!Ensure()) return null;
        var item = new byte[88];
        BitConverter.TryWriteBytes(item.AsSpan(0, 4), 0x1u);
        BitConverter.TryWriteBytes(item.AsSpan(4, 4), i);
        BitConverter.TryWriteBytes(item.AsSpan(24, 8), (mem + 1024).ToInt64());
        BitConverter.TryWriteBytes(item.AsSpan(32, 4), 255);
        Native.WriteProcessMemory(proc, mem + 128, item, item.Length, out _);
        long len = Send(LVM_GETITEMTEXTW, i, mem + 128);
        var text = new byte[520];
        Native.ReadProcessMemory(proc, mem + 1024, text, text.Length, out _);
        return Encoding.Unicode.GetString(text, 0, (int)Math.Clamp(len, 0, 255) * 2);
    }

    public static int Find(string name, int hint)
    {
        if (!Ensure()) return -1;
        if (hint >= 0 && GetText(hint) == name) return hint;
        long n = Send(LVM_GETITEMCOUNT, 0, IntPtr.Zero);
        for (int i = 0; i < n && i < 512; i++) if (GetText(i) == name) return i;
        return -1;
    }

    public static bool TryGetPos(int i, out Point p)
    {
        p = default;
        if (!Ensure()) return false;
        if (Send(LVM_GETITEMPOSITION, i, mem) == 0) return false;
        var b = new byte[8];
        Native.ReadProcessMemory(proc, mem, b, 8, out _);
        p = new Point(BitConverter.ToInt32(b, 0), BitConverter.ToInt32(b, 4));
        return true;
    }

    public static void SetPos(int i, Point p)
    {
        if (!Ensure()) return;
        var b = new byte[8];
        BitConverter.TryWriteBytes(b.AsSpan(0, 4), p.X);
        BitConverter.TryWriteBytes(b.AsSpan(4, 4), p.Y);
        Native.WriteProcessMemory(proc, mem + 64, b, 8, out _);
        Send(LVM_SETITEMPOSITION32, i, mem + 64);
    }

    static string GridFlagPath => Brand.DataFile("grid-off.flag");

    // "Aligner sur la grille" rangerait l'icône de case en case (et bousculerait ses voisines) : on le coupe
    // tant qu'une icône est tenue, et on le remet dès que la dernière est lâchée (elle se ré-aimante alors à la grille).
    internal static void Acquire()
    {
        if (activeHandles++ > 0) return;
        snapWasOn = DesktopView.SnapToGrid == true && DesktopView.SetSnapToGrid(false);
        if (snapWasOn) try { File.WriteAllText(GridFlagPath, "1"); } catch { }
    }

    internal static void Release()
    {
        if (--activeHandles > 0) return;
        activeHandles = 0;
        if (snapWasOn) { DesktopView.SetSnapToGrid(true); try { File.Delete(GridFlagPath); } catch { } }
        snapWasOn = false;
    }

    /// <summary>Si l'appli s'est arrêtée net pendant un transport, l'alignement sur la grille est resté coupé : on le remet.</summary>
    public static void RecoverGrid()
    {
        if (!File.Exists(GridFlagPath)) return;
        if (DesktopView.SetSnapToGrid(true)) try { File.Delete(GridFlagPath); } catch { }
    }
    public static void RestoreAll()
    {
        foreach (var h in Live.ToList()) h.Restore();
    }

    /// <summary>Propriétaire des prochaines icônes empruntées (l'ouvrier qui agit en ce moment).</summary>
    public static object Owner;

    /// <summary>Remet en place les icônes empruntées par <paramref name="owner"/> seulement.</summary>
    public static void RestoreOwned(object owner)
    {
        foreach (var h in Live.Where(h => h.Owner == owner).ToList()) h.Restore();
    }

    /// <summary>Pas de la grille des icônes (px écran), ou vide si inconnu.</summary>
    public static Size Spacing()
    {
        if (!Ensure()) return Size.Empty;
        long r = Send(LVM_GETITEMSPACING, 0, IntPtr.Zero);
        return new Size((int)(r & 0xFFFF), (int)((r >> 16) & 0xFFFF));
    }

    // ---- photo de la disposition des icônes (filet de sécurité) ----
    static string LayoutPath => Brand.DataFile("layout.txt");
    public static bool HasLayout => File.Exists(LayoutPath);
    public static DateTime LayoutDate => File.GetLastWriteTime(LayoutPath);

    /// <summary>Note la place de toutes les icônes (une icône en cours de déplacement compte pour sa vraie place).</summary>
    public static int SaveLayout()
    {
        if (!Ensure()) return 0;
        long n = Send(LVM_GETITEMCOUNT, 0, IntPtr.Zero);
        var lines = new List<string>();
        for (int i = 0; i < n && i < 512; i++)
        {
            var name = GetText(i);
            if (string.IsNullOrEmpty(name) || !TryGetPos(i, out var p)) continue;
            var h = Live.FirstOrDefault(x => x.Name == name);
            if (h != null) p = h.OrigPos;
            lines.Add($"{name}\t{p.X}\t{p.Y}");
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath));
            File.WriteAllLines(LayoutPath, lines);
        }
        catch { return 0; }
        return lines.Count;
    }

    /// <summary>Remet chaque icône à la place notée sur la photo. Renvoie le nombre d'icônes déplacées.</summary>
    public static int RestoreLayout()
    {
        RestoreAll();
        if (!HasLayout || !Ensure()) return 0;
        var want = new Dictionary<string, Point>();
        try
        {
            foreach (var line in File.ReadAllLines(LayoutPath))
            {
                var p = line.Split('\t');
                if (p.Length >= 3 && int.TryParse(p[^2], out int x) && int.TryParse(p[^1], out int y))
                    want[string.Join("\t", p[..^2])] = new Point(x, y);
            }
        }
        catch { return 0; }
        int moved = 0;
        long n = Send(LVM_GETITEMCOUNT, 0, IntPtr.Zero);
        Acquire();
        for (int i = 0; i < n && i < 512; i++)
        {
            var name = GetText(i);
            if (name == null || !want.TryGetValue(name, out var to) || !TryGetPos(i, out var at) || at == to) continue;
            SetPos(i, to);
            moved++;
        }
        Release();
        return moved;
    }

    // ---- registre des déménagements définitifs (pour pouvoir tout remettre comme avant) ----
    static string LedgerPath => Brand.DataFile("moved.txt");
    static Dictionary<string, Point> ledger;

    static Dictionary<string, Point> Ledger
    {
        get
        {
            if (ledger != null) return ledger;
            ledger = new();
            try
            {
                foreach (var line in File.ReadAllLines(LedgerPath))
                {
                    var p = line.Split('\t');
                    if (p.Length >= 3 && int.TryParse(p[^2], out int x) && int.TryParse(p[^1], out int y))
                        ledger[string.Join("\t", p[..^2])] = new Point(x, y);
                }
            }
            catch { }
            return ledger;
        }
    }

    static void SaveLedger()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LedgerPath));
            File.WriteAllLines(LedgerPath, Ledger.Select(kv => $"{kv.Key}\t{kv.Value.X}\t{kv.Value.Y}"));
        }
        catch { }
    }

    /// <summary>Nombre d'icônes qu'il a déménagées pour de bon.</summary>
    public static int MovedCount => Ledger.Count;

    /// <summary>Note la position d'origine d'une icône (seulement la première fois).</summary>
    internal static void Remember(string name, Point orig)
    {
        if (Ledger.ContainsKey(name)) return;
        Ledger[name] = orig;
        SaveLedger();
    }

    /// <summary>Remet toutes les icônes déménagées pour de bon à leur place d'origine.</summary>
    public static int UndoMoves()
    {
        RestoreAll();
        if (Ledger.Count == 0 || !Ensure()) return 0;
        int n = 0;
        Acquire();
        foreach (var (name, p) in Ledger.ToList())
        {
            int i = Find(name, -1);
            if (i >= 0) { SetPos(i, p); n++; }
        }
        Release();
        Ledger.Clear();
        SaveLedger();
        return n;
    }
}

/// <summary>Une icône "empruntée" : on la déplace pour de vrai, au pixel près, puis on la rend ou on la pose.</summary>
class IconHandle
{
    public readonly string Name;
    int index;
    readonly Point orig;
    public readonly RectangleF OrigGlyph;
    Point lastOffset;
    bool done;
    /// <summary>Position d'origine (repère du ListView).</summary>
    public Point OrigPos => orig;
    /// <summary>Qui tient l'icône (un ouvrier, une bagarre…).</summary>
    public object Owner = IconMover.Owner;
    /// <summary>Petit mouvement (coup de marteau, balai, hamac) : l'icône revient toujours à sa place.</summary>
    public bool Light;

    IconHandle(string name, int index, Point orig, RectangleF glyph)
    {
        Name = name; this.index = index; this.orig = orig; OrigGlyph = glyph;
        IconMover.Acquire();
        IconMover.Live.Add(this);
    }

    public static IconHandle Grab(DesktopIcon icon)
    {
        if (icon == null || !IconMover.CanMove) return null;
        if (IconMover.Live.Any(h => h.Name == icon.Name)) return null;
        int i = IconMover.Find(icon.Name, icon.Index);
        if (i < 0 || !IconMover.TryGetPos(i, out var p)) return null;
        return new IconHandle(icon.Name, i, p, icon.Glyph);
    }

    /// <summary>Rectangle actuel de l'image de l'icône (écran).</summary>
    public RectangleF Glyph => new(OrigGlyph.X + lastOffset.X, OrigGlyph.Y + lastOffset.Y, OrigGlyph.Width, OrigGlyph.Height);

    public void Offset(float dx, float dy)
    {
        if (done) return;
        var o = new Point((int)MathF.Round(dx), (int)MathF.Round(dy));
        if (o == lastOffset) return;
        lastOffset = o;
        IconMover.SetPos(index, new Point(orig.X + o.X, orig.Y + o.Y));
    }

    /// <summary>Place le centre de l'image de l'icône sur un point écran.</summary>
    public void CenterAt(PointF c) => Offset(c.X - (OrigGlyph.X + OrigGlyph.Width / 2), c.Y - (OrigGlyph.Y + OrigGlyph.Height / 2));

    public void Restore()
    {
        if (done) return;
        done = true;
        if (lastOffset != Point.Empty)
        {
            IconMover.SetPos(index, orig);
            // explorer peut rater un message quand il est occupé : on vérifie, et on recommence une fois
            if (IconMover.TryGetPos(index, out var p) && p != orig) IconMover.SetPos(index, orig);
        }
        IconMover.Live.Remove(this);
        IconMover.Release();
    }

    /// <summary>Laisse l'icône là où elle est (déménagement définitif, noté dans le registre).</summary>
    public void Commit()
    {
        if (done) return;
        done = true;
        IconMover.Live.Remove(this);
        if (lastOffset != Point.Empty) IconMover.Remember(Name, orig);
        IconMover.Release();
    }
}