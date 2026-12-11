namespace Ouvrier;

/// <summary>
/// La brouette : position, bascule et pile de vraies icônes. Dessin dans <see cref="Art.DrawBarrow"/>.
/// Repère local : origine au sol sous l'axe de la roue, la caisse et les bras vers -x (l'ouvrier pousse vers +x).
/// </summary>
class Barrow
{
    /// <summary>Au sol, à l'aplomb de l'axe de la roue (écran).</summary>
    public PointF Pos;
    public int Facing = 1;
    public float S = 1;
    /// <summary>Bascule (degrés) autour de l'axe de la roue : 0 à plat, ~50 pour vider.</summary>
    public float Tilt;
    public float Wheel, Bob, Jolt, Time;
    /// <summary>Largeur du haut de la caisse (unités locales), ajustée à la taille des icônes.</summary>
    public float BinW = 58;
    /// <summary>Taille de l'image des icônes (écran).</summary>
    public float GW = 48, GH = 48;
    /// <summary>Icônes dans la caisse, dans l'ordre de chargement (la dernière est en haut du tas).</summary>
    public readonly List<IconHandle> Load = new();

    public const float WheelR = 11, RimY = -44, BedY = -22;
    public static readonly PointF Axle = new(0, -WheelR);
    /// <summary>Bords avant et arrière du haut de la caisse (local).</summary>
    public float XF => -8;
    public float XB => XF - BinW;
    public float BinMid => (XF + XB) / 2;
    /// <summary>Poignées (local), là où il met les mains.</summary>
    public PointF Grip => new(XB - 22, -34);
    /// <summary>Distance (locale) entre les pieds de celui qui pousse et l'axe de la roue.</summary>
    public float Reach => 18 - Grip.X;

    public static Barrow For(float s, float gw, float gh) => new() { S = s, GW = gw, GH = gh, BinW = MathF.Max(58, gw / s + 16) };

    /// <summary>Point local → écran (bascule, cahots, sens, échelle).</summary>
    public PointF ToScreen(PointF p)
    {
        float a = Tilt * MathF.PI / 180, c = MathF.Cos(a), sn = MathF.Sin(a);
        float dx = p.X - Axle.X, dy = p.Y - Axle.Y;
        float x = Axle.X + dx * c - dy * sn, y = Axle.Y + dx * sn + dy * c;
        return new PointF(Pos.X + x * S * Facing, Pos.Y + (y + Bob) * S);
    }

    /// <summary>Où se tient celui qui pousse (pieds).</summary>
    public PointF DriverSpot => new(Pos.X - Facing * Reach * S, Pos.Y);
    /// <summary>Où se tient celui qui charge : devant la roue, tourné vers la caisse.</summary>
    public PointF LoaderSpot => new(Pos.X + Facing * 34 * S, Pos.Y);

    /// <summary>Centre (local) de la k-ième icône du tas : la première bien calée au fond, les autres par-dessus.</summary>
    PointF SlotLocal(int k)
    {
        float h = GH / S / 2, w = GW / S;
        float y0 = RimY - 0.1f * h;   // la première dépasse d'un peu plus de la moitié
        float jy = Jolt * (4 + 3 * k), jx = Jolt * MathF.Sin(Time * 37 + k * 2.1f) * 2.5f;
        return k switch
        {
            0 => new PointF(BinMid + jx, y0 - jy),
            1 => new PointF(BinMid - 0.3f * w + jx, y0 - 1.0f * h - jy),
            _ => new PointF(BinMid + 0.28f * w + jx, y0 - (0.75f + 0.8f * (k - 1)) * h - jy),
        };
    }

    public PointF Slot(int k) => ToScreen(SlotLocal(k));

    /// <summary>Les icônes de la caisse suivent la brouette (appelé à chaque image).</summary>
    public void Sync(float dt)
    {
        Time += dt;
        Jolt = MathF.Max(0, Jolt - dt * 4.5f);
        Bob = -MathF.Sin(Jolt * MathF.PI) * 1.6f;
        for (int k = 0; k < Load.Count; k++) Load[k].CenterAt(Slot(k));
    }

    /// <summary>Une bosse : tout tressaute.</summary>
    public void Bump(float k = 1) => Jolt = MathF.Max(Jolt, k);

