namespace Ouvrier;

/// <summary>Le chariot télescopique : position, flèche, fourches. Dessin dans <see cref="Art.DrawTelehandler"/>.</summary>
class Telehandler
{
    /// <summary>Au sol, à l'aplomb de l'avant du châssis (écran).</summary>
    public PointF Pos;
    public int Facing = 1;
    public float S = 1;
    /// <summary>Position du tablier (unités locales) : avancée, et hauteur des fourches au-dessus du sol.</summary>
    public float Reach, Lift = 8;
    public float TineLen = 56;
    public float Wheel, Time, Bob;
    public bool Moving, Reversing;

    /// <summary>Étendue locale en x (arrière, avant).</summary>
    public const float Rear = -232;
    public float Front => HeelLocal.X + TineLen + 6;

    public PointF L(float x, float y) => new(Pos.X + x * S * Facing, Pos.Y + y * S);

    /// <summary>Talon des fourches (dessus des fourches, contre le tablier), local.</summary>
    public PointF HeelLocal => new(14 + Reach, -(6 + Lift));

    /// <summary>Distance horizontale (écran) de l'origine au centre de la charge, fourches au sol.</summary>
    public float LoadOffset => (14 + Reach + 3 + TineLen / 2) * S;

    /// <summary>Milieu du dessous de la charge (écran).</summary>
    public PointF LoadBottom()
    {
        var h = HeelLocal;
        return L(h.X + 3 + TineLen / 2, h.Y);
    }

    /// <summary>Position de l'origine pour que l'engin soit juste sorti de l'écran par la gauche ou la droite.</summary>
    public float OffscreenX(Rectangle wa, bool left)
    {
        float a = Facing * Rear * S, b = Facing * Front * S;
        return left ? wa.Left - 12 * S - MathF.Max(a, b) : wa.Right + 12 * S - MathF.Min(a, b);
    }

    static RectangleF Box(PointF a, PointF b) =>
        RectangleF.FromLTRB(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));

    public RectangleF Bounds()
    {
        var h = HeelLocal;
        var r = Box(L(Rear - 4, MathF.Min(-142, h.Y - 48)), L(Front + 4, 8));
        r.Inflate(4 * S, 4 * S);
        return r;
    }

    public RectangleF CabRect() => Box(L(-142, -124), L(-80, -34));
    public PointF BubbleAnchor() => L(-112, -136);
    public PointF Exhaust() => L(-200, -99);
    /// <summary>Où se tient le conducteur (pour savoir sur quel écran il est, etc.).</summary>
    public PointF Seat => L(-112, 0);

    public void Draw(Graphics g, CharState st)
    {
        var s = g.Save();
        g.TranslateTransform(Pos.X, Pos.Y + Bob * S);
        g.ScaleTransform(S * Facing, S);
        Art.DrawTelehandler(g, this, st);
        g.Restore(s);
    }
}

/// <summary>Le chantier du télescopique : une colonne d'icônes à déplacer d'un bloc vers une colonne libre.</summary>
class TeleJob
{
    /// <summary>Icônes à prendre, de bas en haut.</summary>
    public List<string> Group = new();
    /// <summary>Centres des cases d'arrivée, de bas en haut.</summary>
    public List<PointF> Cells = new();
    public PointF PickBottom;      // centre de l'icône du bas, au départ
    public int Facing;             // fourches vers +Facing
    public bool EnterLeft;         // il entre (et sort à pied) par le bord gauche
    public bool LeftOk, RightOk;   // bords qui ne donnent pas sur un autre écran
    public bool ExitLeft;          // bord par lequel l'engin repart
    public Rectangle Wa;
    public float GlyphW, GlyphH;

    public bool Uses(string name) => Group.Contains(name);

