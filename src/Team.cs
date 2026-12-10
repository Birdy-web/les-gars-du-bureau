namespace Ouvrier;

// ============================================================================
//  Vie d'équipe : pauses à deux, coup de main sur les chantiers, départ/arrivée
// ============================================================================
partial class Worker
{
    static readonly string[] LunchStart = { "Pause déj !", "À table !", "C'est l'heure du sandwich." };
    static readonly string[] NightLines = { "Il est tard… on fait des heures sup ?", "*bâille* Quelle heure il est ?", "Le patron dort, lui." };
    static readonly string[] FridayLines = { "C'est vendredi !", "Bientôt le week-end…", "Le vendredi, on lève le pied." };
    static readonly string[] AfterHit = { "Ouille…", "Il va me le payer !", "J'ai vu trente-six icônes…", "En pleine poire…" };
    static readonly string[] JoinAsk = { "Je peux me joindre ?", "Pause ? J'arrive !", "Attends-moi !" };
    static readonly string[] JoinOk = { "Pose-toi.", "Ramène ta caisse.", "Fais comme chez toi." };
    static readonly string[] HelpStart = { "Je te donne un coup de main !", "À deux, ça ira plus vite !", "Besoin d'aide ?" };
    static readonly string[] HelpThanks = { "Merci, c'est sympa !", "Pas de refus !", "Enfin du renfort !" };

    /// <summary>Pause déjeuner (une fois par jour, vers midi).</summary>
    public void PlanLunch()
    {
        PlanBreak(Prop.Sandwich);
        var m = Mate;
        if (m != null && m.Available) m.Say("Bon appétit !", 2f);
    }

    /// <summary>Son collègue est en pause : il vient s'asseoir à côté de lui.</summary>
    public void PlanJoinBreak(Worker mate)
    {
        Activity = "break";
        int side = Pos.X < mate.Pos.X ? -1 : 1;
        var spot = new PointF(mate.Pos.X + side * 46 * S, mate.Pos.Y);
        if (!OnAnyScreen(spot, 30 * S)) { side = -side; spot = new PointF(mate.Pos.X + side * 46 * S, mate.Pos.Y); }
        Stat("pauses");
        Say(Pick(JoinAsk), 2f);
        var prop = R.NextDouble() < 0.5 ? mate.BreakProp : R.NextDouble() < 0.5 ? Prop.Cig : Prop.Coffee;
        Enqueue(new WalkStep(() => spot, 85),
                new ActionStep(w =>
                {
                    w.Facing = -side;
                    if (mate.OnBreak) { mate.Facing = side; mate.Say(Pick(JoinOk), 1.8f); }
                }),
                new SitBreakStep(Rf(10f, 16f), prop, keepFacing: true),
                new ActionStep(w => w.Say(Pick(BreakEnd), 2f)),
                new StretchStep(1.2f), new IdleStep(0.4f));
    }

    /// <summary>Un collègue construit : il vient taper de l'autre côté du chantier.</summary>
    void PlanHelpBuild(Site site)
    {
        string n = site.Name;
        RectangleF? Rect() => site.Active ? App.GlyphOf(n) : null;
        if (Rect() is not RectangleF r0) { PlanWander(); return; }
        var builder = App.Crew.FirstOrDefault(w => w != this && w.Building);
        int bside = builder == null || builder.Pos.X < Center(r0).X ? 1 : -1;
        int side = -bside;
        if (!OnAnyScreen(StandPoint(r0, side), 18 * S)) { PlanWander(); return; }
        site.Helper = this;
        helpSite = site;
        Say(Pick(HelpStart), 2.2f);
        Enqueue(new WalkStep(() => Rect() is RectangleF g ? StandPoint(g, side) : null, 160, run: true),
                new ActionStep(w => { if (builder != null && site.Active) builder.Say(Pick(HelpThanks), 2f); }),
                new HammerStep(Rect, side, 0, site, 1f),
                new ActionStep(w => { if (w.helpSite == site) w.helpSite = null; if (site.Progress >= 0.99f) w.Stat("chantiers"); }),
                new ThumbsStep(1.6f, () => App.GlyphOf(n) is RectangleF g ? Center(g) : null, hop: true),
                new IdleStep(0.6f));
    }