    public RectangleF Bounds()
    {
        float top = RimY - GH / S * 1.9f - 10;
        var pts = new[] { new PointF(Grip.X - 10, top), new PointF(WheelR + 8, top), new PointF(Grip.X - 10, 6), new PointF(WheelR + 8, 6) }
            .Select(ToScreen).ToArray();
        var r = RectangleF.FromLTRB(pts.Min(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.X), pts.Max(p => p.Y));
        r = RectangleF.Union(r, RectangleF.FromLTRB(MathF.Min(Pos.X - Facing * (Reach + 10) * S, Pos.X + Facing * (WheelR + 8) * S), Pos.Y - 12 * S,
                                                    MathF.Max(Pos.X - Facing * (Reach + 10) * S, Pos.X + Facing * (WheelR + 8) * S), Pos.Y + 6 * S));
        r.Inflate(6 * S, 6 * S);
        return r;
    }

    public void Draw(Graphics g)
    {
        var s = g.Save();
        g.TranslateTransform(Pos.X, Pos.Y + Bob * S);
        g.ScaleTransform(S * Facing, S);
        Art.DrawBarrow(g, this);
        g.Restore(s);
    }
}

/// <summary>Le chantier de la brouette : 2 ou 3 icônes d'un coin encombré, emmenées vers un coin dégagé.</summary>
class BarrowJob
{
    public List<string> Names = new();
    /// <summary>Position de la brouette garée près du tas, puis là où elle bascule.</summary>
    public PointF Park, Dump;
    /// <summary>Sens du trajet (+1 vers la droite) : elle entre par l'autre bord et ressort par celui-là.</summary>
    public int Dir;
    public float EnterX, ExitX;
    public Rectangle Wa;
    public float GW, GH;
    public Worker Driver, Loader;
    /// <summary>La brouette (null tant qu'elle n'est pas arrivée, ou si celui qui la pousse a été interrompu).</summary>
    public Barrow V;
    public bool Parked, Aborted;
    /// <summary>Icônes chargées ou abandonnées (prises par quelqu'un d'autre, disparues…).</summary>
    public readonly HashSet<string> Handled = new();
    /// <summary>Tests : une icône tombe forcément en route.</summary>
    public static bool ForceFall;

    public bool Uses(string name) => Names.Contains(name);
    public bool AllHandled => Names.All(Handled.Contains);
    /// <summary>Ce qui reste à charger (ni chargé, ni tenu par quelqu'un).</summary>
    public IEnumerable<string> Pending() => Names.Where(n => !Handled.Contains(n) && !IconMover.Live.Any(h => h.Name == n));

    /// <summary>Cherche un coin encombré (2-3 icônes serrées) et un coin dégagé où les vider, sur l'écran de l'ouvrier.</summary>
    public static BarrowJob Find(Worker w)
    {
        var app = w.App;
        var grid = app.Grid;
        float S = w.S;
        if (grid == null || app.Cfg.Fixed || !IconMover.CanMove) return null;
        var wa = Screen.FromPoint(Point.Round(w.Pos)).WorkingArea;
        if (wa.Width < 700 * S || wa.Height < 360 * S) return null;
        var list = app.Icons.Where(i => wa.Contains(Point.Round(Worker.Center(i.Glyph))) && !app.IconBusy(i.Name, w)).ToList();
        if (list.Count < 3) return null;
        float gw = list[0].Glyph.Width, gh = list[0].Glyph.Height;

        bool Near(DesktopIcon a, DesktopIcon b)
        {
            var ca = Worker.Center(a.Glyph); var cb = Worker.Center(b.Glyph);
            return a != b && MathF.Abs(ca.X - cb.X) < grid.CX * 1.5f && MathF.Abs(ca.Y - cb.Y) < grid.CY * 1.5f;
        }
        // les coins les plus encombrés d'abord (un peu de hasard pour ne pas toujours prendre le même)
        var seeds = list.Select(a => (A: a, N: list.Where(b => Near(a, b)).ToList()))
            .Where(x => x.N.Count >= 2)
            .OrderByDescending(x => x.N.Count + w.R.NextDouble() * 1.5)
            .Take(10).ToList();
        foreach (var (a, nbs) in seeds)
        {
            int n = Math.Min(w.R.Next(2, 4), 1 + nbs.Count);
            var c0 = Worker.Center(a.Glyph);
            var grp = new List<DesktopIcon> { a };
            grp.AddRange(nbs.OrderBy(b => Worker.Dist(Worker.Center(b.Glyph), c0)).Take(n - 1));
            if (!grp.All(i => w.CarryOk(i.Glyph) || LowEnough(i, wa, S))) continue;
            var dirs = w.R.Next(2) == 0 ? new[] { 1, -1 } : new[] { -1, 1 };
            foreach (int dir in dirs)
            {
                var job = Plan(w, grp, dir, wa, gw, gh, grid);
                if (job != null) return job;
            }
        }
        return null;
    }