    /// <summary>Cherche une colonne de 2 à 4 icônes et une colonne libre où les poser, sur l'écran de l'ouvrier.</summary>
    public static TeleJob Find(Worker w)
    {
        // il sort à pied par un bord, l'engin entre par le même : on prend le côté qui fait la manœuvre la plus courte
        var best = new[] { FindSide(w, true), FindSide(w, false) }.Where(j => j != null)
            .OrderBy(j =>
            {
                float edge = j.EnterLeft ? j.Wa.Left : j.Wa.Right;
                return MathF.Abs(w.Pos.X - edge) / 110f + MathF.Abs(edge - j.PickBottom.X) / 190f + MathF.Abs(j.PickBottom.X - j.Cells[0].X) / 140f;
            })
            .FirstOrDefault();
        return best;
    }

    static TeleJob FindSide(Worker w, bool enterLeft)
    {
        var app = w.App;
        var grid = app.Grid;
        float S = w.S;
        if (grid == null || app.Cfg.Fixed || !IconMover.CanMove) return null;
        var scr = Screen.FromPoint(Point.Round(w.Pos));
        var wa = scr.WorkingArea;
        var sb = scr.Bounds;
        bool leftOk = !Screen.AllScreens.Any(s => s.DeviceName != scr.DeviceName && s.Bounds.Contains(sb.Left - 5, sb.Top + sb.Height / 2));
        bool rightOk = !Screen.AllScreens.Any(s => s.DeviceName != scr.DeviceName && s.Bounds.Contains(sb.Right + 5, sb.Top + sb.Height / 2));
        if (!leftOk && !rightOk) return null;
        if (wa.Height < 520 * S || wa.Width < 900 * S) return null;
        if (enterLeft ? !leftOk : !rightOk) return null;
        int facing = enterLeft ? 1 : -1;

        var list = app.Icons.Where(i => wa.Contains(Point.Round(Worker.Center(i.Glyph))) && !app.IconBusy(i.Name, w)).ToList();
        if (list.Count < 2) return null;
        float gw = list[0].Glyph.Width, gh = list[0].Glyph.Height;
        var probe = new Telehandler { S = S, Facing = facing, TineLen = gw / S + 10, Reach = 0 };
        float K = probe.LoadOffset;
        float spacing = gh * 1.1f;
        bool BodyOk(float cx) // l'engin (centre de charge en cx) tient à peu près sur l'écran
        {
            float o = cx - facing * K;
            float rear = o + facing * Telehandler.Rear * S;
            return rear >= wa.Left - 70 * S && rear <= wa.Right + 70 * S;
        }
        bool GroundOk(float bottomCenterY, int n)
        {
            float ground = bottomCenterY + gh / 2 + 8 * S;
            return ground <= wa.Bottom - 2 && ground - 145 * S >= wa.Top && ground - 22 * S - n * spacing >= wa.Top + 4;
        }

        // colonnes d'icônes (de bas en haut)
        DesktopIcon At(PointF c) => list.FirstOrDefault(i =>
        {
            var ic = Worker.Center(i.Glyph);
            return MathF.Abs(ic.X - c.X) < grid.CX * 0.35f && MathF.Abs(ic.Y - c.Y) < grid.CY * 0.35f;
        });
        var groups = new List<List<DesktopIcon>>();
        foreach (var a in list)
        {
            var c0 = Worker.Center(a.Glyph);
            var run = new List<DesktopIcon> { a };
            for (int j = 1; j <= 3; j++)
            {
                var b = At(new PointF(c0.X, c0.Y - j * grid.CY));
                if (b == null) break;
                run.Add(b);
            }
            if (run.Count < 2) continue;
            int n = w.R.Next(2, run.Count + 1);
            if (!GroundOk(c0.Y, n) || !BodyOk(c0.X)) continue;
            groups.Add(run.Take(n).ToList());
        }
        if (groups.Count == 0) return null;

        // colonnes de cases libres
        var origin = grid.Snap(new PointF(wa.Left + grid.CX / 2, wa.Top + grid.CY / 2));
        foreach (var grp in groups.OrderBy(_ => w.R.Next()).Take(12))
        {
            int n = grp.Count;
            var c0 = Worker.Center(grp[0].Glyph);
            var dests = new List<(float X, float Yb, int Nb)>();
            for (float x = origin.X; x + grid.CX / 2 <= wa.Right + 1; x += grid.CX)
            {
                if (MathF.Abs(x - c0.X) < grid.CX * 2.5f || !BodyOk(x)) continue;
                for (float y0 = origin.Y; ; y0 += grid.CY)
                {
                    float yb = y0 + (n - 1) * grid.CY;
                    if (!GroundOk(yb, n)) { if (yb > wa.Bottom) break; continue; }
                    bool free = true;
                    int nb = 0;
                    for (int k = 0; k < n && free; k++)
                    {
                        var c = new PointF(x, y0 + k * grid.CY);
                        free = !grid.Occupied(c) && grid.Fits(c, gw);
                        nb += grid.Neighbors(c);
                    }
                    if (free) dests.Add((x, yb, nb));
                }
            }
            if (dests.Count == 0) continue;
            var d = dests.OrderBy(o => w.R.NextDouble() * (o.Nb > 0 ? 0.5 : 1.0)).First();
            var job = new TeleJob
            {
                Group = grp.Select(i => i.Name).ToList(),
                PickBottom = c0, Facing = facing, EnterLeft = enterLeft, LeftOk = leftOk, RightOk = rightOk,
                Wa = wa, GlyphW = gw, GlyphH = gh,
            };
            for (int k = 0; k < n; k++) job.Cells.Add(new PointF(d.X, d.Yb - k * grid.CY));
            return job;
        }
        return null;
    }
}