    /// <summary>On l'a renvoyé : il sort par le bord de l'écran le plus proche.</summary>
    void PlanLeave()
    {
        var wa = Screen.FromPoint(Point.Round(Pos)).WorkingArea;
        bool right = Pos.X > wa.X + wa.Width / 2f;
        var exit = new PointF(right ? wa.Right + 70 * S : wa.Left - 70 * S, Math.Clamp(Pos.Y, wa.Top + 120 * S, wa.Bottom - 4));
        Say("Bon, j'y vais. À plus !", 2.4f);
        Enqueue(new WalkStep(() => exit, 95), new ActionStep(w => w.Gone = true), new IdleStep(5f));
    }

    /// <summary>Il arrive par le bord de l'écran pour rejoindre l'équipe.</summary>
    public void Arrive(Rectangle wa, bool fromRight)
    {
        float y = wa.Bottom - 30 * S;
        Pos = new PointF(fromRight ? wa.Right + 60 * S : wa.Left - 60 * S, y);
        var inside = new PointF(fromRight ? wa.Right - 260 * S : wa.Left + 260 * S, y);
        var mate = Mate;
        Activity = "arrive";
        Enqueue(new WalkStep(() => inside, 95),
                new ActionStep(w => w.Say(mate != null ? $"Salut {mate.Name} ! Je viens filer un coup de main." : "Bonjour tout le monde !", 2.8f)),
                new IdleStep(1.2f),
                new ActionStep(w => { if (mate != null && mate.Available) mate.Say($"Salut {w.Name} !", 2f); }),
                new IdleStep(1f));
    }

    /// <summary>Petit mot en arrivant le matin (ou le soir…).</summary>
    public void Greet(float delay)
    {
        int h = DateTime.Now.Hour;
        string line = h >= 6 && h < 12 ? "Bonjour !" : h < 18 && h >= 12 ? "Bon après-midi !" : h >= 18 && h < 22 ? "Bonsoir !" : "Encore debout à cette heure-ci ?";
        var mate = Mate;
        if (delay > 0 && mate != null) line = R.NextDouble() < 0.5 ? $"Salut {mate.Name} !" : "Bien dormi ?";
        Enqueue(new IdleStep(0.5f + delay), new ActionStep(w => w.Say(line, 2.4f)), new IdleStep(1.5f));
    }
}

// ============================================================================
//  Scènes à deux : chaque ouvrier suit une file d'étapes que la scène remplit
// ============================================================================

/// <summary>Une activité à deux ouvriers, pilotée image par image par l'appli.</summary>
abstract class Scene
{
    public readonly App App;
    public readonly Worker A, B;
    public bool Over { get; private set; }
    readonly Dictionary<Worker, LinkedList<Step>> q = new();
    protected float S => App.Scale;
    protected static readonly Random R = new();
    protected static string Pick(string[] a) => a[R.Next(a.Length)];

    protected Scene(App app, Worker a, Worker b) { App = app; A = a; B = b; q[a] = new(); q[b] = new(); }

    public Worker Other(Worker w) => w == A ? B : A;

    /// <summary>Ajoute des étapes à la fin de la file de <paramref name="w"/>.</summary>
    public void Do(Worker w, params Step[] s) { foreach (var x in s) if (x != null) q[w].AddLast(x); }

    /// <summary>Ajoute des étapes en tête de file.</summary>
    public void Push(Worker w, params Step[] s) { for (int i = s.Length - 1; i >= 0; i--) if (s[i] != null) q[w].AddFirst(s[i]); }

    internal Step Next(Worker w)
    {
        var l = q[w];
        if (l.Count == 0) return null;
        var s = l.First.Value;
        l.RemoveFirst();
        return s;
    }

    /// <summary>Il a fini tout ce qu'on lui a demandé (et il est debout).</summary>
    public bool Idle(Worker w) => q[w].Count == 0 && w.Scene == this && w.SceneSub == null && !w.IsRagdoll;
    public bool BothIdle => Idle(A) && Idle(B);

    /// <summary>Utilise cette icône (pour que personne d'autre ne la prenne).</summary>
    public virtual bool Uses(string icon) => false;