    /// <summary>Icône assez basse pour qu'on la ramasse debout à côté (au lieu de se mettre dessous).</summary>
    static bool LowEnough(DesktopIcon i, Rectangle wa, float S) => i.Glyph.Bottom > wa.Bottom - 70 * S;

    static BarrowJob Plan(Worker w, List<DesktopIcon> grp, int dir, Rectangle wa, float gw, float gh, IconGrid grid)
    {
        float S = w.S;
        var probe = Barrow.For(S, gw, gh);
        probe.Facing = dir;
        var cs = grp.Select(i => Worker.Center(i.Glyph)).ToList();
        // la brouette traverse le tas et se gare juste après (côté du trajet) : ça marche aussi contre le bord de l'écran
        float edgeX = dir > 0 ? cs.Max(c => c.X) : cs.Min(c => c.X);
        float trayX = edgeX + dir * grid.CX * 1.3f;
        float pileH = (-Barrow.RimY + gh / S * 2.8f + 8) * S;
        float minGround = wa.Top + pileH + 10 * S, maxGround = wa.Bottom - 4;
        if (minGround > maxGround) return null;
        float ground = Math.Clamp(cs.Max(c => c.Y) + gh / 2 + 30 * S, minGround, maxGround);
        probe.Pos = new PointF(trayX - probe.BinMid * S * dir, ground);
        bool InX(float x, float m) => x >= wa.Left + m * S && x <= wa.Right - m * S;
        if (!InX(probe.DriverSpot.X, 24) || !InX(probe.LoaderSpot.X, 24) || !InX(trayX, 30)) return null;
        var park = probe.Pos;

        // coin dégagé : une case libre entourée de cases libres, devant (dans le sens du trajet), à bonne distance du tas
        var origin = grid.Snap(new PointF(wa.Left + grid.CX / 2, wa.Top + grid.CY / 2));
        bool Free(PointF c) => wa.Contains(Point.Round(c)) && !grid.Occupied(c) && grid.Fits(c, gw);
        var cands = new List<(PointF C, PointF Pos, int Room)>();
        for (float x = origin.X; x <= wa.Right; x += grid.CX)
            for (float y = origin.Y; y <= wa.Bottom; y += grid.CY)
            {
                var c = new PointF(x, y);
                if ((c.X - edgeX) * dir < grid.CX * 3.5f || !Free(c)) continue;
                int room = 0;
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                        if (Free(new PointF(c.X + i * grid.CX, c.Y + j * grid.CY))) room++;
                if (room < grp.Count + 2) continue;
                float g = Math.Clamp(c.Y + gh / 2 + 10 * S, minGround, maxGround);
                probe.Pos = new PointF(c.X - dir * grid.CX * 0.9f, g);
                if (!InX(probe.DriverSpot.X, 24) || (probe.Pos.X - park.X) * dir < grid.CX * 2) continue;
                cands.Add((c, probe.Pos, room));
            }
        if (cands.Count == 0) return null;
        var best = cands.OrderBy(o => w.R.NextDouble() * (o.Room >= 7 ? 0.6 : 1.0) * (1 + MathF.Abs(o.Pos.Y - park.Y) / wa.Height)).First();

        var job = new BarrowJob
        {
            Names = grp.Select(i => i.Name).ToList(),
            Park = park, Dump = best.Pos, Dir = dir, Wa = wa, GW = gw, GH = gh,
            EnterX = dir > 0 ? wa.Left - 30 * S : wa.Right + 30 * S,
            ExitX = dir > 0 ? wa.Right + (probe.Reach + 40) * S : wa.Left - (probe.Reach + 40) * S,
        };
        return job;
    }
}

