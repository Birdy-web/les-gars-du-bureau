using System.Runtime.InteropServices;

namespace Ouvrier;

/// <summary>
/// La corbeille de Windows, en lecture seule : son nom sur le bureau et ce qu'elle contient (nombre d'éléments, taille),
/// lu toutes les quelques secondes en arrière-plan avec <c>SHQueryRecycleBin</c>. On ne touche jamais aux fichiers.
/// </summary>
static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBinW(string root, ref SHQUERYRBINFO info);

    static long items = -1, size;
    static int busy;
    static DateTime next;

    /// <summary>Nombre d'éléments dans la corbeille (-1 tant qu'on ne sait pas).</summary>
    public static long Items => Interlocked.Read(ref items);
    public static long Size => Interlocked.Read(ref size);
    /// <summary>Tests : contenu imposé (aucune lecture de la vraie corbeille).</summary>
    public static long? FakeItems;

    /// <summary>Relit la corbeille si c'est l'heure (en arrière-plan : ça peut prendre un moment sur une grosse corbeille).</summary>
    public static void Poll(float every = 4)
    {
        if (FakeItems is long f) { Interlocked.Exchange(ref items, f); Interlocked.Exchange(ref size, f * 5_000_000); return; }
        if (DateTime.UtcNow < next || Interlocked.Exchange(ref busy, 1) == 1) return;
        next = DateTime.UtcNow.AddSeconds(every);
        Task.Run(() =>
        {
            try
            {
                var i = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
                if (SHQueryRecycleBinW(null, ref i) == 0)
                {
                    Interlocked.Exchange(ref size, i.i64Size);
                    Interlocked.Exchange(ref items, i.i64NumItems);
                }
            }
            catch { }
            finally { Interlocked.Exchange(ref busy, 0); }
        });
    }

    static string name;
    /// <summary>Nom de la corbeille sur le bureau, dans la langue de Windows (« Corbeille », « Recycle Bin »…).</summary>
    public static string Name
    {
        get
        {
            if (name != null) return name;
            name = "";
            try
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                dynamic sh = Activator.CreateInstance(t);
                try { name = (string)sh.NameSpace(10).Title ?? ""; } // 10 = ssfBITBUCKET
                finally { Marshal.FinalReleaseComObject(sh); }
            }
            catch { }
            return name;
        }
    }

    public static bool Is(string iconName) =>
        iconName != null && (iconName == Name && Name != "" || iconName is "Corbeille" or "Recycle Bin");
}

/// <summary>
/// La benne à gravats, posée dans une case libre à côté de la corbeille (sa propre fenêtre transparente).
/// Elle se remplit avec la corbeille (et les sacs de gravats des réparations) ; quand on vide la corbeille,
/// un camion porte-benne vient l'échanger contre une vide.
/// </summary>
class BenneBox : LayeredWindow
{
    readonly App app;
    /// <summary>Milieu du bas de la benne (écran).</summary>
    public PointF Ground { get; private set; }
    /// <summary>Case de la grille qu'elle occupe (réservée : on n'y pose pas d'icône).</summary>
    public PointF Cell { get; private set; }
    readonly Particles fx = new();
    readonly int seed = Environment.TickCount;
    float time, sacks, pop = 1, wobble;
    long lastItems = -1;
    bool drawn;

    class Flying { public PointF From; public float T; }
    readonly List<Flying> flying = new();

    // le camion
    enum Tr { None, In, Lift, Out, Away, Back, Drop, Gone }
    Tr tr;
    float trX, trT, wheel, lift, shownFill;
    int trDir;           // sens de la cabine (+1 vers la droite)
    bool carrying, fresh;

    public BenneBox(App app, PointF cell, PointF ground) { this.app = app; Cell = cell; Ground = ground; }

    /// <summary>Remplissage 0..1 (au-delà : ça déborde).</summary>
    public float Fill
    {
        get
        {
            long n = RecycleBin.Items, b = RecycleBin.Size;
            float f = n <= 0 ? 0 : MathF.Max(n / 40f, b / 3e9f);
            return Math.Clamp(MathF.Max(0.08f * Math.Sign(n > 0 ? 1 : 0), f) + sacks * 0.07f, 0, 1.25f);
        }
    }
    public bool Full => Fill >= 1;
    /// <summary>Le camion est là (on ne peut rien jeter dedans).</summary>
    public bool TruckBusy => tr != Tr.None;