    public void Start()
    {
        App.Scenes.Add(this);
        A.JoinScene(this);
        B.JoinScene(this);
        Begin();
    }

    protected abstract void Begin();
    protected abstract void Update(float dt);
    protected virtual void Cleanup(bool aborted) { }

    public void Tick(float dt) { if (!Over) Update(dt); }

    /// <summary>Fin normale : chacun reprend sa vie quand il a fini sa file.</summary>
    protected void Finish()
    {
        if (Over) return;
        Over = true;
        Cleanup(false);
    }

    /// <summary>Un des deux a été interrompu (attrapé à la souris, menu…) : on arrête tout.</summary>
    public void Abort()
    {
        if (Over) return;
        Over = true;
        q[A].Clear(); q[B].Clear();
        Cleanup(true);
        foreach (var w in new[] { A, B })
            if (w.Scene == this) w.Interrupt();
    }
}

/// <summary>L'étape « je suis dans une scène » : joue les étapes que la scène lui donne, sinon attend face à l'autre.</summary>
class SceneStep(Scene sc) : Step
{
    public readonly Scene Sc = sc;
    public Step Sub;

    public override bool Update(Worker w, float dt)
    {
        if (Sub == null && (Sub = Sc.Next(w)) != null) Sub.Begin(w);
        if (Sub != null)
        {
            if (Sub.Update(w, dt)) { Sub.End(w); Sub = null; }
            return false;
        }
        if (Sc.Over) return true;
        w.St.Pose = Pose.Stand;
        var o = Sc.Other(w);
        if (MathF.Abs(o.Pos.X - w.Pos.X) > 4 * w.S) w.Facing = o.Pos.X > w.Pos.X ? 1 : -1;
        return false;
    }

    public override void End(Worker w)
    {
        var s = Sub;
        Sub = null;
        s?.End(w);
        if (!Sc.Over) Sc.Abort();
    }
}

/// <summary>Étape fabriquée au dernier moment (quand elle commence), ou rien si <c>null</c>.</summary>
class DeferStep(Func<Worker, Step> make) : Step
{
    Step s;
    public override void Begin(Worker w) { s = make(w); s?.Begin(w); }
    public override bool Update(Worker w, float dt) => s == null || s.Update(w, dt);
    public override void End(Worker w) { s?.End(w); }
}

/// <summary>Se tourne vers quelqu'un et attend un peu.</summary>
class FaceStep(Worker other, float dur) : Step
{
    float t;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.St.Pose = Pose.Stand;
        if (MathF.Abs(other.Pos.X - w.Pos.X) > 4 * w.S) w.Facing = other.Pos.X > w.Pos.X ? 1 : -1;
        return t >= dur;
    }
}

/// <summary>Tope là ! (main levée, petit saut).</summary>
class HighFiveStep(Worker other, bool sparkle) : Step
{
    float t; bool done;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        if (MathF.Abs(other.Pos.X - w.Pos.X) > 4 * w.S) w.Facing = other.Pos.X > w.Pos.X ? 1 : -1;
        w.St.Pose = Pose.Surprise;
        w.St.Wink = true;
        w.St.JumpY = -MathF.Abs(MathF.Sin(MathF.Min(t, 0.5f) / 0.5f * MathF.PI)) * 6f;
        if (sparkle && !done && t > 0.25f)
        {
            done = true;
            var mid = new PointF((w.Pos.X + other.Pos.X) / 2, w.Pos.Y - 56 * w.S);
            w.Fx.Twinkles(mid.X, mid.Y, 10 * w.S, 6, w.S);
        }
        return t >= 0.8f;
    }
    public override void End(Worker w) { w.St.Wink = false; w.St.JumpY = 0; }
}

/// <summary>Esquive : il attend le bon moment puis saute très haut.</summary>
class DodgeStep(Worker from, float delay) : Step
{
    float t;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        if (MathF.Abs(from.Pos.X - w.Pos.X) > 4 * w.S) w.Facing = from.Pos.X > w.Pos.X ? 1 : -1;
        if (t < delay) { w.St.Pose = Pose.Stand; return false; }
        float k = (t - delay) / 0.6f;
        w.St.Pose = Pose.Surprise;
        w.St.MouthO = true;
        w.St.JumpY = -MathF.Sin(Math.Clamp(k, 0, 1) * MathF.PI) * 58f;
        return k >= 1;
    }
    public override void End(Worker w) { w.St.JumpY = 0; w.St.MouthO = false; }
}