partial class Worker
{
    /// <summary>La brouette qu'il pousse (null s'il n'en a pas).</summary>
    public Barrow Barrow;
    BarrowJob barrowJob;
    public float SinceBarrow = 150f;

    static readonly string[] BarrowGo = { "C'est le bazar dans ce coin… je vais chercher la brouette !", "Allez, on dégage tout ça à la brouette.", "Bougez pas, je reviens avec la brouette !" };
    static readonly string[] BarrowLoad = { "Je charge, tu conduis !", "Vas-y, je te remplis ça.", "Je m'occupe du chargement !" };
    static readonly string[] BarrowDone = { "Et hop, livré !", "Brouette vidée !", "Ça, c'est du terrassement." };
    static readonly string[] BarrowRoll = { "Roule, ma poule !", "C'est bon, envoie !", "Chargé !" };

    /// <summary>
    /// Il va chercher la brouette, charge 2 ou 3 icônes d'un coin encombré (ou les fait charger par son collègue),
    /// traverse le bureau et vide tout dans un coin dégagé.
    /// </summary>
    public bool PlanBarrow(bool solo = false)
    {
        if (Barrow != null || App.Cfg.Fixed) return false;
        var job = BarrowJob.Find(this);
        if (job == null) return false;
        var mate = Mate;
        bool duo = !solo && mate != null && mate.Available && !mate.Busy
                   && Screen.FromPoint(Point.Round(mate.Pos)).DeviceName == Screen.FromPoint(Point.Round(Pos)).DeviceName
                   && (App.Test != null || R.NextDouble() < 0.8);
        job.Driver = this;
        job.Loader = duo ? mate : this;
        barrowJob = job;
        Activity = "barrow";
        SinceBarrow = 0;
        var wa = job.Wa;
        float y = Math.Clamp(Pos.Y, wa.Top + 120 * S, wa.Bottom - 4);
        var exit = new PointF(job.Dir > 0 ? wa.Left - 60 * S : wa.Right + 60 * S, y);
        Say(Pick(BarrowGo), 2.6f);
        App.Trace($"barrow: {string.Join(", ", job.Names)} park=({job.Park.X:0},{job.Park.Y:0}) dump=({job.Dump.X:0},{job.Dump.Y:0}) dir={job.Dir} duo={duo}");

        Enqueue(new WalkStep(() => exit, 110),
                new ActionStep(w => w.Offstage = true),
                new IdleStep(1.6f),
                new BarrowFetchStep(job));
        if (duo) Enqueue(new BarrowWaitStep(job));
        else
        {
            foreach (var n in job.Names) Enqueue(new LoadIconStep(job, n));
            Enqueue(new BarrowGripStep(job));
        }
        Enqueue(new BarrowHaulStep(job, true),
                new BarrowDumpStep(job),
                new BarrowLeaveStep(job),
                new ActionStep(w => { w.Barrow = null; w.barrowJob = null; w.Offstage = true; }),
                new IdleStep(1.2f),
                new ActionStep(w =>
                {
                    float gy = Math.Clamp(w.Pos.Y, wa.Top + 120 * w.S, wa.Bottom - 4);
                    w.Pos = new PointF(job.Dir > 0 ? wa.Right + 50 * w.S : wa.Left - 50 * w.S, gy);
                    w.Offstage = false;
                }),
                new DeferStep(w =>
                {
                    var inside = new PointF(job.Dir > 0 ? wa.Right - 170 * w.S : wa.Left + 170 * w.S, w.Pos.Y);
                    return new WalkStep(() => inside, 95);
                }),
                new ActionStep(w => w.Say(Pick(BarrowDone), 2.4f)),
                new ThumbsStep(1.4f),
                new IdleStep(0.6f));

        if (duo)
        {
            mate.Interrupt();
            mate.barrowJob = job;
            mate.Activity = "barrow";
            var first = App.GlyphOf(job.Names[0]);
            var near = first is RectangleF g0 ? new PointF(Center(g0).X, Math.Clamp(g0.Bottom + 40 * S, wa.Top + 120 * S, wa.Bottom - 4)) : mate.Pos;
            mate.Enqueue(new IdleStep(1.0f),
                         new ActionStep(w => w.Say(Pick(BarrowLoad), 2.2f)),
                         new WalkStep(() => near, 85),
                         new WaitStep(w => job.Parked || job.Aborted, 60));
            foreach (var n in job.Names) mate.Enqueue(new LoadIconStep(job, n));
            mate.Enqueue(new ActionStep(w => { w.barrowJob = null; if (!job.Aborted) w.Say(Pick(BarrowRoll), 1.8f); }),
                         new ThumbsStep(1.2f),
                         new IdleStep(0.8f));
        }
        return true;
    }