partial class Worker
{
    static readonly string[] TeleGo = { "Y'a tout ça à bouger… je vais chercher le télescopique !", "Trop lourd à la main. Je reviens avec l'engin !", "Bougez pas, je vais chercher le télescopique." };
    static readonly string[] TeleDone = { "Et voilà, livré !", "Le télescopique, y'a que ça de vrai.", "Tout rangé en un seul voyage !" };

    /// <summary>Il sort de l'écran, revient au volant du télescopique et déplace une colonne d'icônes d'un coup.</summary>
    public bool PlanTele()
    {
        if (Tele != null) return false;
        var job = TeleJob.Find(this);
        if (job == null) return false;
        teleJob = job;
        Activity = "tele";
        SinceTele = 0;
        var wa = job.Wa;
        float y = Math.Clamp(Pos.Y, wa.Top + 120 * S, wa.Bottom - 4);
        var exit = new PointF(job.EnterLeft ? wa.Left - 60 * S : wa.Right + 60 * S, y);
        Say(Pick(TeleGo), 2.6f);
        App.Trace($"tele: {string.Join(", ", job.Group)} -> {string.Join(" ", job.Cells.Select(c => $"({c.X:0},{c.Y:0})"))} enterLeft={job.EnterLeft}");
        Enqueue(new WalkStep(() => exit, 110),
                new ActionStep(w => w.Offstage = true),
                new IdleStep(2.2f),
                new TeleStep(job),
                new ActionStep(w =>
                {
                    float gy = Math.Clamp(w.Pos.Y, wa.Top + 120 * w.S, wa.Bottom - 4);
                    w.Pos = new PointF(job.ExitLeft ? wa.Left - 50 * w.S : wa.Right + 50 * w.S, gy);
                    w.Offstage = false;
                    w.teleJob = null;
                }),
                new DeferStep(w =>
                {
                    var inside = new PointF(job.ExitLeft ? wa.Left + 170 * w.S : wa.Right - 170 * w.S, w.Pos.Y);
                    return new WalkStep(() => inside, 95);
                }),
                new ActionStep(w => w.Say(Pick(TeleDone), 2.4f)),
                new ThumbsStep(1.4f),
                new IdleStep(0.6f));
        return true;
    }
}

/// <summary>Toute la manœuvre au télescopique, du bord de l'écran au bord de l'écran.</summary>
class TeleStep(TeleJob job) : Step
{
    enum Ph { Enter, Lower, Gather, Raise, Haul, Drop, Unload, Back, Leave }
    Ph ph;
    float t, puff, beepCd;
    Telehandler v;
    readonly List<IconHandle> hs = new();
    readonly List<PointF> from = new();
    float spacing, half;
    PointF pickO, dropO, exitO;

    float S => v.S;

