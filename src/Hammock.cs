using System.Drawing.Drawing2D;

namespace Ouvrier;

enum HamStage { None, Holding, Full, Drape }

/// <summary>
/// Hamac tendu entre deux icônes (A à gauche, B à droite), dessiné dans la fenêtre de l'ouvrier.
/// Holding : noué en A, il tient l'autre bout. Full : tendu. Drape : ne pend plus qu'à A.
/// </summary>
class Hammock(string a, string b)
{
    public readonly string A = a, B = b;
    public HamStage Stage;
    public bool Occupied;
    public float Load, Sway, SwayV;   // Sway en px écran
    public IconHandle HA, HB;         // les icônes plient un peu sous son poids

    static readonly Color[] Bands =
    {
        Color.FromArgb(232, 72, 60), Color.FromArgb(250, 238, 212), Color.FromArgb(46, 140, 160), Color.FromArgb(250, 238, 212),
    };

    public static PointF AnchorA(RectangleF g) => new(g.Right - 1, g.Top + g.Height * 0.18f);
    public static PointF AnchorB(RectangleF g) => new(g.Left + 1, g.Top + g.Height * 0.18f);

    public void Grab(Worker w)
    {
        if (!IconMover.CanMove) return;
        HA = IconHandle.Grab(w.App.IconOf(A));
        HB = IconHandle.Grab(w.App.IconOf(B));
        if (HA != null) HA.Light = true;
        if (HB != null) HB.Light = true;
    }

    public void Release()
    {
        HA?.Restore(); HB?.Restore();
        HA = HB = null;
    }

    // ---------------- avec l'ouvrier (coordonnées écran) ----------------
    bool Ends(Worker w, out PointF a, out PointF b)
    {
        a = b = default;
        if (w.App.GlyphNow(A) is not RectangleF ga) return false;
        a = AnchorA(ga);
        if (Stage == HamStage.Holding) { b = w.HandPoint(); return true; }
        if (w.App.GlyphNow(B) is not RectangleF gb) return Stage == HamStage.Drape;
        b = AnchorB(gb);
        return true;
    }

    /// <summary>Le sol sous le hamac, entre les deux icônes (là où il se tient pour monter).</summary>
    public PointF? GroundCenter(Worker w)
    {
        if (w.App.GlyphNow(A) is not RectangleF ga || w.App.GlyphNow(B) is not RectangleF gb) return null;
        return new PointF((ga.Right + gb.Left) / 2, ga.Top + ga.Height / 2 - Art.HitPoint.Y * w.S);
    }

    public PointF? BodyCenter(Worker w) => Stage == HamStage.Full && Ends(w, out var a, out var b) ? BodyCenter(a, b, w.S) : null;

    public RectangleF? Bounds(Worker w)
    {
        if (Stage == HamStage.None || !Ends(w, out var a, out var b)) return null;
        if (Stage == HamStage.Drape) b = a;
        float S = w.S;
        float bottom = MathF.Max(a.Y, b.Y) + 70 * S;
        if (GroundCenter(w) is PointF gc) bottom = MathF.Max(bottom, gc.Y + 8 * S);
        return RectangleF.FromLTRB(MathF.Min(a.X, b.X) - 26 * S, MathF.Min(a.Y, b.Y) - 30 * S, MathF.Max(a.X, b.X) + 26 * S, bottom);
    }

    public void DrawBack(Graphics g, Worker w)
    {
        if (Stage != HamStage.None && Ends(w, out var a, out var b)) DrawBack(g, a, b, w.S, GroundCenter(w), w.Facing);
    }

    public void DrawFront(Graphics g, Worker w)
    {
        if (Occupied && Stage == HamStage.Full && Ends(w, out var a, out var b)) DrawFront(g, a, b, w.S);
    }

    // ---------------- géométrie (unités locales = px écran / S) ----------------
    static PointF L(PointF p, float S) => new(p.X / S, p.Y / S);