    public void BarrowNow(bool solo = false)
    {
        if (Busy) return;
        Interrupt();
        if (PlanBarrow(solo)) return;
        Say(App.Cfg.Fixed ? "Les icônes sont fixées : pas de brouette." : !IconMover.CanMove ? "Les icônes sont collées (organisation auto)…" : "Pas de coin assez encombré pour la brouette.", 2.4f);
        PlanWander();
    }

    /// <summary>Il se met aux poignées de la brouette (les mains suivent les bras quand elle bascule).</summary>
    public void HoldHandles(Barrow v)
    {
        Pos = v.DriverSpot;
        Facing = v.Facing;
        var gp = v.ToScreen(v.Grip);
        St.PushHand = new PointF((gp.X - Pos.X) * Facing / S, (gp.Y - Pos.Y) / S);
        St.Pose = Pose.Push;
        St.ArmsUp = false;
    }

    /// <summary>Pousse la brouette vers <paramref name="to"/> ; renvoie vrai à l'arrivée.</summary>
    public bool PushTo(Barrow v, PointF to, float speed, float dt, out float moved)
    {
        float dx = to.X - v.Pos.X, dy = to.Y - v.Pos.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        moved = 0;
        if (d >= 0.5f)
        {
            moved = MathF.Min(d, speed * S * dt);
            v.Pos = new PointF(v.Pos.X + dx / d * moved, v.Pos.Y + dy / d * moved);
            v.Wheel += moved / (Barrow.WheelR * S);
            St.WalkPhase += moved / (S * 4.6f);
            walked += moved / S;
        }
        HoldHandles(v);
        return d < 0.5f || moved >= d - 0.01f;
    }

    /// <summary>Remet de côté ce qui concerne la brouette quand on l'interrompt (les icônes tenues tombent, voir <see cref="ReleaseIcons"/>).</summary>
    void DropBarrow()
    {
        if (barrowJob != null && barrowJob.Driver == this) { barrowJob.Aborted = true; barrowJob.V = null; }
        barrowJob = null;
        Barrow?.Load.Clear();
        Barrow = null;
    }
}

/// <summary>Attend qu'une condition soit vraie (ou au plus <paramref name="max"/> secondes).</summary>
class WaitStep(Func<Worker, bool> until, float max) : Step
{
    float t;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.St.Pose = Pose.Stand;
        return until(w) || t >= max;
    }
}

/// <summary>Il revient avec la brouette par le bord de l'écran et la gare à côté du tas.</summary>
class BarrowFetchStep(BarrowJob job) : Step
{
    Barrow v;
    public override void Begin(Worker w)
    {
        v = Barrow.For(w.S, job.GW, job.GH);
        v.Facing = job.Dir;
        v.Pos = new PointF(job.EnterX, job.Park.Y);
        w.Barrow = v;
        job.V = v;
        w.Offstage = false;
        w.HoldHandles(v);
        w.Say("Attention, brouette !", 1.8f);
    }

    public override bool Update(Worker w, float dt)
    {
        if (job.V == null) return true;
        if (!w.PushTo(v, job.Park, 95, dt, out _)) return false;
        job.Parked = true;
        w.App.Trace("barrow parked");
        return true;
    }
}

/// <summary>Il revient aux poignées de la brouette.</summary>
class BarrowGripStep(BarrowJob job) : Step
{
    public override bool Update(Worker w, float dt)
    {
        var v = job.V;
        if (v == null) return true;
        if (!w.MoveToward(v.DriverSpot, 85, dt)) return false;
        w.HoldHandles(v);
        return true;
    }
}