    /// <summary>La corbeille a bougé : la benne suit (sauf pendant le passage du camion).</summary>
    public void MoveTo(PointF cell, PointF ground)
    {
        if (tr != Tr.None) return;
        float S = app.Scale;
        fx.Poof(new RectangleF(Ground.X - 33 * S, Ground.Y - 30 * S, 66 * S, 30 * S), S);
        Cell = cell; Ground = ground; pop = 1;
    }

    /// <summary>Un sac de gravats lancé depuis <paramref name="from"/>.</summary>
    public void Toss(PointF from) => flying.Add(new Flying { From = from });

    /// <summary>Le haut de la benne (où atterrissent les sacs).</summary>
    public PointF Mouth => new(Ground.X, Ground.Y - (Art.SkipH + 6) * app.Scale);

    public void CallTruck()
    {
        if (tr != Tr.None) return;
        float S = app.Scale;
        var wa = Screen.FromPoint(Point.Round(Ground)).WorkingArea;
        // il arrive en marche arrière par le bord le plus proche : l'arrière du camion vers la benne
        bool fromLeft = Ground.X - wa.Left < wa.Right - Ground.X;
        trDir = fromLeft ? -1 : 1;
        trX = fromLeft ? wa.Left - 6 * S : wa.Right + 6 * S;
        tr = Tr.In; trT = 0; lift = 0; carrying = false; shownFill = Fill; fresh = false;
        app.Trace("benne: le camion arrive");
        app.SayNear(Ground, new[] { "Ah, le camion de la benne !", "Tiens, v'là le camion !", "Enfin, on vide la benne !" });
    }

    /// <summary>Position du camion (origine, écran) quand il est à quai devant la benne.</summary>
    float DockX => Ground.X + 40 * app.Scale * trDir;

    public void Tick(float dt)
    {
        float S = app.Scale;
        time += dt;
        pop = MathF.Max(0, pop - dt * 3);
        wobble = MathF.Max(0, wobble - dt * 3);
        fx.Update(dt);
        RecycleBin.Poll();
        long n = RecycleBin.Items;
        if (n >= 0)
        {
            if (lastItems > 0 && n == 0) CallTruck();
            else if (lastItems >= 0 && n > lastItems) wobble = 1;
            lastItems = n;
        }

        for (int i = flying.Count - 1; i >= 0; i--)
        {
            var f = flying[i];
            f.T += dt / 0.5f;
            if (f.T < 1) continue;
            flying.RemoveAt(i);
            sacks = MathF.Min(sacks + 1, 6);
            wobble = 1;
            fx.Dust(Mouth.X, Mouth.Y + 4 * S, S);
            fx.Dust(Mouth.X + 8 * S, Mouth.Y + 2 * S, S);
        }

        if (tr == Tr.None) return;
        trT += dt;
        float speed = 150 * S;
        var wa = Screen.FromPoint(Point.Round(Ground)).WorkingArea;
        float outX = trDir < 0 ? wa.Left - 130 * S : wa.Right + 130 * S;   // tout le camion hors de l'écran
        bool Drive(float to, float v)
        {
            float d = to - trX, step = MathF.Min(MathF.Abs(d), v * dt);
            trX += MathF.Sign(d) * step;
            wheel += step / (10 * S) * (MathF.Sign(d) == trDir ? 1 : -1);
            return MathF.Abs(to - trX) < 0.5f;
        }
        switch (tr)
        {
            case Tr.In:
                if (Drive(DockX, speed * MathF.Min(1, MathF.Abs(DockX - trX) / (60 * S) + 0.25f))) { tr = Tr.Lift; trT = 0; }
                break;
            case Tr.Lift:
                lift = Math.Clamp(trT / 1.6f, 0, 1);
                carrying = true;
                if (trT > 1.9f) { tr = Tr.Out; trT = 0; app.Trace("benne: chargée sur le camion"); }
                break;
            case Tr.Out:
                if (Drive(outX, speed * MathF.Min(1, 0.3f + trT))) { tr = Tr.Away; trT = 0; }
                break;
            case Tr.Away:
                if (trT > 2.2f) { tr = Tr.Back; trT = 0; sacks = 0; shownFill = 0; fresh = true; trX = outX; }
                break;
            case Tr.Back:
                if (Drive(DockX, speed * MathF.Min(1, MathF.Abs(DockX - trX) / (60 * S) + 0.25f))) { tr = Tr.Drop; trT = 0; }
                break;
            case Tr.Drop:
                lift = 1 - Math.Clamp(trT / 1.6f, 0, 1);
                if (trT > 1.8f)
                {
                    carrying = false; lift = 0; tr = Tr.Gone; trT = 0; pop = 1;
                    fx.Dust(Ground.X - 20 * S, Ground.Y, S); fx.Dust(Ground.X + 20 * S, Ground.Y, S);
                    app.Trace("benne: benne vide posée");
                    app.SayNear(Ground, new[] { "Benne neuve !", "Merci chef, elle est toute propre.", "Allez, on peut la remplir !" });
                }
                break;
            case Tr.Gone:
                if (Drive(outX, speed * MathF.Min(1, 0.3f + trT))) { tr = Tr.None; fresh = false; app.Trace("benne: le camion est reparti"); }
                break;
        }
    }