/// <summary>Prend son élan avec l'icône au-dessus de la tête, puis la lance sur l'autre.</summary>
class ThrowStep(CarryCtx ctx, Duel duel, Worker target) : Step
{
    float t;
    IconHandle h;
    bool thrown;

    public override void Begin(Worker w) { h = ctx.H; }

    public override bool Update(Worker w, float dt)
    {
        if (h == null) return true;
        t += dt;
        int dir = target.Pos.X >= w.Pos.X ? 1 : -1;
        w.Facing = dir;
        if (!thrown)
        {
            w.St.Pose = Pose.Stand;
            w.St.ArmsUp = true;
            float k = Art.Ease(t / 0.4f);
            var c = w.CarriedIconCenter(h.OrigGlyph.Height);
            h.CenterAt(new PointF(c.X - dir * 14 * w.S * k, c.Y + 5 * w.S * k));
            if (t < 0.45f) return false;
            thrown = true;
            ctx.H = null;
            w.St.ArmsUp = false;
            duel.Launch(w, h, target);
            t = 0;
        }
        w.St.Pose = Pose.Throw;
        return t >= 0.5f;
    }

    public override void End(Worker w)
    {
        w.St.ArmsUp = false;
        // pas encore lancée : en mode normal elle reste à lui, et lui échappe des mains (voir Worker.ReleaseIcons)
        if (!thrown && w.App.Cfg.Fixed) { h?.Restore(); ctx.H = null; }
    }
}

// ============================================================================
//  Discussion
// ============================================================================
class Chat : Scene
{
    static readonly string[][] Talks =
    {
        new[] { "T'as vu le match hier ?", "Ouais… quelle purge." },
        new[] { "Il fait beau aujourd'hui.", "C'est le fond d'écran, banane." },
        new[] { "Le chef a dit quoi ?", "Rien. Comme d'hab.", "Parfait." },
        new[] { "Tu trouves pas qu'il y a trop d'icônes ?", "Moi j'aime bien, ça fait du boulot." },
        new[] { "On mange quoi ce midi ?", "Sandwich. Comme tous les jours." },
        new[] { "T'as pas vu mon marteau ?", "Il est dans ta caisse…", "Ah." },
        new[] { "Tu crois qu'il nous regarde ?", "Qui ça ?", "Le curseur." },
        new[] { "Encore une fuite ce matin…", "C'est la tuyauterie de Windows.", "Faudrait une mise à jour." },
        new[] { "Tu ranges toujours comme ça ?", "C'est du rangement créatif." },
        new[] { "On a fini le planning ?", "Quel planning ?" },
        new[] { "J'ai rêvé de la corbeille cette nuit.", "Pleine ou vide ?", "…Pleine." },
        new[] { "Si on faisait une pause ?", "Je croyais que tu demanderais jamais." },
        new[] { "C'est toi qui as mis la tache là ?", "Quelle tache ?", "Répète un peu ?!" },
    };

    readonly string[] lines;
    int ph, i;
    float wait;
    readonly bool coffee, quarrel;

    public Chat(App app, Worker a, Worker b, int talk = -1) : base(app, a, b)
    {
        lines = Talks[talk >= 0 && talk < Talks.Length ? talk : R.Next(Talks.Length)];
        coffee = lines[0] == "Si on faisait une pause ?";
        quarrel = lines[^1] == "Répète un peu ?!";
    }

    protected override void Begin()
    {
        A.SinceChat = B.SinceChat = 0;
        int side = A.Pos.X <= B.Pos.X ? -1 : 1;
        var spot = new PointF(B.Pos.X + side * 62 * S, B.Pos.Y);
        if (!Screen.FromPoint(Point.Round(B.Pos)).WorkingArea.Contains(Point.Round(spot))) spot = new PointF(B.Pos.X - side * 62 * S, B.Pos.Y);
        Do(A, new WalkStep(() => spot, 80), new FaceStep(B, 0.2f));
        Do(B, new FaceStep(A, 0.3f));
        A.Stat("discussions"); B.Stat("discussions");
    }