/// <summary>Le conducteur attend aux poignées que son collègue ait tout chargé (et le fait lui-même si l'autre s'en va).</summary>
class BarrowWaitStep(BarrowJob job) : Step
{
    float t;
    bool nagged;
    public override bool Update(Worker w, float dt)
    {
        var v = job.V;
        if (v == null) return true;
        t += dt;
        w.HoldHandles(v);
        if (job.AllHandled) return true;
        var l = job.Loader;
        if (l == null || l == w || l.Activity != "barrow" || l.Leaving || l.IsRagdoll || t > 75)
        {
            var rest = job.Pending().ToList();
            w.App.Trace($"barrow: loader gone, driver loads {rest.Count}");
            if (rest.Count > 0)
            {
                w.Say("Bon… je vais le faire moi-même.", 2.2f);
                w.Insert(rest.Select(n => (Step)new LoadIconStep(job, n)).Append(new BarrowGripStep(job)).ToArray());
            }
            return true;
        }
        if (!nagged && t > 9) { nagged = true; w.Say("Alors, ça vient ?", 1.8f); }
        return false;
    }
}

/// <summary>Prend une icône (sur le bureau, ou tombée par terre), la porte jusqu'à la brouette et la jette dans la caisse.</summary>
class LoadIconStep : Step
{
    enum Ph { Go, Lift, Bring, Toss }
    readonly BarrowJob job;
    readonly string name;
    IconHandle h;
    Ph ph;
    float t;
    PointF from;
    int slot;
    bool skip;

    public LoadIconStep(BarrowJob job, string name) { this.job = job; this.name = name; }
    public LoadIconStep(BarrowJob job, IconHandle h) { this.job = job; this.h = h; name = h.Name; }

    public override void Begin(Worker w)
    {
        if (h == null && (w.App.IconOf(name) == null || IconMover.Live.Any(x => x.Name == name)))
        {
            job.Handled.Add(name);
            skip = true;
        }
    }

    RectangleF? Glyph(Worker w) => h != null ? h.Glyph : w.App.GlyphOf(name);

    /// <summary>Où se placer pour prendre l'icône : dessous (bras levés), ou à côté si elle est par terre.</summary>
    PointF PickSpot(Worker w, RectangleF g)
    {
        var wa = Screen.FromPoint(Point.Round(Worker.Center(g))).WorkingArea;
        var under = w.CarryPoint(g);
        if (under.Y <= wa.Bottom - 2) return under;
        int side = w.Pos.X < Worker.Center(g).X ? -1 : 1;
        return new PointF(Worker.Center(g).X + side * (g.Width / 2 + 14 * w.S), Math.Min(g.Bottom + 2 * w.S, wa.Bottom - 4));
    }

    public override bool Update(Worker w, float dt)
    {
        if (skip) return true;
        var v = job.V;
        if (job.Aborted || v == null)
        {
            DropHeld(w);
            w.AbortPlan(null);
            return true;
        }
        t += dt;
        switch (ph)
        {
            case Ph.Go:
            {
                if (Glyph(w) is not RectangleF g) { job.Handled.Add(name); return true; }
                if (!w.MoveToward(PickSpot(w, g), 85, dt)) return false;
                if (h == null)
                {
                    h = IconHandle.Grab(w.App.IconOf(name));
                    if (h == null) { job.Handled.Add(name); return true; }
                }
                h.Owner = w;
                h.Light = false;
                from = Worker.Center(h.Glyph);
                Next(Ph.Lift);
                break;
            }
            case Ph.Lift:
            {
                w.St.Pose = Pose.Stand;
                w.St.ArmsUp = true;
                float k = Art.Ease(t / 0.45f);
                var c = w.CarriedIconCenter(h.OrigGlyph.Height);
                h.CenterAt(new PointF(from.X + (c.X - from.X) * k, from.Y + (c.Y - from.Y) * k - MathF.Sin(k * MathF.PI) * 5 * w.S));
                if (t >= 0.45f) Next(Ph.Bring);
                break;
            }
            case Ph.Bring:
            {
                w.St.ArmsUp = true;
                bool there = w.MoveToward(v.LoaderSpot, 80, dt);
                h.CenterAt(w.CarriedIconCenter(h.OrigGlyph.Height));
                if (!there) break;
                w.Facing = -v.Facing;
                slot = v.Load.Count;
                from = w.CarriedIconCenter(h.OrigGlyph.Height);
                Next(Ph.Toss);
                break;
            }
            default: // Toss
            {
                w.Facing = -v.Facing;
                w.St.ArmsUp = t < 0.14f;
                w.St.Pose = t < 0.14f ? Pose.Stand : Pose.Throw;
                float k = Art.Ease(t / 0.42f);
                var to = v.Slot(slot);
                h.CenterAt(new PointF(from.X + (to.X - from.X) * k, from.Y + (to.Y - from.Y) * k - MathF.Sin(k * MathF.PI) * 16 * w.S));
                if (t < 0.42f) break;
                v.Load.Add(h);
                h.Owner = job.Driver;
                job.Handled.Add(h.Name);
                w.Fx.Dust(to.X, to.Y + h.OrigGlyph.Height / 2, w.S);
                v.Bump(0.6f);
                w.App.Trace($"barrow loaded {h.Name} ({v.Load.Count}) by {w.Name}");
                h = null;
                return true;
            }
        }
        return false;
    }