    /// <summary>La benne est dans son coin (pas sur le camion).</summary>
    bool SkipOnGround => tr is Tr.None or Tr.In or Tr.Gone || (tr is Tr.Lift && !carrying);

    /// <summary>Rien ne bouge : inutile de redessiner.</summary>
    public bool Still => drawn && tr == Tr.None && flying.Count == 0 && pop <= 0 && wobble <= 0 && fx.L.Count == 0 && MathF.Abs(lastDrawnFill - Fill) < 0.01f;
    float lastDrawnFill = -1;

    RectangleF SkipRect
    {
        get
        {
            float S = app.Scale;
            return new RectangleF(Ground.X - 70 * S, Ground.Y - 130 * S, 140 * S, 136 * S);
        }
    }

    RectangleF TruckRect
    {
        get
        {
            float S = app.Scale;
            float a = trX + trDir * -60 * S, b = trX + trDir * 122 * S;
            return RectangleF.FromLTRB(MathF.Min(a, b) - 6 * S, Ground.Y - 100 * S, MathF.Max(a, b) + 6 * S, Ground.Y + 6 * S);
        }
    }

    public RectangleF Rect
    {
        get
        {
            var r = SkipRect;
            if (tr != Tr.None) r = RectangleF.Union(r, TruckRect);
            var wa = Screen.FromPoint(Point.Round(Ground)).Bounds;
            return RectangleF.Intersect(r, wa);
        }
    }

    public void Render()
    {
        drawn = true;
        float S = app.Scale;
        float fill = Fill;
        lastDrawnFill = fill;
        var r = Rect;
        if (r.Width < 2 || r.Height < 2) return;
        int wx = (int)MathF.Floor(r.X), wy = (int)MathF.Floor(r.Y);
        var g = Begin((int)MathF.Ceiling(r.Width), (int)MathF.Ceiling(r.Height));
        g.TranslateTransform(-wx, -wy);
        if (SkipOnGround)
        {
            var s = g.Save();
            g.TranslateTransform(Ground.X, Ground.Y);
            float sc = S * (1 + MathF.Sin((1 - pop) * MathF.PI) * 0.12f * pop);
            g.ScaleTransform(sc, sc);
            if (wobble > 0) g.RotateTransform(MathF.Sin(time * 40) * 2.5f * wobble);
            Art.DrawSkip(g, fresh ? 0 : tr == Tr.None ? fill : shownFill, seed, tr == Tr.None && fill >= 1);
            g.Restore(s);
        }
        if (tr != Tr.None)
        {
            var s = g.Save();
            g.TranslateTransform(trX, Ground.Y);
            g.ScaleTransform(S * trDir, S);
            Art.DrawTruck(g, time, wheel, lift, carrying, fresh ? 0 : shownFill, seed, true);
            g.Restore(s);
        }
        foreach (var f in flying)
        {
            float k = f.T, x = f.From.X + (Mouth.X - f.From.X) * k, y = f.From.Y + (Mouth.Y - f.From.Y) * k - MathF.Sin(k * MathF.PI) * 34 * S;
            var s = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(k * 300);
            g.ScaleTransform(S, S);
            Art.DrawSackShape(g);
            g.Restore(s);
        }
        fx.Draw(g);
        End(g, wx, wy);
    }
}

