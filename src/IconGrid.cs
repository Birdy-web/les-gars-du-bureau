namespace Ouvrier;

/// <summary>
/// Grille des cases du bureau : pas du ListView (LVM_GETITEMSPACING) calé sur la position des icônes existantes.
/// Tout est en coordonnées écran, sur le centre de l'image des icônes.
/// </summary>
class IconGrid
{
    public readonly float CX, CY, OX, OY;
    readonly List<(string Name, PointF C)> icons;

    IconGrid(float cx, float cy, float ox, float oy, List<(string, PointF)> icons)
    {
        CX = cx; CY = cy; OX = ox; OY = oy; this.icons = icons;
    }

    public static IconGrid Build(IReadOnlyList<DesktopIcon> list)
    {
        if (list.Count == 0) return null;
        var sp = IconMover.Spacing();
        if (sp.Width < 24 || sp.Height < 24) return null;
        var cs = list.Select(i => (i.Name, Worker.Center(i.Glyph))).ToList();
        return new IconGrid(sp.Width, sp.Height, Residue(cs.Select(c => c.Item2.X), sp.Width), Residue(cs.Select(c => c.Item2.Y), sp.Height), cs);
    }

    /// <summary>Décalage de grille le plus fréquent parmi les icônes (à 0,5 px près).</summary>
    static float Residue(IEnumerable<float> v, float step) =>
        v.Select(x => MathF.Round((x % step + step) % step * 2) / 2)
         .GroupBy(r => r).OrderByDescending(g => g.Count()).First().Key;

    public PointF Snap(PointF p) => new(OX + MathF.Round((p.X - OX) / CX) * CX, OY + MathF.Round((p.Y - OY) / CY) * CY);

    public PointF Cell(PointF from, int di, int dj)
    {
        var s = Snap(from);
        return new PointF(s.X + di * CX, s.Y + dj * CY);
    }

    /// <summary>Case réservée (la benne à gravats y est posée) : aucune icône n'y atterrit.</summary>
    public static PointF? Reserved;

    /// <summary>Cases interdites pour un moment (le terrain de foot pendant un match).</summary>
    public static Func<PointF, bool> Blocked;

    /// <summary>Une icône (autre que <paramref name="except"/>) occupe déjà cette case, ou elle est réservée.</summary>
    public bool Occupied(PointF c, string except = null, bool reserved = true) =>
        reserved && Reserved is PointF r && MathF.Abs(r.X - c.X) < CX * 0.8f && MathF.Abs(r.Y - c.Y) < CY * 0.8f ||
        reserved && Blocked != null && Blocked(c) ||
        icons.Any(i => i.Name != except && MathF.Abs(i.C.X - c.X) < CX * 0.8f && MathF.Abs(i.C.Y - c.Y) < CY * 0.8f);

    /// <summary>Nombre d'icônes dans les cases voisines.</summary>
    public int Neighbors(PointF c, string except = null) =>
        icons.Count(i => i.Name != except && MathF.Abs(i.C.X - c.X) < CX * 1.3f && MathF.Abs(i.C.Y - c.Y) < CY * 1.3f);

    /// <summary>La case (image + libellé) tient dans la zone de travail de son écran.</summary>
    public bool Fits(PointF c, float glyph)
    {
        var wa = Screen.FromPoint(Point.Round(c)).WorkingArea;
        return c.X - CX / 2 >= wa.Left && c.X + CX / 2 <= wa.Right && c.Y - glyph / 2 - 4 >= wa.Top && c.Y - glyph / 2 + CY <= wa.Bottom;
    }

    public static RectangleF GlyphAt(PointF c, float size) => new(c.X - size / 2, c.Y - size / 2, size, size);
}