    void Next(Ph p) { ph = p; t = 0; }

    void DropHeld(Worker w)
    {
        if (h == null || h.Owner != w) { h = null; return; }
        if (w.App.Cfg.Fixed) h.Restore();
        else w.App.Loose.Drop(h, MathF.Max(Worker.Center(h.Glyph).Y, w.Pos.Y - 2 * w.S - h.Glyph.Height / 2));
        h = null;
    }

    public override void End(Worker w) { w.St.ArmsUp = false; if (w.St.Pose == Pose.Throw) w.St.Pose = Pose.Stand; }
}

/// <summary>Il pousse la brouette chargée jusqu'au coin dégagé. Cahots ; parfois une icône tombe.</summary>
class BarrowHaulStep(BarrowJob job, bool mayFall) : Step
{
    Barrow v;
    float dist, nextBump, fallAt = -1;

    public override void Begin(Worker w)
    {
        v = job.V;
        if (v == null) return;
        float total = Worker.Dist(v.Pos, job.Dump);
        nextBump = Particles.Rnd(45, 100) * w.S;
        if (mayFall && v.Load.Count >= 2 && (BarrowJob.ForceFall || w.R.NextDouble() < 0.45)) fallAt = Particles.Rnd(0.3f, 0.65f) * total;
        if (mayFall) w.Say(v.Load.Count == 0 ? "Bon… à vide, alors." : "En route !", 1.6f);
    }

    public override bool Update(Worker w, float dt)
    {
        if (v == null || job.V == null) return true;
        if (Worker.Dist(w.Pos, v.DriverSpot) > 3 * w.S) { w.MoveToward(v.DriverSpot, 85, dt); return false; }
        bool arrived = w.PushTo(v, job.Dump, 78, dt, out float m);
        dist += m;
        if (dist >= nextBump && !arrived)
        {
            nextBump = dist + Particles.Rnd(55, 125) * w.S;
            v.Bump();
            w.Fx.Dust(v.Pos.X, v.Pos.Y - 1 * w.S, w.S);
            if (fallAt >= 0 && dist >= fallAt && v.Load.Count >= 1) { Fall(w); return true; }
        }
        return arrived;
    }

    void Fall(Worker w)
    {
        int k = v.Load.Count - 1;
        var h = v.Load[k];
        var from = v.Slot(k);
        v.Load.RemoveAt(k);
        var vel = new PointF(-job.Dir * Particles.Rnd(70, 150) * w.S, -Particles.Rnd(170, 250) * w.S);
        float half = job.GH / 2;
        float ground = Math.Min(v.Pos.Y - half - 2 * w.S + Particles.Rnd(-4, 10) * w.S, job.Wa.Bottom - half - 3 * w.S);
        w.App.Trace($"barrow: {h.Name} fell off at ({from.X:0},{from.Y:0})");
        w.Insert(new BarrowFallStep(h, from, vel, ground), new LoadIconStep(job, h), new BarrowGripStep(job), new BarrowHaulStep(job, false));
    }
}

/// <summary>Une icône tombe de la brouette : il s'arrête net et râle.</summary>
class BarrowFallStep(IconHandle h, PointF from, PointF vel, float ground) : Step
{
    PointF p, vv;
    float t;
    bool landed, said;

    public override void Begin(Worker w) { p = from; vv = vel; w.Bang(0.8f); }

