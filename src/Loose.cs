namespace Ouvrier;

/// <summary>
/// Icônes livrées à elles-mêmes : lâchées en route, shootées, lancées pendant une bagarre, tombées des fourches…
/// Elles volent, rebondissent sur leur « sol », puis glissent en sautillant jusqu'à la case libre la plus proche
/// et y restent : jamais une icône par-dessus une autre. En mode « icônes fixes », elles retournent chez elles.
/// </summary>
class LooseIcons(App app)
{
    class Item
    {
        public IconHandle H;
        public PointF P, V;
        public float Ground, Half, Age;
        public bool Flying = true;
        // glissade vers la case choisie
        public PointF? Dest;
        public PointF From;
        public float T, Dur;
        public int Hops;
        public bool Home;
        public Action<string> Settled;
    }

    readonly List<Item> items = new();
    float S => app.Scale;

    public int Count => items.Count;
    public bool Holds(IconHandle h) => items.Any(i => i.H == h);

    /// <summary>Lance une icône (déjà empruntée) depuis <paramref name="p"/> avec la vitesse <paramref name="v"/> (px/s).</summary>
    public void Throw(IconHandle h, PointF p, PointF v, float ground, Action<string> settled = null)
    {
        if (h == null) return;
        h.Owner = this;
        h.Light = false;
        var g = h.Glyph;
        items.Add(new Item { H = h, P = p, V = v, Half = g.Height / 2, Ground = MathF.Max(ground, p.Y), Settled = settled });
        h.CenterAt(p);
    }

    /// <summary>Lâche une icône là où elle est : elle tombe jusqu'à <paramref name="ground"/> (centre de l'icône).</summary>
    public void Drop(IconHandle h, float ground, Action<string> settled = null) => Throw(h, Worker.Center(h.Glyph), new PointF(0, 0), ground, settled);

    /// <summary>Icônes fixes : tout ce qui est en l'air rentre à la maison.</summary>
    public void SendHome()
    {
        foreach (var it in items)
        {
            if (it.Home) continue;
            it.Flying = false;
            StartSlide(it, Worker.Center(it.H.OrigGlyph), home: true);
        }
    }