partial class Worker
{
    public float SinceBenne = 200f;

    static readonly string[] SackGo = { "Allez, à la benne.", "Je descends les gravats.", "Un sac de plus pour la benne !" };
    static readonly string[] BenneFull = { "Elle déborde, la benne !", "Faudrait vider la corbeille, chef…", "On peut plus rien y mettre, là !", "Chef ! La benne est pleine !" };

    /// <summary>Où se tenir pour jeter dans la benne (à côté, du côté où il y a de la place).</summary>
    PointF BenneSpot(BenneBox b, out int side)
    {
        side = Pos.X < b.Ground.X ? -1 : 1;
        var p = new PointF(b.Ground.X + side * 50 * S, b.Ground.Y);
        if (!OnAnyScreen(p, 16 * S)) { side = -side; p = new PointF(b.Ground.X + side * 50 * S, b.Ground.Y); }
        return p;
    }

    bool BenneReachable(BenneBox b) => b != null && !b.TruckBusy
        && Screen.FromPoint(Point.Round(b.Ground)).DeviceName == Screen.FromPoint(Point.Round(Pos)).DeviceName;

    /// <summary>Il descend un sac de gravats à la benne (après un coup de chiffon, une fissure rebouchée…).</summary>
    public bool PlanSack()
    {
        var b = App.Benne;
        if (!BenneReachable(b)) return false;
        var spot = BenneSpot(b, out int side);
        Enqueue(new ActionStep(w => { w.Activity = "benne"; w.St.Sack = true; if (w.R.NextDouble() < 0.6) w.Say(Pick(SackGo), 1.8f); }),
                new WalkStep(() => App.Benne is BenneBox bb && !bb.TruckBusy ? spot : null, 78),
                new SackTossStep(),
                new IdleStep(0.4f));
        return true;
    }

    /// <summary>Il passe voir la benne pleine et le fait savoir.</summary>
    public bool PlanBenneLook()
    {
        var b = App.Benne;
        if (!BenneReachable(b)) return false;
        SinceBenne = 0;
        Activity = "benne";
        var spot = BenneSpot(b, out int side);
        Enqueue(new WalkStep(() => spot, 80),
                new ActionStep(w => { w.Facing = -side; w.St.LookX = 0.4f; }),
                new IdleStep(0.8f),
                new ActionStep(w => w.Say(Pick(BenneFull), 2.6f)),
                new IdleStep(2.2f),
                new ActionStep(w => w.St.LookX = 0));
        return true;
    }

    public void SackNow()
    {
        if (Busy) return;
        Interrupt();
        if (PlanSack()) return;
        Say(App.Benne == null ? "Pas de benne : je ne trouve pas la corbeille sur le bureau." : App.Benne.TruckBusy ? "Attends, le camion est là." : "La benne est sur l'autre écran.", 2.4f);
        PlanWander();
    }
}

/// <summary>Il balance son sac de gravats dans la benne.</summary>
class SackTossStep : Step
{
    float t;
    bool thrown;
    public override void Begin(Worker w)
    {
        if (w.App.Benne is BenneBox b && MathF.Abs(b.Ground.X - w.Pos.X) > 3 * w.S) w.Facing = b.Ground.X > w.Pos.X ? 1 : -1;
    }

    public override bool Update(Worker w, float dt)
    {
        t += dt;
        var b = w.App.Benne;
        if (b == null || b.TruckBusy) { w.St.Sack = false; return true; }
        w.St.Pose = t < 0.18f ? Pose.Stand : Pose.Throw;
        w.St.ArmsUp = t < 0.18f;
        if (!thrown && t >= 0.18f)
        {
            thrown = true;
            w.St.Sack = false;
            b.Toss(w.ToWorld(new PointF(14, -62)));
            w.Stat("sacs de gravats");
            w.App.Trace($"benne: sac lancé par {w.Name}");
        }
        return t > 0.75f;
    }

    public override void End(Worker w) { w.St.ArmsUp = false; w.St.Sack = false; if (w.St.Pose == Pose.Throw) w.St.Pose = Pose.Stand; }
}