    protected override void Update(float dt)
    {
        switch (ph)
        {
            case 0:
                if (BothIdle) { ph = 1; wait = 0.2f; App.Trace($"chat: {A.Name} at {A.Pos}, {B.Name} at {B.Pos}"); }
                break;
            case 1:
                wait -= dt;
                if (wait > 0) break;
                if (i < lines.Length)
                {
                    (i % 2 == 0 ? A : B).Say(lines[i], 2.3f);
                    App.Trace($"chat {(i % 2 == 0 ? A : B).Name}: {lines[i]}");
                    wait = 2.6f;
                    i++;
                    break;
                }
                ph = 2;
                if (quarrel && App.Cfg.Fights && Duel.Possible(A, B)) { Finish(); new Duel(App, B, A, "Ah ouais ? Attrape ça !").Start(); return; }
                if (!coffee && R.NextDouble() < 0.5)
                {
                    Do(A, new ActionStep(w => w.Say("Tope là !", 1.4f)), new HighFiveStep(B, true));
                    Do(B, new HighFiveStep(A, false));
                }
                break;
            default:
                if (!BothIdle) break;
                App.Trace("chat finished");
                Finish();
                if (coffee)
                {
                    A.PlanBreak(Prop.Coffee);
                    B.Enqueue(new IdleStep(0.8f), new ActionStep(w => w.PlanJoinBreak(A)));
                }
                break;
        }
    }
}

// ============================================================================
//  Bagarre : ils se lancent des icônes (pour de vrai) à tour de rôle
// ============================================================================
class Duel : Scene
{
    static readonly string[] Provoke = { "C'est toi qui m'as piqué mon marteau ?!", "T'as encore bu mon café !", "Qui a mis le bazar dans MES icônes ?!", "Tu ranges n'importe comment !", "T'as rayé ma caisse !" };
    static readonly string[] Retort = { "Quoi ?! Même pas vrai !", "Tu veux te battre ?!", "Viens donc, si t'oses !", "Ah ouais ? Attrape ça !" };
    static readonly string[] ThrowLines = { "Prends ça !", "Attrape !", "Livraison express !", "Celle-là est pour toi !", "Raccourci clavier !" };
    static readonly string[] Ouch = { "Aïe !", "Ouille !", "Hé ! Ça fait mal !" };
    static readonly string[] Dodged = { "Raté !", "Même pas mal !", "Trop lent !", "Hop, esquivé !" };
    static readonly string[] Missed = { "Grr…", "La prochaine sera la bonne.", "Tu perds rien pour attendre !" };
    static readonly string[] Win = { "Et c'est qui le patron ?", "Victoire !", "Champion du bureau !" };
    static readonly string[] Lose = { "Ok, ok… t'as gagné.", "Je me suis laissé faire.", "Pff… c'est de la triche." };
    static readonly string[] NoAmmo = { "Plus de munitions !", "Y'a plus rien à lancer…" };

    class Shot
    {
        public IconHandle H;
        public PointF P, V;
        public float Ground, Half, W, Age, Eta;
        public Worker From, Target;
        public bool Dodge, Hit, Flying = true, Cracked, Done;
    }

    enum Ph { Intro, Rounds, Outro, Tidy, MakeUp }
    Ph ph;
    readonly string provoke;
    readonly List<Shot> shots = new();
    readonly HashSet<string> reserved = new();
    readonly Dictionary<Worker, int> hits = new();
    Rectangle arena;
    Worker thrower;
    Shot live;
    int throws, maxThrows, dry;
    float pause;

    public Duel(App app, Worker a, Worker b, string provoke = null) : base(app, a, b)
    {
        this.provoke = provoke;
        hits[a] = 0; hits[b] = 0;
    }

    /// <summary>Assez d'icônes à lancer sur l'écran de <paramref name="a"/>, et le droit de les bouger.</summary>
    public static bool Possible(Worker a, Worker b)
    {
        if (a == null || b == null || a.App.Cfg.Fixed || !IconMover.CanMove || a.App.Scenes.Any(s => s is Duel && !s.Over)) return false;
        var wa = Screen.FromPoint(Point.Round(a.Pos)).WorkingArea;
        if (wa.Height < 420 * a.S || wa.Width < 700 * a.S) return false;
        int n = a.App.Icons.Count(i => !a.App.IconBusy(i.Name) && a.CarryOk(i.Glyph) && wa.Contains(Point.Round(Worker.Center(i.Glyph))));
        return n >= 4;
    }