    public override void Begin(Worker w)
    {
        v = new Telehandler { S = w.S, Facing = job.Facing, TineLen = job.GlyphW / w.S + 10, Lift = 8 };
        spacing = job.GlyphH * 1.1f;
        half = job.GlyphH / 2;
        float gp = job.PickBottom.Y + half + 8 * S;
        float gd = job.Cells[0].Y + half + 8 * S;
        v.Reach = 0;
        pickO = new PointF(job.PickBottom.X - job.Facing * v.LoadOffset, gp);
        dropO = new PointF(job.Cells[0].X - job.Facing * v.LoadOffset, gd);
        v.Pos = new PointF(v.OffscreenX(job.Wa, job.EnterLeft), gp);
        w.Tele = v;
        w.Offstage = false;
        w.Pos = v.Seat;
        w.Say("Attention, ça passe !", 2f);
    }

    bool Drive(Worker w, PointF to, float speed, float dt)
    {
        float dx = to.X - v.Pos.X, dy = to.Y - v.Pos.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        if (d < 1f) { v.Pos = to; return true; }
        float step = MathF.Min(d, speed * S * dt);
        v.Pos = new PointF(v.Pos.X + dx / d * step, v.Pos.Y + dy / d * step);
        v.Moving = true;
        v.Reversing = MathF.Abs(dx) > 0.5f && MathF.Sign(dx) == -v.Facing;
        v.Wheel += step / (22 * S) * (v.Reversing ? -1 : 1);
        v.Bob = MathF.Sin(v.Time * 17) * 0.5f;
        if (v.Reversing && beepCd <= 0) { w.Say("Bip… bip… bip…", 1.4f); beepCd = 2.4f; }
        return step >= d - 0.01f;
    }

    PointF PilePos(int k)
    {
        var b = v.LoadBottom();
        float wob = v.Moving ? MathF.Sin(v.Time * 9 + k) * 0.7f * S * k : 0;
        return new PointF(b.X + wob, b.Y - half - k * spacing);
    }

    void Follow() { for (int k = 0; k < hs.Count; k++) hs[k].CenterAt(PilePos(k)); }

    /// <summary>Petit saut d'une position à une autre (k de 0 à 1).</summary>
    static PointF Hop(PointF a, PointF b, float k, float h) =>
        new(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k - MathF.Sin(k * MathF.PI) * h);