    void Geo(PointF a, PointF b, out PointF ea, out PointF eb, out float sag, out float depth)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, len = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
        float inset = MathF.Min(10, len * 0.14f);
        ea = new PointF(a.X + dx / len * inset, a.Y + dy / len * inset + 4);
        eb = new PointF(b.X - dx / len * inset, b.Y - dy / len * inset + 4);
        bool full = Stage == HamStage.Full;
        sag = full ? len * 0.08f + 5 * Load : 3 + len * 0.04f;
        depth = full ? 18 + 4 * Load : 6;
    }

    static PointF Quad(PointF p0, PointF p2, float sag, float sway, float t)
    {
        var q = new PointF((p0.X + p2.X) / 2 + sway, (p0.Y + p2.Y) / 2 + sag * 2);
        float u = 1 - t;
        return new PointF(u * u * p0.X + 2 * u * t * q.X + t * t * p2.X, u * u * p0.Y + 2 * u * t * q.Y + t * t * p2.Y);
    }

    static void AddCurve(GraphicsPath p, PointF p0, PointF p2, float sag, float sway)
    {
        var q = new PointF((p0.X + p2.X) / 2 + sway, (p0.Y + p2.Y) / 2 + sag * 2);
        p.AddBezier(p0,
            new PointF(p0.X + (q.X - p0.X) * 2 / 3f, p0.Y + (q.Y - p0.Y) * 2 / 3f),
            new PointF(p2.X + (q.X - p2.X) * 2 / 3f, p2.Y + (q.Y - p2.Y) * 2 / 3f),
            p2);
    }

    /// <summary>Forme en amande entre deux courbes qui se rejoignent aux deux bouts.</summary>
    static GraphicsPath Lens(PointF p0, PointF p2, float sagTop, float sagBottom, float sway)
    {
        var p = new GraphicsPath();
        AddCurve(p, p0, p2, sagTop, sway);
        AddCurve(p, p2, p0, sagBottom, sway);
        p.CloseFigure();
        return p;
    }

    /// <summary>Centre du corps allongé (écran).</summary>
    public PointF BodyCenter(PointF aw, PointF bw, float S)
    {
        Geo(L(aw, S), L(bw, S), out var ea, out var eb, out float sag, out float depth);
        var c = Quad(ea, eb, sag + depth * 0.3f, Sway / S, 0.5f);
        return new PointF(c.X * S, (c.Y - 3) * S);
    }

    // ---------------- dessin ----------------
    public void DrawBack(Graphics g, PointF aw, PointF bw, float S, PointF? ground, int facing)
    {
        var st = g.Save();
        g.ScaleTransform(S, S);
        var a = L(aw, S);
        float sw = Sway / S;
        if (Stage == HamStage.Drape)
        {
            Drape(g, a, sw);
            Knot(g, a);
            g.Restore(st);
            return;
        }
        var b = L(bw, S);
        Geo(a, b, out var ea, out var eb, out float sag, out float depth);
        if (Occupied && ground is PointF gp)
        {
            var gl = L(gp, S);
            using (var sh = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillEllipse(sh, gl.X - 30, gl.Y - 3, 60, 6);
            Art.Toolbox(g, gl.X + 34 * facing, gl.Y - 13, 22, 12);
        }
        Ropes(g, a, ea);
        Ropes(g, b, eb);
        using (var lens = Lens(ea, eb, sag, sag + depth, sw)) Fabric(g, lens, ea.X, Occupied ? 0.72f : 1f);
        Knot(g, a);
        if (Stage == HamStage.Full) Knot(g, b);
        g.Restore(st);
    }

    /// <summary>Le bord avant du tissu, par-dessus le bas du corps.</summary>
    public void DrawFront(Graphics g, PointF aw, PointF bw, float S)
    {
        var st = g.Save();
        g.ScaleTransform(S, S);
        Geo(L(aw, S), L(bw, S), out var ea, out var eb, out float sag, out float depth);
        using (var lens = Lens(ea, eb, sag + depth * 0.5f, sag + depth, Sway / S)) Fabric(g, lens, ea.X, 1f);
        g.Restore(st);
    }

    static void Fabric(Graphics g, GraphicsPath path, float originX, float shade)
    {
        var s = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        var r = path.GetBounds();
        const float w = 6f;
        for (int k = (int)MathF.Floor((r.Left - originX) / w) - 1; originX + k * w < r.Right + w; k++)
        {
            var c = Bands[((k % Bands.Length) + Bands.Length) % Bands.Length];
            using var b = new SolidBrush(Color.FromArgb((int)(c.R * shade), (int)(c.G * shade), (int)(c.B * shade)));
            g.FillRectangle(b, originX + k * w, r.Top - 1, w + 0.3f, r.Height + 2);
        }
        g.Restore(s);
        using var p = Art.P(Art.Outline, 1.5f);
        g.DrawPath(p, path);
    }

    static void Ropes(Graphics g, PointF a, PointF e)
    {
        float dir = e.X >= a.X ? 1 : -1;
        var ts = new[] { new PointF(e.X + dir * 3, e.Y - 2.5f), e, new PointF(e.X + dir * 3, e.Y + 3f) };
        using var po = Art.P(Art.Outline, 2.6f);
        using var pc = Art.P(Art.RopeCol, 1.2f);
        foreach (var t in ts) g.DrawLine(po, a, t);
        foreach (var t in ts) g.DrawLine(pc, a, t);
    }

    /// <summary>Le nœud enroulé autour du bord de l'icône.</summary>
    static void Knot(Graphics g, PointF a)
    {
        Art.Ell(g, Art.RopeCol, a.X, a.Y, 2.6f, 4.2f, 1.4f);
        using var p = Art.P(Art.RopeDark, 0.9f);
        g.DrawLine(p, a.X - 1.8f, a.Y - 1.5f, a.X + 1.8f, a.Y + 1.5f);
    }

    static void Drape(Graphics g, PointF a, float sw)
    {
        const float len = 44;
        var pts = new[]
        {
            new PointF(a.X + 1, a.Y + 2), new PointF(a.X + 8 + sw * 0.3f, a.Y + len * 0.4f), new PointF(a.X + 7 + sw, a.Y + len),
            new PointF(a.X + 1 + sw, a.Y + len + 2), new PointF(a.X + 1 + sw * 0.3f, a.Y + len * 0.4f),
        };
        using var p = new GraphicsPath();
        p.AddClosedCurve(pts, 0.4f);
        Fabric(g, p, a.X, 0.9f);
    }
}