    public override bool Update(Worker w, float dt)
    {
        t += dt;
        if (!landed)
        {
            vv = new PointF(vv.X, vv.Y + 1500 * w.S * dt);
            p = new PointF(p.X + vv.X * dt, p.Y + vv.Y * dt);
            var wa = Screen.FromPoint(Point.Round(p)).WorkingArea;
            float half = h.OrigGlyph.Width / 2;
            if (p.X - half < wa.Left) { p = new PointF(wa.Left + half, p.Y); vv = new PointF(MathF.Abs(vv.X) * 0.4f, vv.Y); }
            if (p.X + half > wa.Right) { p = new PointF(wa.Right - half, p.Y); vv = new PointF(-MathF.Abs(vv.X) * 0.4f, vv.Y); }
            if (vv.Y > 0 && p.Y >= ground)
            {
                p = new PointF(p.X, ground);
                if (vv.Y > 160 * w.S) { vv = new PointF(vv.X * 0.5f, -vv.Y * 0.3f); w.Fx.Dust(p.X, ground + h.OrigGlyph.Height / 2, w.S); }
                else { landed = true; w.Fx.Dust(p.X, ground + h.OrigGlyph.Height / 2, w.S); w.Fx.Dust(p.X, ground + h.OrigGlyph.Height / 2, w.S); }
            }
            h.CenterAt(p);
        }
        if (MathF.Abs(p.X - w.Pos.X) > 4 * w.S) w.Facing = p.X > w.Pos.X ? 1 : -1;
        w.St.Pose = t < 0.7f ? Pose.Surprise : Pose.Stand;
        w.St.MouthO = t < 0.7f;
        if (t > 0.7f && !said) { said = true; w.Say(w.R.NextDouble() < 0.5 ? "Rhaa, elle est tombée !" : PickGrumble(w), 2.4f); }
        return landed && t > 1.6f;
    }

    static readonly string[] Grumble = { "Non mais je rêve…", "Évidemment… faut tout faire ici.", "Qui a mis une bosse là ?!", "Saleté de nid-de-poule…" };
    static string PickGrumble(Worker w) => Grumble[w.R.Next(Grumble.Length)];

    public override void End(Worker w) { w.St.MouthO = false; }
}

/// <summary>Il bascule la brouette : les icônes glissent et filent chacune vers une case libre (comme les icônes lancées).</summary>
class BarrowDumpStep(BarrowJob job) : Step
{
    const float Up = 0.7f, Hold = 1.1f, Down = 0.55f, Max = 50f;
    Barrow v;
    float t, cd;
    int released;

    public override void Begin(Worker w) { v = job.V; if (v != null) w.HoldHandles(v); }

    public override bool Update(Worker w, float dt)
    {
        if (v == null || job.V == null) return true;
        t += dt;
        v.Tilt = t < Up ? Max * Art.Ease(t / Up) : t < Up + Hold ? Max : Max * (1 - Art.Ease((t - Up - Hold) / Down));
        w.HoldHandles(v);
        cd -= dt;
        if (v.Tilt > 22 && v.Load.Count > 0 && cd <= 0)
        {
            // le haut du tas part en premier
            int k = v.Load.Count - 1;
            var h = v.Load[k];
            var p = v.Slot(k);
            v.Load.RemoveAt(k);
            var vel = new PointF(job.Dir * Particles.Rnd(190, 290) * w.S, -Particles.Rnd(60, 130) * w.S);
            w.App.Loose.Throw(h, p, vel, v.Pos.Y - job.GH / 2 - 3 * w.S);
            released++;
            cd = 0.14f;
            if (released == 1) w.Say("Et hop !", 1.4f);
        }
        if (t < Up + Hold + Down) return false;
        v.Tilt = 0;
        if (released > 0) { w.Stat("icônes déménagées", released); w.Stat("voyages en brouette"); }
        w.App.Trace($"barrow dumped {released}");
        return true;
    }
}

/// <summary>Il repart avec la brouette (vide) par le bord de l'écran.</summary>
class BarrowLeaveStep(BarrowJob job) : Step
{
    public override bool Update(Worker w, float dt)
    {
        var v = job.V;
        if (v == null) return true;
        return w.PushTo(v, new PointF(job.ExitX, v.Pos.Y), 115, dt, out _);
    }
}