    public override bool Update(Worker w, float dt)
    {
        t += dt;
        v.Time += dt;
        beepCd -= dt;
        v.Moving = false;
        v.Bob = 0;
        switch (ph)
        {
            case Ph.Enter:
                if (Drive(w, pickO, 190, dt)) Next(Ph.Lower);
                break;

            case Ph.Lower:
                v.Lift = 8 * (1 - Art.Ease(t / 0.5f));
                if (t < 0.6f) break;
                foreach (var name in job.Group)
                {
                    var h = IconHandle.Grab(w.App.IconOf(name));
                    if (h == null) break;
                    hs.Add(h);
                    from.Add(Worker.Center(h.OrigGlyph));
                }
                w.App.Trace($"tele grabbed {hs.Count}/{job.Group.Count}");
                if (hs.Count == 0) { w.Say("Bon… laisse tomber.", 2f); StartLeaving(); break; }
                w.Say("Hop, je ramasse tout ça !", 2f);
                Next(Ph.Gather);
                break;

            case Ph.Gather:
            {
                // les icônes sautent une à une sur les fourches
                bool done = true;
                for (int k = 0; k < hs.Count; k++)
                {
                    float kk = Math.Clamp((t - k * 0.28f) / 0.42f, 0, 1);
                    if (kk < 1) done = false;
                    hs[k].CenterAt(Hop(from[k], PilePos(k), Art.Ease(kk), 14 * S));
                    if (kk >= 1 && t - k * 0.28f - 0.42f < dt) w.Fx.Dust(PilePos(k).X, PilePos(k).Y + half, S);
                }
                if (done && t > 0.2f) Next(Ph.Raise);
                break;
            }

            case Ph.Raise:
                v.Lift = 16 * Art.Ease(t / 0.6f);
                Follow();
                if (t >= 0.7f) { w.Say("Chargé !", 1.6f); Next(Ph.Haul); }
                break;

            case Ph.Haul:
                if (Drive(w, dropO, 140, dt)) Next(Ph.Drop);
                Follow();
                break;

            case Ph.Drop:
                v.Lift = 16 * (1 - Art.Ease(t / 0.6f));
                Follow();
                if (t >= 0.7f) Next(Ph.Unload);
                break;

            case Ph.Unload:
            {
                // chacune saute dans sa case (celle du haut d'abord)
                int n = hs.Count;
                bool done = true;
                for (int i = 0; i < n; i++)
                {
                    int k = n - 1 - i;
                    if (hs[k] == null) continue;
                    float kk = Math.Clamp((t - i * 0.25f) / 0.4f, 0, 1);
                    done = false;
                    var to = Cell(w, k);
                    hs[k].CenterAt(Hop(PilePos(k), to, Art.Ease(kk), 12 * S));
                    if (kk < 1) continue;
                    hs[k].CenterAt(to);
                    hs[k].Commit();
                    w.App.Moved(hs[k].Name, IconGrid.GlyphAt(to, job.GlyphW));
                    w.Fx.Dust(to.X, to.Y + half, S);
                    hs[k] = null;
                }
                if (!done) break;
                w.Stat("icônes déménagées", n);
                w.Stat("voyages en télescopique");
                w.App.Trace($"tele unloaded {n}");
                w.Say("Livré !", 1.6f);
                Next(Ph.Back);
                break;
            }

            case Ph.Back:
                v.Lift = 8 * Art.Ease(t / 0.5f);
                if (Drive(w, new PointF(dropO.X - v.Facing * 110 * S, dropO.Y), 90, dt) && t > 0.5f) StartLeaving();
                break;

            default: // Leave
                v.Lift = 8;
                if (Drive(w, exitO, 200, dt)) return true;
                break;
        }
        puff -= dt;
        if (puff <= 0) { puff = v.Moving ? 0.2f : 0.6f; var e = v.Exhaust(); w.Fx.Puff(e.X, e.Y, -v.Facing, S); }
        w.Pos = v.Seat;
        return false;
    }

    readonly List<PointF?> cells = new();

    /// <summary>Case d'arrivée de l'icône k : prévue au départ, sinon (prise entre-temps) la case libre la plus proche.</summary>
    PointF Cell(Worker w, int k)
    {
        while (cells.Count < hs.Count) cells.Add(null);
        if (cells[k] is PointF c) return c;
        var want = job.Cells[k];
        var grid = w.App.Grid;
        bool taken = grid != null && w.App.Icons.Any(i =>
        {
            if (job.Group.Contains(i.Name)) return false;
            var c = Worker.Center(i.Glyph);
            return MathF.Abs(c.X - want.X) < grid.CX * 0.8f && MathF.Abs(c.Y - want.Y) < grid.CY * 0.8f;
        }) || grid != null && w.App.Loose.Promised().Any(p => MathF.Abs(p.X - want.X) < grid.CX * 0.5f && MathF.Abs(p.Y - want.Y) < grid.CY * 0.5f);
        // prise entre-temps : la case libre la plus proche (sur tout l'écran), à défaut sa case de départ (vide depuis)
        var res = taken ? w.App.Loose.FreeCell(want, hs[k].Name, job.GlyphW, cells.Where(x => x != null).Select(x => x.Value)) ?? from[k] : want;
        cells[k] = res;
        return res;
    }

    void Next(Ph p) { ph = p; t = 0; }

    void StartLeaving()
    {
        var wa = job.Wa;
        bool left = job.LeftOk && (!job.RightOk || v.Pos.X - wa.Left < wa.Right - v.Pos.X);
        job.ExitLeft = left;
        exitO = new PointF(v.OffscreenX(wa, left), v.Pos.Y);
        Next(Ph.Leave);
    }

    public override void End(Worker w)
    {
        // interrompu : les icônes encore sur les fourches tombent (et restent où elles tombent)
        w.Pos = v.Seat;
        w.Tele = null;
    }
}