    public void Tick(float dt)
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            var it = items[i];
            if (Step(it, dt)) items.RemoveAt(i);
        }
    }

    /// <summary>En quittant : tout se pose immédiatement (toujours dans une case libre).</summary>
    public void FinishAll()
    {
        foreach (var it in items.ToList())
        {
            if (it.Dest == null) Land(it);
            if (it.Dest is PointF d) { it.P = d; it.H.CenterAt(d); }
            Settle(it);
        }
        items.Clear();
    }

    bool Step(Item it, float dt)
    {
        if (it.Dest is PointF d)
        {
            // glissade avec petits rebonds de plus en plus bas
            it.T += dt / it.Dur;
            float k = Math.Clamp(it.T, 0, 1);
            float e = 1 - (1 - k) * (1 - k);
            float hop = MathF.Abs(MathF.Sin(k * it.Hops * MathF.PI)) * (it.Home ? 16 : 12) * S * (1 - 0.7f * k);
            it.P = new PointF(it.From.X + (d.X - it.From.X) * e, it.From.Y + (d.Y - it.From.Y) * e - hop);
            it.H.CenterAt(it.P);
            if (it.T < 1) return false;
            Settle(it);
            return true;
        }

        float G = 1500 * S;
        it.Age += dt;
        it.V = new PointF(it.V.X, it.V.Y + G * dt);
        it.P = new PointF(it.P.X + it.V.X * dt, it.P.Y + it.V.Y * dt);

        // bords de l'écran
        var wa = Screen.FromPoint(Point.Round(it.P)).WorkingArea;
        if (it.P.X - it.Half < wa.Left) { it.P = new PointF(wa.Left + it.Half, it.P.Y); it.V = new PointF(MathF.Abs(it.V.X) * 0.5f, it.V.Y); }
        if (it.P.X + it.Half > wa.Right) { it.P = new PointF(wa.Right - it.Half, it.P.Y); it.V = new PointF(-MathF.Abs(it.V.X) * 0.5f, it.V.Y); }
        if (it.P.Y - it.Half < wa.Top) { it.P = new PointF(it.P.X, wa.Top + it.Half); it.V = new PointF(it.V.X, MathF.Abs(it.V.Y) * 0.3f); }
        float ground = MathF.Min(it.Ground, wa.Bottom - it.Half - 2);

        if (it.V.Y >= 0 && it.P.Y >= ground)
        {
            it.P = new PointF(it.P.X, ground);
            if (it.V.Y > 170 * S)
            {
                it.V = new PointF(it.V.X * 0.55f, -it.V.Y * 0.32f);
                Dust(it.P.X, ground + it.Half, 2);
            }
            else
            {
                it.V = new PointF(it.V.X * MathF.Exp(-7 * dt), 0);
                if (MathF.Abs(it.V.X) < 25 * S) it.Flying = false;
            }
        }
        it.H.CenterAt(it.P);
        if (it.Age > 6) it.Flying = false;
        if (!it.Flying) Land(it);
        return false;
    }

    /// <summary>Elle s'est arrêtée : elle file jusqu'à la case libre la plus proche (ou chez elle s'il n'y en a aucune).</summary>
    void Land(Item it)
    {
        it.Flying = false;
        if (app.Cfg.Fixed) { StartSlide(it, Worker.Center(it.H.OrigGlyph), home: true); return; }
        var cell = FreeCell(it.P, it.H.Name, it.H.Glyph.Width, Promised(it));
        if (cell is PointF c) StartSlide(it, c, home: false);
        else StartSlide(it, Worker.Center(it.H.OrigGlyph), home: true);
    }

    void StartSlide(Item it, PointF to, bool home)
    {
        it.Home = home;
        it.From = it.P;
        it.T = 0;
        it.Dest = to;
        float dist = Worker.Dist(it.P, to);
        float cell = app.Grid?.CX ?? 80 * S;
        it.Dur = Math.Clamp(dist / (520 * S), 0.28f, 1.4f);
        it.Hops = Math.Max(1, (int)MathF.Round(dist / (cell * 1.1f)));
    }

    /// <summary>Cases déjà promises à d'autres icônes en train de se poser.</summary>
    IEnumerable<PointF> Promised(Item except) =>
        items.Where(o => o != except && o.Dest != null && !o.Home).Select(o => o.Dest.Value);

    /// <summary>Cases déjà promises (pour ceux qui posent une icône pendant que d'autres glissent).</summary>
    public IEnumerable<PointF> Promised() => Promised(null);

    /// <summary>Personne n'occupe cette case, et aucune icône n'est en train d'y glisser.</summary>
    public bool CellFree(PointF c, string name)
    {
        var grid = app.Grid;
        if (grid == null || grid.Occupied(c, name)) return false;
        return !Promised().Any(t => MathF.Abs(t.X - c.X) < grid.CX * 0.5f && MathF.Abs(t.Y - c.Y) < grid.CY * 0.5f);
    }

    void Settle(Item it)
    {
        if (it.Home) { it.H.Restore(); it.Settled?.Invoke(it.H.Name); return; }
        var d = it.Dest ?? it.P;
        it.H.CenterAt(d);
        it.H.Commit();
        app.Moved(it.H.Name, IconGrid.GlyphAt(d, it.H.Glyph.Width));
        Dust(d.X, d.Y + it.Half, 2);
        it.Settled?.Invoke(it.H.Name);
    }

    void Dust(float x, float y, int n)
    {
        var w = app.Nearest(new PointF(x, y));
        for (int i = 0; i < n; i++) w.Fx.Dust(x, y, S);
    }

    /// <summary>
    /// La case libre de la grille la plus proche de <paramref name="p"/> (même écran, sans déborder),
    /// en évitant les cases déjà promises (<paramref name="taken"/>) et celles où glissent d'autres icônes.
    /// Cherche sur tout l'écran ; null seulement si l'écran est plein.
    /// </summary>
    public PointF? FreeCell(PointF p, string name, float glyphW, IEnumerable<PointF> taken = null, int maxRing = 999)
    {
        var grid = app.Grid;
        if (grid == null) return null;
        var tk = (taken ?? Enumerable.Empty<PointF>()).Concat(Promised()).ToList();
        var scr = Screen.FromPoint(Point.Round(p));
        var wa = scr.WorkingArea;
        int maxR = Math.Min(maxRing, (int)MathF.Ceiling(MathF.Max(wa.Width / grid.CX, wa.Height / grid.CY)) + 1);
        PointF? best = null;
        float bd = float.MaxValue;
        for (int r = 0; r <= maxR; r++)
        {
            // au-delà de la meilleure distance trouvée, les anneaux suivants ne peuvent pas faire mieux
            if (best != null && (r - 1) * MathF.Min(grid.CX, grid.CY) > bd) break;
            for (int i = -r; i <= r; i++)
                for (int j = -r; j <= r; j++)
                {
                    if (Math.Max(Math.Abs(i), Math.Abs(j)) != r) continue;
                    var c = grid.Cell(p, i, j);
                    if (!wa.Contains(Point.Round(c))) continue;
                    float d = Worker.Dist(c, p);
                    if (d >= bd) continue;
                    if (tk.Any(t => MathF.Abs(t.X - c.X) < grid.CX * 0.5f && MathF.Abs(t.Y - c.Y) < grid.CY * 0.5f)) continue;
                    if (grid.Occupied(c, name) || !grid.Fits(c, glyphW)) continue;
                    bd = d; best = c;
                }
        }
        return best;
    }
}