    public override bool Uses(string icon) => reserved.Contains(icon);

    protected override void Begin()
    {
        A.SinceFight = B.SinceFight = 0;
        App.Trace($"duel start {A.Name} vs {B.Name}");
        arena = Screen.FromPoint(Point.Round(A.Pos)).WorkingArea;
        int dir = A.Pos.X <= B.Pos.X ? 1 : -1;
        float lane = Math.Clamp((A.Pos.Y + B.Pos.Y) / 2, arena.Top + 300 * S, arena.Bottom - 20 * S);
        float cx = Math.Clamp((A.Pos.X + B.Pos.X) / 2, arena.Left + 230 * S, arena.Right - 230 * S);
        var pa = new PointF(cx - dir * 180 * S, lane);
        var pb = new PointF(cx + dir * 180 * S, lane);
        maxThrows = R.Next(4, 7);
        App.Trace($"arena {arena} lane={lane:0} pa={pa} pb={pb} max={maxThrows}");
        thrower = A;
        Do(A, new ActionStep(w => w.Bang(0.8f)), new IdleStep(0.6f), new ActionStep(w => w.Say(provoke ?? Pick(Provoke), 2.4f)),
              new FaceStep(B, 1.8f), new WalkStep(() => pa, 110), new FaceStep(B, 0.3f));
        Do(B, new IdleStep(0.7f), new SurpriseStep(0.6f), new FaceStep(A, 1.3f), new ActionStep(w => w.Say(Pick(Retort), 2.2f)),
              new IdleStep(0.6f), new WalkStep(() => pb, 110), new FaceStep(A, 0.3f));
    }

    DesktopIcon Ammo(Worker t)
    {
        var o = Other(t);
        int side = Math.Sign(t.Pos.X - o.Pos.X);
        return App.Icons
            .Where(i => !reserved.Contains(i.Name) && !App.IconBusy(i.Name) && t.CarryOk(i.Glyph) && arena.Contains(Point.Round(Worker.Center(i.Glyph))))
            .Select(i => (I: i, P: t.CarryPoint(i.Glyph)))
            .Where(x => Math.Sign(x.P.X - o.Pos.X) == side && MathF.Abs(x.P.X - o.Pos.X) > 150 * S && Worker.Dist(t.Pos, x.P) < 750 * S)
            .OrderBy(x => Worker.Dist(t.Pos, x.P) * (0.7 + R.NextDouble() * 0.6))
            .Select(x => x.I).FirstOrDefault();
    }

    /// <summary>L'icône quitte ses mains : vol en cloche vers la cible.</summary>
    public void Launch(Worker from, IconHandle h, Worker target)
    {
        var g = h.Glyph;
        var p = Worker.Center(g);
        bool dodge = R.NextDouble() < 0.4;
        float half = g.Height / 2;
        float ground = MathF.Min(target.Pos.Y, arena.Bottom) - half;
        var aim = new PointF(target.Pos.X, dodge ? ground - 6 * S : target.Pos.Y - 42 * S);
        float dx = aim.X - p.X, dy = aim.Y - p.Y;
        float T = Math.Clamp(MathF.Abs(dx) / (560 * S), 0.55f, 1.25f);
        float G = 1500 * S;
        h.Owner = this;
        var s = new Shot
        {
            H = h, P = p, V = new PointF(dx / T, dy / T - 0.5f * G * T), Ground = ground, Half = half, W = g.Width,
            From = from, Target = target, Dodge = dodge, Eta = T,
        };
        shots.Add(s);
        live = s;
        if (R.NextDouble() < 0.6) from.Say(Pick(ThrowLines), 1.4f);
        App.Trace($"launch {h.Name} by {from.Name} from {p} to {aim} T={T:0.00} dodge={dodge}");
        if (dodge) Push(target, new DodgeStep(from, MathF.Max(0, T - 0.32f)), new ActionStep(w => w.Say(Pick(Dodged), 1.6f)));
    }

    protected override void Update(float dt)
    {
        foreach (var s in shots) StepShot(s, dt);
        if (pause > 0) { pause -= dt; return; }
        switch (ph)
        {
            case Ph.Intro:
                if (BothIdle) { ph = Ph.Rounds; pause = 0.3f; }
                break;

            case Ph.Rounds:
            {
                if (!BothIdle || live != null && live.Flying) break;
                if (live != null)
                {
                    if (!live.Hit && !live.Dodge && R.NextDouble() < 0.7) live.From.Say(Pick(Missed), 1.6f);
                    live = null;
                    pause = 0.5f;
                    break;
                }
                if (throws >= maxThrows || hits.Values.Any(n => n >= 2) || dry >= 2) { ph = Ph.Outro; Outro(); break; }
                var t = thrower;
                var o = Other(t);
                thrower = o;
                var ic = Ammo(t);
                if (ic == null) { App.Trace($"no ammo for {t.Name}"); dry++; t.Say(Pick(NoAmmo), 1.8f); pause = 1.2f; break; }
                dry = 0;
                throws++;
                reserved.Add(ic.Name);
                App.Trace($"round {throws}: {t.Name} goes for {ic.Name} at {ic.Glyph}");
                var ctx = new CarryCtx { Icon = ic };
                Do(t, new WalkStep(() => t.CarryPoint(ic.Glyph), 130, run: true),
                      new CarryStep(ctx, CarryStep.Mode.Lift, null, 0.4f),
                      new ThrowStep(ctx, this, o));
                break;
            }

            case Ph.Outro:
                if (BothIdle && shots.All(s => !s.Flying)) { ph = Ph.Tidy; App.Trace("tidy"); Tidy(); }
                break;

            case Ph.Tidy:
                if (shots.All(s => s.Done && !App.Loose.Holds(s.H)) && BothIdle)
                {
                    ph = Ph.MakeUp;
                    Do(A, new ActionStep(w => w.Say("Sans rancune ?", 1.8f)), new IdleStep(1.6f));
                    Do(B, new IdleStep(1.2f), new ActionStep(w => w.Say(R.NextDouble() < 0.5 ? "Sans rancune." : "Ouais… pause café ?", 2f)), new IdleStep(0.8f));
                }
                break;

            default:
                if (BothIdle) { App.Trace("duel finished"); Finish(); }
                break;
        }
    }

    void Outro()
    {
        int ha = hits[A], hb = hits[B];
        App.Trace($"outro hits {A.Name}={ha} {B.Name}={hb}");
        var winner = ha < hb ? A : hb < ha ? B : null;
        if (winner == null)
        {
            Do(A, new ActionStep(w => w.Say("Bon… match nul ?", 1.8f)), new IdleStep(1.4f));
            Do(B, new IdleStep(1f), new ActionStep(w => w.Say("Match nul.", 1.6f)), new IdleStep(0.6f));
            return;
        }
        var loser = Other(winner);
        winner.Stat("bagarres gagnées");
        Do(winner, new ActionStep(w => w.Say(Pick(Win), 2.2f)), new ThumbsStep(1.8f, hop: true));
        Do(loser, new IdleStep(0.9f), new ActionStep(w => w.Say(Pick(Lose), 2.2f)), new IdleStep(1.2f));
    }

    /// <summary>Après la bagarre : chaque icône a déjà filé vers une case libre (voir <see cref="Hand"/>), on attend qu'elles soient posées.</summary>
    void Tidy()
    {
        A.Say(R.NextDouble() < 0.5 ? "On laisse comme ça, c'est plus joli." : "Bah… on rangera demain.", 2.4f);
        foreach (var s in shots) if (!s.Done) Hand(s);
    }

    /// <summary>
    /// L'icône a fini de voler : elle glisse en sautillant jusqu'à la case libre la plus proche et y reste
    /// (jamais par-dessus une autre). Une icône qui a pris un sale coup peut se fissurer en se posant.
    /// </summary>
    void Hand(Shot s)
    {
        s.Done = true;
        s.Flying = false;
        bool cracked = s.Cracked;
        App.Trace($"hand {s.H.Name} at {s.P} cracked={cracked}");
        App.Loose.Throw(s.H, s.P, PointF.Empty, s.P.Y, name =>
        {
            App.Trace($"settled {name} at {App.GlyphOf(name)}");
            if (cracked && App.Wear.Rate > 0) App.Wear.Spawn(WearKind.Crack, null, -1, name);
        });
    }

    Worker Near(PointF p) => Worker.Dist(A.Pos, p) <= Worker.Dist(B.Pos, p) ? A : B;

    void StepShot(Shot s, float dt)
    {
        if (s.Done || !s.Flying) return;

        float G = 1500 * S;
        s.Age += dt;
        s.V = new PointF(s.V.X, s.V.Y + G * dt);
        s.P = new PointF(s.P.X + s.V.X * dt, s.P.Y + s.V.Y * dt);

        // en pleine poire
        var tg = s.Target;
        if (!s.Dodge && !s.Hit && !tg.IsRagdoll && tg.Scene == this)
        {
            var body = new PointF(tg.Pos.X, tg.Pos.Y - 42 * S);
            if (Worker.Dist(s.P, body) < s.Half + 16 * S)
            {
                s.Hit = true;
                hits[tg]++;
                App.Trace($"HIT {tg.Name} with {s.H.Name} at {s.P}");
                tg.Stat("icônes reçues");
                s.From.Stat("tirs réussis");
                tg.Knock(MathF.Sign(s.V.X) * 420 * S, -300 * S);
                tg.Say(Pick(Ouch), 1.4f);
                tg.Fx.Twinkles(s.P.X, s.P.Y, 14 * S, 7, S);
                s.Cracked = R.NextDouble() < 0.35;
                s.V = new PointF(-s.V.X * 0.25f, -260 * S);
            }
        }

        // bords de l'écran
        if (s.P.X - s.Half < arena.Left) { s.P = new PointF(arena.Left + s.Half, s.P.Y); s.V = new PointF(MathF.Abs(s.V.X) * 0.5f, s.V.Y); }
        if (s.P.X + s.Half > arena.Right) { s.P = new PointF(arena.Right - s.Half, s.P.Y); s.V = new PointF(-MathF.Abs(s.V.X) * 0.5f, s.V.Y); }
        if (s.P.Y - s.Half < arena.Top) { s.P = new PointF(s.P.X, arena.Top + s.Half); s.V = new PointF(s.V.X, MathF.Abs(s.V.Y) * 0.3f); }

        // le sol (la ligne des pieds de la cible)
        // (lancée d'en dessous de la ligne de sol, elle monte d'abord : le sol ne compte qu'en descendant)
        if (s.V.Y >= 0 && s.P.Y >= s.Ground)
        {
            s.P = new PointF(s.P.X, s.Ground);
            if (s.V.Y > 170 * S)
            {
                if (s.V.Y > 700 * S && R.NextDouble() < 0.25) s.Cracked = true;
                s.V = new PointF(s.V.X * 0.55f, -s.V.Y * 0.32f);
                var w = Near(s.P);
                w.Fx.Dust(s.P.X, s.Ground + s.Half, S);
                w.Fx.Dust(s.P.X, s.Ground + s.Half, S);
            }
            else
            {
                s.V = new PointF(s.V.X * MathF.Exp(-7 * dt), 0);
                if (MathF.Abs(s.V.X) < 25 * S) s.Flying = false;
            }
        }
        s.H.CenterAt(s.P);
        if (s.Age > 6) s.Flying = false;
        // arrêtée : elle file aussitôt vers une case libre
        if (!s.Flying) Hand(s);
    }

    protected override void Cleanup(bool aborted)
    {
        App.Trace($"duel cleanup aborted={aborted}");
        // bagarre interrompue : les icônes en vol retombent et restent où elles tombent (sauf icônes fixes)
        foreach (var s in shots)
        {
            if (s.Done) continue;
            s.Done = true;
            if (App.Cfg.Fixed) s.H.Restore();
            else App.Loose.Throw(s.H, s.P, s.Flying ? s.V : PointF.Empty, s.Ground);
        }
        reserved.Clear();
        if (aborted)
            foreach (var w in new[] { A, B })
                if (!w.IsRagdoll && !w.MouseGrabbing) w.Say("Hé ! On n'avait pas fini !", 2f);
    }
}
