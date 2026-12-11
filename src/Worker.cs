using System.Drawing.Drawing2D;

namespace Ouvrier;

/// <summary>L'ouvrier : position, petite IA à base d'étapes, ragdoll, bulles de dialogue.</summary>
partial class Worker
{
    public readonly App App;
    public PointF Pos;
    public int Facing = 1;
    public float S => App.Scale;
    public readonly CharState St = new();
    public readonly Particles Fx = new();
    public readonly Random R = new();
    public bool Building;
    public float SinceBreak = 20f, SinceNap = 40f, SinceChat = 25f, SinceFight = 100f;
    public readonly Look Look;
    public string Name => Look.Name;
    /// <summary>Sa fenêtre transparente (une par ouvrier).</summary>
    public LayeredWindow Win;
    /// <summary>Souris : clic en attente (taquiner ou attraper ?) / en train de le tenir.</summary>
    public bool MousePending, MouseGrabbing;
    public Point DownPos;
    public double DownT;
    /// <summary>Ce qu'il fait en ce moment (« wander », « break », « build »…), pour que l'équipe se coordonne.</summary>
    public string Activity = "idle";
    /// <summary>L'icône sur laquelle porte son plan en cours (pour que l'autre ne la prenne pas).</summary>
    public string TargetIcon;
    /// <summary>Il s'en va (on a renvoyé l'ouvrier) : il sort de l'écran puis disparaît.</summary>
    public bool Leaving, Gone;
    float walked;
    bool knocked, flung;
    /// <summary>Force le coup de pied rageur au prochain lancer (tests).</summary>
    public bool NextKick;
    public float SinceTele = 120f;
    /// <summary>Le télescopique qu'il conduit (null s'il est à pied).</summary>
    public Telehandler Tele;
    /// <summary>Il est sorti de l'écran (parti chercher l'engin) : on ne le dessine pas.</summary>
    public bool Offstage;
    TeleJob teleJob;
    DateTime lunchDay;
    Site helpSite;

    Step cur;
    readonly Queue<Step> steps = new();
    float time, blinkTimer = 2.5f, blinkHold;
    string bubble; float bubbleT, bubbleAge; bool bang;
    string lastIcon;
    Site currentSite;
    Damage currentDamage;
    public Hammock Ham;
    Font fontCache; float fontS;

    // ragdoll
    Ragdoll rag;
    bool dragging;
    float ragT, settleT, impactCd;

    static readonly string[] RepairStart = { "Hmm, celle-là grince…", "Petit coup de marteau !", "Qui a encore cassé ça ?", "Inspection de routine.", "On resserre les pixels.", "Ça a pris l'humidité…" };
    static readonly string[] RepairDone = { "Nickel !", "Comme neuve !", "Réparé !", "Du travail de pro.", "Et hop !", "Garantie 10 ans." };
    static readonly string[] SmokeStart = { "Pause clope !", "Petite pause bien méritée…", "Je souffle 5 minutes.", "Le chef regarde pas ?" };
    static readonly string[] CoffeeStart = { "Pause café !", "Un petit noir…", "Le café, c'est sacré." };
    static readonly string[] BreakEnd = { "Allez, au boulot !", "Bon… on y retourne.", "C'est reparti !" };
    static readonly string[] Wander = { "*sifflote*", "La la la…", "Tout est en ordre ici.", "Belle journée pour bosser." };
    static readonly string[] Travel = { "Je vais voir à côté !", "Inspection de l'autre écran.", "Y'a du boulot par là-bas ?" };
    static readonly string[] Arrived = { "Tiens, c'est calme ici.", "Rien à signaler.", "Joli coin." };
    static readonly string[] NapStart = { "Petite sieste…", "Juste 5 minutes…", "Je repose mes yeux." };
    static readonly string[] NapEnd = { "Hein ?! Je dormais pas !", "Bien reposé !", "Quoi ? J'inspectais le sol." };
    static readonly string[] SweepStart = { "Un coup de balai !", "C'est plein de poussière ici…", "Faut que ça brille." };
    static readonly string[] SweepUnder = { "Faut nettoyer en dessous aussi.", "Hop, on soulève !", "Y'a des miettes là-dessous…" };
    static readonly string[] CarryStart = { "Je déménage celle-là !", "Hop, un petit tour !", "Elle est lourde, dis donc…" };
    static readonly string[] CarryThere = { "Elle serait pas mieux ici ?", "Hmm… pas mal ici.", "Ou alors ici ?" };
    static readonly string[] Grabbed = { "Waaah !", "Lâche-moi !", "Hé ho !", "Je vole !", "Pas les cheveux !" };
    static readonly string[] Thrown = { "Wiiiii !", "Aaaaah !", "Au secours !" };
    static readonly string[] AfterThrow = { "Aïe…", "J'ai la tête qui tourne…", "Pas cool ça…", "Ça va, ça va…", "Je vais le dire au syndicat !" };
    static readonly string[] Poked = { "Hé !", "Ça chatouille !", "Quoi ?", "Je bosse, là !", "Oui chef ?" };

    public Worker(App app, Look look) { App = app; Look = look ?? Look.Gege; }

    /// <summary>L'autre ouvrier de l'équipe (ou null s'il est seul).</summary>
    public Worker Mate => App.Crew.FirstOrDefault(w => w != this && !w.Leaving);

    /// <summary>Peut être embarqué dans une activité à deux (discussion, bagarre…).</summary>
    public bool Available => rag == null && !Building && Ham == null && !Leaving && !MouseGrabbing && !MousePending
                             && cur is not SceneStep && Activity is "idle" or "wander" or "sweep" or "stretch" or "repair" or "travel";

    /// <summary>Occupé à quelque chose qu'on n'interrompt pas depuis le menu.</summary>
    public bool Busy => Building || rag != null || Tele != null || Offstage || Barrow != null;
    public bool Driving => Tele != null;
    /// <summary>Il tient une icône qu'il déplace pour de bon (pas un petit mouvement).</summary>
    public bool MovesIcons => Tele != null || Offstage || Barrow != null || IconMover.Live.Any(h => h.Owner == this && !h.Light);
    public bool CarryingIcon => St.ArmsUp && IconMover.Live.Any(h => h.Owner == this && !h.Light);
    /// <summary>Icône réservée par son plan en cours (en plus de <see cref="TargetIcon"/>).</summary>
    public bool Claims(string name) => teleJob != null && teleJob.Uses(name) || barrowJob != null && barrowJob.Uses(name);

    public bool OnBreak => cur is SitBreakStep;
    public Prop BreakProp => St.Prop;
    public Scene Scene => cur is SceneStep ss ? ss.Sc : null;
    public Step SceneSub => cur is SceneStep ss ? ss.Sub : null;

    public void Stat(string what, double n = 1) => App.Stats.Add(Look.Key, what, n);

    string Pick(string[] a) => a[R.Next(a.Length)];
    float Rf(float a, float b) => a + (float)R.NextDouble() * (b - a);

    // ---------------- boucle ----------------
    public void Update(float dt)
    {
        time += dt;
        St.Time = time;
        SinceBreak += dt; SinceNap += dt; SinceChat += dt; SinceFight += dt; SinceTele += dt; SinceBarrow += dt; SinceDance += dt; SinceBenne += dt; SinceFoot += dt; SinceJuggle += dt;
        IconMover.Owner = this;

        blinkTimer -= dt;
        if (blinkTimer <= 0) { blinkHold = 0.12f; blinkTimer = 2f + (float)R.NextDouble() * 3.5f; }
        blinkHold -= dt;
        St.Blink = blinkHold > 0;

        if (rag != null) UpdateRag(dt);
        else
        {
            if (cur == null)
            {
                if (steps.Count == 0) Decide();
                cur = steps.Dequeue();
                cur.Begin(this);
            }
            if (cur.Update(this, dt)) { cur.End(this); cur = null; }
        }

        if (Ham != null) UpdateHammock(dt);
        Barrow?.Sync(dt);
        IconMover.Owner = null;
        Fx.Update(dt);
        if (bubbleT > 0) { bubbleT -= dt; bubbleAge += dt; }
    }

    /// <summary>Rejoint une activité à deux : il lâche ce qu'il faisait et suit le scénario.</summary>
    public void JoinScene(Scene sc)
    {
        if (cur != null || steps.Count > 0) Interrupt();
        Activity = "scene";
        Enqueue(new SceneStep(sc));
    }

    /// <summary>Il se prend une icône : il part en pantin avec un élan, puis se relève sur place.</summary>
    public void Knock(float vx, float vy)
    {
        if (rag != null) return;
        St.ArmsUp = false; St.JumpY = 0; St.MouthO = false;
        rag = new Ragdoll(Pos, Facing, S, SystemInformation.VirtualScreen, Pos.Y);
        for (int i = 0; i < Ragdoll.N; i++) rag.O[i] = new PointF(rag.P[i].X - vx / 120f, rag.P[i].Y - vy / 120f);
        dragging = false; ragT = settleT = 0;
        knocked = true;
        St.Scared = true; St.Dizzy = false; St.EyesClosed = false;
    }

    public void Enqueue(params Step[] s) { foreach (var x in s) steps.Enqueue(x); }

    /// <summary>Place des étapes en tête de file (avant celles déjà prévues).</summary>
    public void Insert(params Step[] s)
    {
        var rest = steps.ToArray();
        steps.Clear();
        foreach (var x in s) steps.Enqueue(x);
        foreach (var x in rest) steps.Enqueue(x);
    }

    /// <summary>Abandonne le plan en cours (depuis une étape).</summary>
    public void AbortPlan(string say)
    {
        steps.Clear();
        if (say != null) Say(say, 2.2f);
    }

    public void Interrupt()
    {
        var c = cur;
        cur = null;
        c?.End(this);
        steps.Clear();
        ReleaseIcons();
        DropBarrow();
        TargetIcon = null;
        St.Sack = false;
        teleJob = null;
        Tele = null;
        if (Offstage) { Offstage = false; Pos = ClampToScreens(Pos); }
        Activity = "idle";
        if (helpSite != null) { helpSite.Helper = null; helpSite = null; }
        St.EyesClosed = St.Wink = St.MouthO = St.ArmsUp = St.Dizzy = St.Rope = false;
        St.JumpY = 0; St.HandToMouth = 0; St.LookX = 0; St.Snot = 0;
        if (St.Pose == Pose.Lounge) St.Pose = Pose.Stand;
        if (currentSite != null) { currentSite.Claimed = false; currentSite = null; }
        ReleaseFix();
        Ham = null;
        Building = false;
    }

    /// <summary>
    /// Ce qu'il tenait quand on l'a interrompu : les petits mouvements reviennent en place,
    /// une icône portée lui échappe et tombe à ses pieds (elle reste où elle tombe).
    /// </summary>
    void ReleaseIcons()
    {
        foreach (var h in IconMover.Live.Where(h => h.Owner == this).ToList())
        {
            if (h.Light || App.Cfg.Fixed) { h.Restore(); continue; }
            float half = h.Glyph.Height / 2;
            App.Loose.Drop(h, MathF.Max(Center(h.Glyph).Y, Pos.Y - 2 * S - half));
        }
    }

    public void Say(string text, float dur = 2.8f)
    {
        if (!App.Cfg.Talk || text == null) return;
        bubble = text; bubbleT = dur; bubbleAge = 0; bang = false;
    }
    public void Bang(float dur = 1f) { bubble = "!"; bubbleT = dur; bubbleAge = 0; bang = true; }

    public PointF ToWorld(PointF local) => new(Pos.X + local.X * S * Facing, Pos.Y + (local.Y + St.JumpY) * S);

    /// <summary>Vitesse de marche actuelle (px/s) : il démarre, accélère, ralentit en arrivant et dans les demi-tours.</summary>
    float walkV, lastWalkT = -9;
    /// <summary>Son allure à lui (un peu différente pour chacun, plus lente chez le flemmard).</summary>
    float Pace => (Look.Key == "Momo" ? 0.93f : 1f) * (Look.Mood == Mood.Flemmard ? 0.9f : Look.Mood == Mood.Bosseur ? 1.06f : 1f);

    public bool MoveToward(PointF t, float speed, float dt)
    {
        St.Pose = Pose.Walk;
        float dx = t.X - Pos.X, dy = t.Y - Pos.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        float target = speed * S * Pace;
        if (time - lastWalkT > 0.15f) walkV = target * 0.3f;         // il repart de l'arrêt
        lastWalkT = time;
        if (d < 1f) { Pos = t; St.WalkSpeed = walkV / (90 * S); return true; }
        if (MathF.Abs(dx) > 2 * S && (dx > 0 ? 1 : -1) != Facing) walkV *= 0.45f; // demi-tour : il freine
        walkV += (target - walkV) * MathF.Min(1, dt * 5f);
        // les derniers pas sont plus courts (sans jamais s'arrêter avant d'arriver)
        float v = MathF.Min(walkV, MathF.Max(target * 0.35f, d * 4.5f));
        float step = MathF.Min(d, v * dt);
        Pos = new PointF(Pos.X + dx / d * step, Pos.Y + dy / d * step);
        walked += step / S;
        if (MathF.Abs(dx) > 0.5f) Facing = dx > 0 ? 1 : -1;
        St.WalkPhase += step / (S * 4.5f);
        St.WalkSpeed = v / (90 * S);
        return step >= d - 0.01f;
    }

    // ------------- géométrie -------------
    public PointF StandPoint(RectangleF icon, int side)
    {
        float x = side > 0 ? icon.Left + 6 * S - Art.HitPoint.X * S : icon.Right - 6 * S + Art.HitPoint.X * S;
        float y = icon.Top + icon.Height / 2 - Art.HitPoint.Y * S;
        return new PointF(x, y);
    }

    public PointF SweepPoint(RectangleF icon, int side)
    {
        float reach = (Art.BroomTip.X - 6) * S;
        float x = side > 0 ? icon.Left - reach : icon.Right + reach;
        return new PointF(x, icon.Bottom + 3 * S);
    }

    /// <summary>Point où il se tient pour porter l'icône au-dessus de sa tête.</summary>
    public PointF CarryPoint(RectangleF icon) => new(icon.X + icon.Width / 2, icon.Bottom + (-Art.CarryHandsY + 2) * S);

    /// <summary>Centre de l'icône portée, pour des pieds en <paramref name="feet"/>.</summary>
    public PointF CarriedIconCenter(float iconH)
    {
        float bob = St.Pose == Pose.Walk ? Art.WalkBob(St) : 0;
        return new PointF(Pos.X, Pos.Y + (Art.CarryHandsY - 2 + bob) * S - iconH / 2);
    }

    static bool OnAnyScreen(PointF p, float margin)
    {
        foreach (var s in Screen.AllScreens)
        {
            var b = s.WorkingArea;
            if (p.X >= b.Left + margin && p.X <= b.Right - margin && p.Y >= b.Top && p.Y <= b.Bottom) return true;
        }
        return false;
    }

    public int ChooseSide(RectangleF icon, Func<RectangleF, int, PointF> stand = null)
    {
        stand ??= StandPoint;
        var l = stand(icon, 1); var r = stand(icon, -1);
        bool lok = OnAnyScreen(l, 18 * S), rok = OnAnyScreen(r, 18 * S);
        if (lok && !rok) return 1;
        if (rok && !lok) return -1;
        return Dist(Pos, l) <= Dist(Pos, r) ? 1 : -1;
    }

    public static float Dist(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return MathF.Sqrt(dx * dx + dy * dy); }
    public static PointF Center(RectangleF r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>Pour changer d'écran : passe par le bord commun aux deux écrans.</summary>
    public PointF? Waypoint(PointF from, PointF to)
    {
        var a = Screen.FromPoint(Point.Round(from)).Bounds;
        var b = Screen.FromPoint(Point.Round(to)).Bounds;
        if (a == b) return null;
        float t;
        if (Math.Abs(a.Right - b.Left) <= 2 || Math.Abs(b.Right - a.Left) <= 2)
        {
            float x = Math.Abs(a.Right - b.Left) <= 2 ? a.Right : a.Left;
            float lo = Math.Max(a.Top, b.Top) + 110 * S, hi = Math.Min(a.Bottom, b.Bottom) - 60 * S;
            if (lo > hi) return null;
            t = Math.Clamp((x - from.X) / (to.X - from.X == 0 ? 1 : to.X - from.X), 0, 1);
            return new PointF(x, Math.Clamp(from.Y + (to.Y - from.Y) * t, lo, hi));
        }
        if (Math.Abs(a.Bottom - b.Top) <= 2 || Math.Abs(b.Bottom - a.Top) <= 2)
        {
            float y = Math.Abs(a.Bottom - b.Top) <= 2 ? a.Bottom : a.Top;
            float lo = Math.Max(a.Left, b.Left) + 40 * S, hi = Math.Min(a.Right, b.Right) - 40 * S;
            if (lo > hi) return null;
            t = Math.Clamp((y - from.Y) / (to.Y - from.Y == 0 ? 1 : to.Y - from.Y), 0, 1);
            return new PointF(Math.Clamp(from.X + (to.X - from.X) * t, lo, hi), y);
        }
        return null;
    }

    PointF ClampToScreens(PointF p)
    {
        var wa = Screen.FromPoint(Point.Round(p)).WorkingArea;
        return new PointF(Math.Clamp(p.X, wa.Left + 70 * S, wa.Right - 70 * S), Math.Clamp(p.Y, wa.Top + 100 * S, wa.Bottom - 4));
    }

    PointF RandomNear(float range, Rectangle wa, float topMargin)
    {
        float m = 40 * S;
        float tx = Math.Clamp(Pos.X + Rf(-1, 1) * range, wa.Left + m, wa.Right - m);
        float ty = Math.Clamp(Pos.Y + Rf(-1, 1) * range * 0.6f, wa.Top + topMargin, wa.Bottom - 8 * S);
        return new PointF(tx, ty);
    }

    // ------------- effets -------------
    public void OnStrike() { var p = ToWorld(Art.HitPoint); Fx.Sparks(p.X, p.Y, Facing, S); }
    public void Wisp()
    {
        var p = ToWorld(Art.SitPropTop(St));
        if (St.Prop == Prop.Cig) Fx.Wisp(p.X, p.Y, S); else if (St.Prop == Prop.Coffee) Fx.Steam(p.X, p.Y, S);
    }
    public void Exhale() { var p = ToWorld(Art.SitMouth); Fx.Puff(p.X + Facing * 2 * S, p.Y, Facing, S); }
    public void FeetDust() { Fx.Dust(Pos.X - Facing * 4 * S, Pos.Y - 2 * S, S); }
    public void BroomDust(int n = 2, Color? c = null)
    {
        var p = ToWorld(new PointF(Art.BroomTip.X + MathF.Sin(St.SweepPhase) * 7f, 0));
        Fx.SweepDust(p.X, p.Y, Facing, S, n, c);
    }
    public void Snore() { var m = ToWorld(Art.NapMouth); Fx.Zzz(m.X, m.Y - 6 * S, S); }

    // ------------- décisions -------------
    void Decide()
    {
        TargetIcon = null;
        if (walked > 0) { Stat("mètres parcourus", walked * 0.021); walked = 0; }
        if (Leaving) { PlanLeave(); return; }

        var site = App.NextWaitingSite();
        if (site != null) { Activity = "build"; PlanBuild(site); return; }
        var help = App.SiteToHelp(this);
        if (help != null) { Activity = "build"; PlanHelpBuild(help); return; }

        // rythme de la journée
        var now = DateTime.Now;
        int h = now.Hour;
        bool night = h >= 22 || h < 6;
        bool friday = now.DayOfWeek == DayOfWeek.Friday && h >= 15;
        bool lunch = (h == 12 || h == 13 && now.Minute < 30) && lunchDay != now.Date;
        if (lunch && SinceBreak > 10) { lunchDay = now.Date; Activity = "break"; PlanLunch(); return; }
        double napK = night ? 3 : 1, workK = night ? 0.5 : 1, breakK = friday ? 1.7 : 1;
        // son caractère
        double fightK = 1, chatK = 1;
        switch (Look.Mood)
        {
            case Mood.Bosseur: workK *= 1.7; breakK *= 0.5; napK *= 0.4; break;
            case Mood.Flemmard: workK *= 0.55; breakK *= 1.9; napK *= 2.2; break;
            case Mood.Bagarreur: fightK = 2.8; break;
            case Mood.Bavard: chatK = 2.6; breakK *= 1.2; break;
        }

        bool icons = App.Icons.Count > 0;
        bool lift = icons && IconMover.CanMove;          // petits mouvements
        bool move = lift && !App.Cfg.Fixed;              // déplacements pour de bon
        bool multi = Screen.AllScreens.Length > 1;
        var dmg = App.Wear.Next(Pos);
        var mate = Mate;
        bool mateFree = mate != null && mate.Available && Dist(mate.Pos, Pos) < 1400 * S
                        && Screen.FromPoint(Point.Round(mate.Pos)).DeviceName == Screen.FromPoint(Point.Round(Pos)).DeviceName;
        bool joinBreak = mate != null && mate.OnBreak && SinceBreak > 15;
        bool fight = mateFree && App.Cfg.Fights && SinceFight > 150 && mate.SinceFight > 150 && Duel.Possible(this, mate);
        bool foot = mateFree && move && SinceFoot > 420 && mate.SinceFoot > 420 && Foot.Possible(this, mate);
        bool juggle = mateFree && move && SinceJuggle > 300 && mate.SinceJuggle > 300 && Juggle.Possible(this, mate);
        var opts = new List<(double W, string Act, Action A)>
        {
            (dmg != null ? 20 + 45 * dmg.Urgency : 0, "fix", () => PlanFix(dmg)),
            (App.Icons.Count >= 2 && SinceNap > 60 ? 5 * napK : 0, "hammock", () => { if (!PlanHammock()) PlanNap(); }),
            (icons ? 22 * workK : 0, "repair", () => PlanRepair(null)),
            (15, "wander", PlanWander),
            (multi ? 7 : 0, "travel", PlanTravel),
            (SinceBreak > 35 ? 8 * breakK : 0, "break", () => PlanBreak(Prop.Cig)),
            (SinceBreak > 35 ? 6 * breakK : 0, "break", () => PlanBreak(Prop.Coffee)),
            (SinceNap > 80 ? 6 * napK : 0, "nap", PlanNap),
            (9 * workK, "sweep", PlanSweep),
            (move ? 8 * workK : 0, "carry", () => { if (!PlanCarry()) PlanWander(); }),
            (lift ? 6 * workK : 0, "sweep", () => { if (!PlanSweepUnder()) PlanSweep(); }),
            (lift ? 7 * workK : 0, "push", () => { if (!PlanSweepPush()) PlanSweep(); }),
            (move && App.Cfg.Tele && SinceTele > 300 ? 2.5 * workK : 0, "tele", () => { if (!PlanTele()) PlanWander(); }),
            (move && SinceBarrow > 240 && App.Icons.Count >= 6 ? 3 * workK : 0, "barrow", () => { if (!PlanBarrow()) PlanWander(); }),
            (App.Cfg.Radio && App.Radio == null && !App.Crew.Any(c => c.Activity == "radio") ? 2 : 0, "radio", PlanRadio),
            (App.Radio != null && App.Ear.Playing && SinceDance > 90 ? 10 : 0, "dance", PlanDance),
            (App.Benne is BenneBox bn && bn.Full && SinceBenne > 420 ? 5 : 0, "benne", () => { if (!PlanBenneLook()) PlanWander(); }),
            (5, "stretch", () => Enqueue(new StretchStep(2.2f), new IdleStep(0.4f))),
            (6, "idle", () => Enqueue(new IdleStep(Rf(1.5f, 4f)))),
            // en équipe
            (joinBreak ? 14 * (Look.Mood == Mood.Bosseur ? 0.4 : 1) : 0, "break", () => PlanJoinBreak(mate)),
            (mateFree && SinceChat > 45 / chatK ? 6 * chatK : 0, "scene", () => new Chat(App, this, mate).Start()),
            (fight ? 3.5 * breakK * fightK : 0, "scene", () => new Duel(App, this, mate).Start()),
            (foot ? 2.5 * breakK : 0, "scene", () => new Foot(App, this, mate).Start()),
            (juggle ? 2.5 * breakK : 0, "scene", () => { if (Juggle.Make(App, this, mate) is Juggle j) j.Start(); else PlanWander(); }),
            (night && R.NextDouble() < 0.5 ? 3 : 0, "idle", () => { Say(Pick(NightLines), 2.4f); Enqueue(new StretchStep(1.6f), new IdleStep(1f)); }),
            (friday ? 2 : 0, "idle", () => { Say(Pick(FridayLines), 2.4f); Enqueue(new IdleStep(Rf(1.5f, 3f))); }),
        };
        double total = opts.Sum(o => o.W), r = R.NextDouble() * total;
        foreach (var o in opts)
        {
            if (o.W > 0 && (r -= o.W) <= 0) { Activity = o.Act; o.A(); return; }
        }
        Activity = "wander";
        PlanWander();
    }

    public void NotifyNewSite()
    {
        if (Busy) return;
        bool wasNapping = cur is NapStep;
        Interrupt();
        if (wasNapping) Say("Hein ?! Quoi ?", 1.2f);
    }

    DesktopIcon PickIcon(Func<DesktopIcon, bool> ok = null)
    {
        bool Ok(DesktopIcon i) => !App.IconBusy(i.Name, this) && (ok == null || ok(i));
        var icons = App.Icons.Where(i => i.Name != lastIcon && Ok(i)).ToList();
        if (icons.Count == 0) icons = App.Icons.Where(Ok).ToList();
        if (icons.Count == 0) return null;
        var pick = icons.OrderBy(i => Dist(Pos, Center(i.Glyph)) * (0.4 + R.NextDouble())).First();
        lastIcon = pick.Name;
        TargetIcon = pick.Name;
        return pick;
    }

    public void PlanRepair(string name)
    {
        var icon = name != null ? App.IconOf(name) : PickIcon();
        if (icon == null) { PlanWander(); return; }
        string n = icon.Name;
        TargetIcon = n;
        int side = ChooseSide(icon.Glyph);
        if (R.NextDouble() < 0.5) Say(Pick(RepairStart));
        Enqueue(
            new WalkStep(() => App.GlyphOf(n) is RectangleF g ? StandPoint(g, side) : null, 75),
            new HammerStep(() => App.GlyphOf(n), side, Rf(2.8f, 6.3f), null, 1, jolt: n),
            new ActionStep(w => { w.Say(Pick(RepairDone), 2f); w.Stat("réparations"); }),
            new ThumbsStep(1.5f, () => App.GlyphOf(n) is RectangleF g ? Center(g) : null),
            new IdleStep(0.5f));
    }

    public void PlanWander()
    {
        var wa = Screen.FromPoint(Point.Round(Pos)).WorkingArea;
        var target = RandomNear(650 * S, wa, 110 * S);
        if (R.NextDouble() < 0.2) Say(Pick(Wander), 2.2f);
        Enqueue(new WalkStep(() => target, 70), new IdleStep(Rf(0.8f, 2.8f)));
    }

    public void PlanTravel()
    {
        var here = Screen.FromPoint(Point.Round(Pos));
        var others = Screen.AllScreens.Where(s => s.DeviceName != here.DeviceName).ToArray();
        if (others.Length == 0) { PlanWander(); return; }
        var wa = others[R.Next(others.Length)].WorkingArea;
        var target = new PointF(Rf(wa.Left + 80 * S, wa.Right - 80 * S), Rf(wa.Top + 140 * S, wa.Bottom - 20 * S));
        Say(Pick(Travel), 2.4f);
        Enqueue(new WalkStep(() => target, 95),
                new ActionStep(w => { if (w.R.NextDouble() < 0.6) w.Say(Pick(Arrived), 2f); }),
                new IdleStep(Rf(1f, 2.5f)));
    }

    public void PlanBreak(Prop prop)
    {
        Activity = "break";
        Stat("pauses");
        Say(Pick(prop == Prop.Cig ? SmokeStart : prop == Prop.Sandwich ? LunchStart : CoffeeStart));
        Enqueue(new SitBreakStep(prop == Prop.Sandwich ? Rf(20f, 30f) : Rf(12f, 22f), prop));
        // il lui arrive de renverser son café… et de laisser la tache pour plus tard
        if (prop == Prop.Coffee && App.Wear.Rate > 0 && R.NextDouble() < 0.3)
            Enqueue(new ActionStep(w =>
            {
                w.App.Wear.Spawn(WearKind.Stain, new PointF(w.Pos.X + w.Facing * 14 * w.S, w.Pos.Y + 2 * w.S), 0);
                w.Say(Pick(Spilled), 2.4f);
            }));
        else Enqueue(new ActionStep(w => w.Say(Pick(BreakEnd), 2f)));
        Enqueue(new StretchStep(1.4f), new IdleStep(0.4f));
    }

    public void PlanNap()
    {
        Activity = "nap";
        Stat("siestes");
        Say(Pick(NapStart), 2.2f);
        Enqueue(new StretchStep(1.8f),
                new NapStep(Rf(16f, 28f)),
                new SurpriseStep(0.5f),
                new ActionStep(w => w.Say(Pick(NapEnd), 2.4f)),
                new IdleStep(0.8f));
    }

    public void PlanSweep()
    {
        var wa = Screen.FromPoint(Point.Round(Pos)).WorkingArea;
        var target = RandomNear(200 * S, wa, 110 * S);
        if (R.NextDouble() < 0.6) Say(Pick(SweepStart), 2.2f);
        Enqueue(new SweepStep(() => target, Rf(5f, 9f)), new IdleStep(0.6f));
    }

    public bool PlanSweepUnder()
    {
        var icon = PickIcon();
        if (icon == null) return false;
        string n = icon.Name;
        int side = ChooseSide(icon.Glyph, SweepPoint);
        Say(Pick(SweepUnder), 2.2f);
        Enqueue(
            new WalkStep(() => App.GlyphOf(n) is RectangleF g ? SweepPoint(g, side) : null, 75),
            new SweepUnderStep(n, side, Rf(3.5f, 5f)),
            new ThumbsStep(1.2f, () => App.GlyphOf(n) is RectangleF g ? Center(g) : null),
            new IdleStep(0.4f));
        return true;
    }

    /// <summary>Il peut se tenir sous l'icône pour la porter.</summary>
    public bool CarryOk(RectangleF glyph)
    {
        var p = CarryPoint(glyph);
        return Screen.FromPoint(Point.Round(p)).WorkingArea.Contains(Point.Round(p));
    }

    /// <summary>Une case libre de la grille, à quelques cases de l'icône (même écran), ou null.</summary>
    PointF? FreeCellNear(DesktopIcon icon, int minCells, int maxCells)
    {
        var grid = App.Grid;
        if (grid == null) return null;
        var c0 = Center(icon.Glyph);
        string screen = Screen.FromPoint(Point.Round(c0)).DeviceName;
        var cells = new List<PointF>();
        for (int i = -maxCells; i <= maxCells; i++)
            for (int j = -maxCells; j <= maxCells; j++)
            {
                if (Math.Max(Math.Abs(i), Math.Abs(j)) < minCells) continue;
                var c = grid.Cell(c0, i, j);
                if (grid.Occupied(c, icon.Name) || !grid.Fits(c, icon.Glyph.Width)) continue;
                if (Screen.FromPoint(Point.Round(c)).DeviceName != screen) continue;
                if (!CarryOk(IconGrid.GlyphAt(c, icon.Glyph.Width))) continue;
                cells.Add(c);
            }
        if (cells.Count == 0) return null;
        // il aime bien ranger à côté des autres icônes
        return cells.OrderBy(c => R.NextDouble() * (grid.Neighbors(c, icon.Name) > 0 ? 0.6 : 1.0)).First();
    }

    /// <summary>
    /// Porte une icône ailleurs. Si <paramref name="keep"/> (ou une fois sur deux quand c'est permis),
    /// il la laisse dans sa nouvelle case au lieu de la ramener.
    /// </summary>
    public bool PlanCarry(bool keep = true)
    {
        if (App.Cfg.Fixed) return false;
        var icon = PickIcon(i => CarryOk(i.Glyph));
        if (icon == null) return false;
        var home = CarryPoint(icon.Glyph);
        float gw = icon.Glyph.Width, gh = icon.Glyph.Height;
        var wa = Screen.FromPoint(Point.Round(home)).WorkingArea;
        float minY = wa.Top + (-Art.CarryHandsY + 6) * S + gh;
        PointF Wherever()
        {
            float a = Rf(0, MathF.PI * 2), d = Rf(170, 330) * S;
            return new PointF(Math.Clamp(home.X + MathF.Cos(a) * d, wa.Left + 50 * S, wa.Right - 50 * S),
                              Math.Clamp(home.Y + MathF.Sin(a) * d * 0.6f, minY, wa.Bottom - 6 * S));
        }

        // il la pose toujours dans une case libre (souvent à côté des autres), jamais sur une autre icône
        var cell = FreeCellNear(icon, 1, 4);
        if (cell == null && App.Loose.FreeCell(Center(icon.Glyph), icon.Name, gw, new[] { Center(icon.Glyph) }) is PointF far
            && CarryOk(IconGrid.GlyphAt(far, gw)))
            cell = far;
        if (cell is not PointF c) return false;
        var dest = CarryPoint(IconGrid.GlyphAt(c, gw));
        var ctx = new CarryCtx { Icon = icon, Target = c };
        Say(Pick(R.NextDouble() < 0.5 ? TidyStart : CarryStart), 2.2f);
        Enqueue(
            new WalkStep(() => home, 80),
            new CarryStep(ctx, CarryStep.Mode.Lift, null, 0.5f));
        // il hésite parfois : un premier endroit, puis finalement un autre
        if (R.NextDouble() < 0.35)
            Enqueue(new CarryStep(ctx, CarryStep.Mode.Walk, Wherever(), 0),
                    new ActionStep(w => w.Say(Pick(CarryThere), 2f)),
                    new CarryStep(ctx, CarryStep.Mode.Hold, null, 1.4f),
                    new ActionStep(w => w.Say(Pick(CarryNo), 1.8f)));
        Enqueue(
            new CarryStep(ctx, CarryStep.Mode.Walk, dest, 0),
            new CarryStep(ctx, CarryStep.Mode.Hold, null, 0.8f),
            new ActionStep(w => w.Say(Pick(CarryKeep), 2.4f)),
            new CarryStep(ctx, CarryStep.Mode.Place, null, 0.5f),
            new IdleStep(0.6f));
        return true;
    }

    static readonly string[] CarryNo = { "Non… plutôt là-bas.", "Bof. Ailleurs.", "Hmm, non." };

    void PlanBuild(Site site)
    {
        site.Claimed = true;
        currentSite = site;
        Building = true;
        string n = site.Name;
        RectangleF? Rect() => site.Active ? App.GlyphOf(n) : null;
        PointF? Stand(int sd) => Rect() is RectangleF g ? StandPoint(g, sd) : null;
        var r0 = Rect();
        int side = r0 != null ? ChooseSide(r0.Value) : 1;
        bool otherOk = r0 != null && OnAnyScreen(StandPoint(r0.Value, -side), 18 * S) && site.Progress < 0.45f;
        string label = n.Length > 22 ? n[..21] + "…" : n;

        Enqueue(
            new ActionStep(w => w.Bang(0.9f)),
            new SurpriseStep(0.9f),
            new ActionStep(w => w.Say(site.Progress > 0 ? "Je reprends le chantier !" : "Nouvelle app ! J'arrive !", 2.2f)),
            new WalkStep(() => Stand(side), 190, run: true),
            new ActionStep(w => w.Say("Chantier : « " + label + " »", 3f)),
            new HammerStep(Rect, side, 0, site, otherOk ? 0.5f : 1f));
        // l'autre côté… sauf si un collègue est venu aider : il y est déjà
        if (otherOk)
            Enqueue(new DeferStep(w => site.Helper == null ? new WalkStep(() => Stand(-side), 90) : null),
                    new DeferStep(w => new HammerStep(Rect, site.Helper == null ? -side : side, 0, site, 1f)));
        Enqueue(
            new ActionStep(w =>
            {
                bool ok = site.Active;
                site.Complete();
                w.Building = false; w.currentSite = null;
                if (ok)
                {
                    w.Stat("chantiers");
                    w.Say(site.Helper != null ? "Merci pour le coup de main !" : R.NextDouble() < 0.5 ? "Et voilà, installée !" : "Livré dans les temps !", 2.6f);
                }
            }),
            new ThumbsStep(2f, () => App.GlyphOf(n) is RectangleF g ? Center(g) : null, hop: true),
            new IdleStep(0.8f));
    }

    public void SmokeNow() { if (Busy) return; Interrupt(); PlanBreak(Prop.Cig); }
    public void RepairNow() { if (Busy) return; Interrupt(); PlanRepair(null); }
    public void NapNow() { if (Busy) return; Interrupt(); PlanNap(); }
    public void SweepNow() { if (Busy) return; Interrupt(); if (!(IconMover.CanMove && PlanSweepUnder())) PlanSweep(); }
    public void PushNow() { if (Busy) return; Interrupt(); if (!PlanSweepPush()) PlanSweep(); }
    public void CarryNow()
    {
        if (Busy) return;
        Interrupt();
        if (IconMover.CanMove && PlanCarry()) return;
        if (App.Cfg.Fixed) Say("Les icônes sont fixées, je touche pas !", 2.2f);
        PlanWander();
    }
    public void TidyNow() => CarryNow();
    public void TeleNow()
    {
        if (Busy) return;
        Interrupt();
        if (PlanTele()) return;
        Say(App.Cfg.Fixed ? "Les icônes sont fixées : pas de télescopique." : "Rien à déplacer au télescopique par ici.", 2.4f);
        PlanWander();
    }
    public void TravelNow() { if (Busy) return; Interrupt(); PlanTravel(); }
    public void HammockNow()
    {
        if (Busy) return;
        Interrupt();
        if (!PlanHammock()) { PlanNap(); Say("Pas de bon coin pour un hamac…", 2.4f); }
    }
    public void FixNow()
    {
        if (Busy) return;
        var d = App.Wear.Next(Pos);
        if (d == null) { Say("Rien à réparer, tout est nickel !", 2.2f); return; }
        Interrupt();
        PlanFix(d);
    }

    // ------------- souris : clic, attraper, lancer -------------
    public bool IsRagdoll => rag != null;

    public RectangleF HitBox()
    {
        if (rag != null) { var b = rag.Bounds; b.Inflate(6 * S, 6 * S); return b; }
        if (Offstage) return RectangleF.Empty;
        if (Tele != null) return Tele.CabRect();
        if (St.Pose == Pose.Lounge && Ham?.BodyCenter(this) is PointF bc) return new RectangleF(bc.X - 44 * S, bc.Y - 22 * S, 88 * S, 38 * S);
        RectangleF l = St.Pose switch
        {
            Pose.Nap => new RectangleF(-30, -72, 56, 72),
            Pose.Sit => new RectangleF(-17, -80, 38, 80),
            _ => new RectangleF(-18, -82, 36, 82),
        };
        float x = Facing > 0 ? l.X : -(l.X + l.Width);
        return new RectangleF(Pos.X + x * S, Pos.Y + (l.Y + St.JumpY) * S, l.Width * S, l.Height * S);
    }

    public PointF ViewCenter
    {
        get
        {
            if (rag != null) { var b = rag.Bounds; return new PointF(b.X + b.Width / 2, b.Y + b.Height / 2); }
            return Pos;
        }
    }

    static float WorkBottom(PointF p) => Screen.FromPoint(Point.Round(p)).WorkingArea.Bottom - 2;

    /// <summary>Zone à redessiner (écran) : autour de lui, et du hamac s'il y en a un.</summary>
    public Rectangle RenderBounds()
    {
        float W = 300 * S, H = 260 * S;
        var c = ViewCenter;
        float ay = IsRagdoll ? H / 2f : H - 26 * S;
        var r = new RectangleF(c.X - W / 2f, c.Y - ay, W, H);
        if (Ham?.Bounds(this) is RectangleF hb) r = RectangleF.Union(r, hb);
        if (Tele != null) r = RectangleF.Union(r, Tele.Bounds());
        if (Barrow != null) r = RectangleF.Union(r, Barrow.Bounds());
        if (cur is BlastStep bs && bs.Bounds is RectangleF bb) r = RectangleF.Union(r, bb);
        // tailles arrondies pour ne pas réallouer la surface à chaque image
        int w = (int)MathF.Ceiling(r.Width / 32) * 32, h = (int)MathF.Ceiling(r.Height / 32) * 32;
        return new Rectangle((int)MathF.Round(r.X), (int)MathF.Round(r.Y), w, h);
    }

    public void Poke()
    {
        if (rag != null || Offstage) return;
        if (Tele != null) { Say(Pick(DrivePoked), 1.6f); return; }
        if (Building || cur is SceneStep or BlastStep) { Say(Pick(Poked), 1.4f); return; }
        if (St.Pose == Pose.Lounge && Ham?.Occupied == true)
        {
            // on le réveille en sursaut : il tombe du hamac
            cur = null;
            steps.Clear();
            LeaveHammock(fall: true);
            return;
        }
        bool napping = cur is NapStep;
        Interrupt();
        Enqueue(new SurpriseStep(0.5f), new ActionStep(w => w.Say(napping ? Pick(NapEnd) : Pick(Poked), 1.8f)), new IdleStep(1.2f));
    }

    public void BeginGrab(PointF c)
    {
        if (rag == null)
        {
            var lounge = St.Pose == Pose.Lounge ? Ham?.BodyCenter(this) : null;
            Interrupt();
            rag = lounge is PointF lc
                ? LoungeRag(lc, WorkBottom(c))
                : new Ragdoll(new PointF(Pos.X, Pos.Y + St.JumpY * S), Facing, S, SystemInformation.VirtualScreen, WorkBottom(c));
        }
        StopSuper();
        ResetShake();
        slamT = stickT = 0;
        rag.Grab(rag.Nearest(c), c);
        dragging = true;
        St.Scared = true; St.Dizzy = false; St.EyesClosed = false;
        Say(Pick(Grabbed), 1.6f);
    }

    public void DragTo(PointF c)
    {
        if (rag == null) return;
        rag.PinTarget = c;
        rag.Ground = WorkBottom(c);
        TrackShake(c);
    }

    public void EndGrab()
    {
        if (rag == null) return;
        dragging = false;
        float lowest = rag.P.Max(p => p.Y);
        var pel = rag.P[Ragdoll.Pelvis];
        rag.Release(MathF.Min(WorkBottom(pel), lowest + 35 * S));
        ragT = settleT = 0;
        if (charged) StartSuper();
        else if (rag.MaxSpeed > 7 * S || NextKick) { Say(Pick(Thrown), 1.4f); Stat("vols planés"); flung = true; }
    }

    void UpdateRag(float dt)
    {
        rag.Step(dt);
        St.Pose = Pose.Stand;
        impactCd -= dt;
        if (rag.Impact > 3.5f * S && impactCd <= 0)
        {
            impactCd = 0.15f;
            for (int i = 0; i < 4; i++) Fx.Dust(rag.ImpactAt.X, rag.ImpactAt.Y, S);
            if (rag.Impact > 9 * S) { Fx.Twinkles(rag.P[Ragdoll.Head].X, rag.P[Ragdoll.Head].Y, 10 * S, 3, S); St.Scared = false; St.Dizzy = true; }
        }
        if (dragging) { St.Scared = !charged; ShakeTick(dt); return; }
        if (superT > 0) { SuperTick(dt); return; }
        if (slamT > 0 || stickT > 0) SlamTick(dt);
        ragT += dt;
        if (ragT > 0.25f && rag.MaxSpeed < 2.5f * S) { St.Scared = false; St.Dizzy = true; }
        settleT = rag.MaxSpeed < 0.4f * S ? settleT + dt : 0;
        if (settleT > 0.8f || ragT > 6f) GetUp();
    }

    void GetUp()
    {
        var pel = rag.P[Ragdoll.Pelvis];
        Pos = ClampToScreens(new PointF(pel.X, rag.Ground));
        Facing = rag.Facing;
        rag = null;
        St.Scared = false; St.Dizzy = false;
        Fx.Dust(Pos.X, Pos.Y, S);
        var lines = knocked ? AfterHit : AfterThrow;
        bool blast = blastNext && !knocked && cur is not SceneStep && !Leaving;
        blastNext = charged = false;
        St.Angry = blast;
        // lancé à travers le bureau : ça l'énerve, et parfois il passe ses nerfs sur une icône
        bool angry = !knocked && flung && cur is not SceneStep && !Leaving && (NextKick || R.NextDouble() < (Look.Mood == Mood.Bagarreur ? 0.9 : Look.Mood == Mood.Flemmard ? 0.3 : 0.6));
        knocked = flung = NextKick = false;
        var after = blast
            ? new Step[] { new DizzyStep(0.7f), new ActionStep(w => w.Say("Tu vas voir ce que tu vas voir…", 1.8f)), new IdleStep(0.6f), new ActionStep(w => w.PlanBlast()) }
            : angry
            ? new Step[] { new DizzyStep(1.4f), new ActionStep(w => w.Say(Pick(Angry), 2f)), new IdleStep(0.5f), new ActionStep(w => w.PlanKick()) }
            : new Step[] { new DizzyStep(1.8f), new ActionStep(w => w.Say(Pick(lines), 2.2f)), new IdleStep(0.8f) };
        if (cur is SceneStep ss) ss.Sc.Push(this, after); else Insert(after);
    }

    // ---------------- rendu ----------------
    public void Draw(Graphics g)
    {
        long t0 = Prof.Start();
        Art.Use(Look);
        try
        {
            if (Tele != null) Tele.Draw(g, St);
            else
            {
                Barrow?.Draw(g);
                (cur as BlastStep)?.Draw(g, this); // derrière lui : ses mains tiennent le départ du rayon
                if (!Offstage) DrawBody(g);
            }
        }
        finally { Art.Use(Look.Gege); }
        Prof.Stop("dessin : corps (" + (Tele != null ? "télescopique" : Barrow != null ? "brouette" : rag != null ? "pantin" : St.Pose.ToString()) + ")", t0); t0 = Prof.Start();
        Fx.Draw(g);
        Prof.Stop("dessin : particules", t0); t0 = Prof.Start();
        DrawBubble(g);
        Prof.Stop("dessin : bulle", t0);
    }

    /// <summary>Nom de l'étape en cours (pour le chronométrage).</summary>
    public string StepName => cur?.GetType().Name ?? "-";
    public bool Talking => bubbleT > 0 && bubble != null;

    void DrawBody(Graphics g)
    {
        Ham?.DrawBack(g, this);
        if (rag != null)
        {
            var s = g.Save();
            g.ScaleTransform(S, S);
            var pts = rag.P.Select(p => new PointF(p.X / S, p.Y / S)).ToArray();
            Art.DrawRagdoll(g, pts, rag.Facing, St, rag.Ground / S);
            g.Restore(s);
        }
        else if (St.Pose == Pose.Lounge && Ham?.BodyCenter(this) is PointF bc)
        {
            var s = g.Save();
            g.TranslateTransform(bc.X, bc.Y);
            g.ScaleTransform(S * Facing, S);
            Art.DrawWorker(g, St);
            g.Restore(s);
            Ham.DrawFront(g, this);
        }
        else
        {
            var s = g.Save();
            g.TranslateTransform(Pos.X, Pos.Y);
            g.ScaleTransform(S * Facing, S);
            Art.DrawWorker(g, St);
            g.Restore(s);
            if (St.Dizzy)
            {
                var c = ToWorld(new PointF(1, -82));
                for (int i = 0; i < 3; i++)
                {
                    float a = time * 5f + i * MathF.PI * 2 / 3;
                    Art.Star(g, c.X + MathF.Cos(a) * 15 * S, c.Y + MathF.Sin(a) * 4 * S, 4.5f * S, time * 3, Color.FromArgb(255, 230, 60));
                }
            }
        }
    }

    PointF BubbleAnchor()
    {
        if (rag != null) { var h = rag.P[Ragdoll.Head]; return new PointF(h.X, h.Y - 22 * S); }
        if (Tele != null) return Tele.BubbleAnchor();
        if (St.Pose == Pose.Lounge && Ham?.BodyCenter(this) is PointF bc) return new PointF(bc.X - 20 * S * Facing, bc.Y - 26 * S);
        if (St.Pose == Pose.Nap) return ToWorld(new PointF(-8, -76));
        float headTop = St.Pose == Pose.Sit ? -82 : St.ArmsUp ? -92 : -84;
        return new PointF(Pos.X + Facing * 3 * S, Pos.Y + (headTop + St.JumpY - 6) * S);
    }

    void DrawBubble(Graphics g)
    {
        if (bubbleT <= 0 || bubble == null) return;
        float a = Math.Clamp(bubbleT / 0.25f, 0, 1) * Math.Clamp(bubbleAge / 0.12f, 0, 1);
        float pop = 0.85f + 0.15f * Math.Clamp(bubbleAge / 0.12f, 0, 1);
        if (fontCache == null || fontS != S)
        {
            fontCache?.Dispose();
            fontCache = new Font("Segoe UI", 10.5f * S, FontStyle.Bold, GraphicsUnit.Pixel);
            fontS = S;
        }
        using var bangFont = bang ? new Font("Segoe UI Black", 17f * S, FontStyle.Bold, GraphicsUnit.Pixel) : null;
        var font = bang ? bangFont : fontCache;
        var size = g.MeasureString(bubble, font, (int)(210 * S));
        float w = size.Width + (bang ? 10 : 14) * S, h = size.Height + (bang ? 2 : 6) * S;
        var anchor = BubbleAnchor();

        var st = g.Save();
        g.TranslateTransform(anchor.X, anchor.Y);
        g.ScaleTransform(pop, pop);
        var rect = new RectangleF(-w / 2, -h - 7 * S, w, h);
        using (var path = new GraphicsPath())
        {
            float r = Math.Min(8 * S, h / 2), d = r * 2;
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddLine(4 * S, rect.Bottom, 0, rect.Bottom + 7 * S);
            path.AddLine(0, rect.Bottom + 7 * S, -4 * S, rect.Bottom);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            using (var b = new SolidBrush(Art.A(bang ? Color.FromArgb(255, 214, 30) : Color.White, a))) g.FillPath(b, path);
            using (var p = Art.P(Art.A(Art.Outline, a), 1.6f * S)) g.DrawPath(p, path);
        }
        using (var tb = new SolidBrush(Art.A(bang ? Color.FromArgb(200, 20, 20) : Art.Outline, a)))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(bubble, font, tb, new RectangleF(rect.X - 4 * S, rect.Y, rect.Width + 8 * S, rect.Height), sf);
        g.Restore(st);
    }
}

// ======================= étapes =======================

abstract class Step
{
    public virtual void Begin(Worker w) { }
    public abstract bool Update(Worker w, float dt);
    public virtual void End(Worker w) { }
}

class ActionStep(Action<Worker> a) : Step
{
    public override bool Update(Worker w, float dt) { a(w); return true; }
}

class IdleStep(float dur) : Step
{
    float t; bool turned;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.St.Pose = Pose.Stand;
        // regarde la souris si elle passe tout près
        var c = Cursor.Position;
        var head = w.ToWorld(new PointF(0, -60));
        if (Worker.Dist(new PointF(c.X, c.Y), head) < 170 * w.S)
        {
            if (MathF.Abs(c.X - w.Pos.X) > 6 * w.S) w.Facing = c.X > w.Pos.X ? 1 : -1;
            w.St.LookX = Math.Clamp((c.Y - head.Y) / (120 * w.S), -0.3f, 1f);
        }
        else
        {
            w.St.LookX = 0;
            if (!turned && t > dur * 0.5f && dur > 1.5f) { turned = true; if (w.R.NextDouble() < 0.4) w.Facing = -w.Facing; }
        }
        return t >= dur;
    }
    public override void End(Worker w) { w.St.LookX = 0; }
}

class WalkStep(Func<PointF?> target, float speed, bool run = false) : Step
{
    float dust;
    PointF? wp;
    public override void Begin(Worker w) { if (target() is PointF t) wp = w.Waypoint(w.Pos, t); }
    public override bool Update(Worker w, float dt)
    {
        var t = target();
        if (t == null) return true;
        if (run) { dust -= dt; if (dust <= 0) { dust = 0.09f; w.FeetDust(); } }
        if (wp is PointF p)
        {
            if (w.MoveToward(p, speed, dt)) wp = w.Waypoint(w.Pos, t.Value) is PointF n && Worker.Dist(n, w.Pos) > 3 ? n : null;
            return false;
        }
        return w.MoveToward(t.Value, speed, dt);
    }
}

class HammerStep(Func<RectangleF?> rect, int side, float duration, IWork site, float until, string jolt = null) : Step
{
    float t, ph, joltT;
    IconHandle h;
    public override void Begin(Worker w)
    {
        if (jolt != null && w.R.NextDouble() < 0.85) h = IconHandle.Grab(w.App.IconOf(jolt));
        if (h != null) h.Light = true;
    }
    public override bool Update(Worker w, float dt)
    {
        var r = h != null ? h.OrigGlyph : rect();
        if (r == null) return true;
        if (site != null && !site.Active) return true;
        var stand = w.StandPoint(r.Value, side);
        float dx = stand.X - w.Pos.X, dy = stand.Y - w.Pos.Y;
        if (dx * dx + dy * dy > 9 * w.S * w.S) { w.MoveToward(stand, 120, dt); return false; } // l'icône a bougé

        w.Pos = stand;
        w.Facing = side;
        w.St.Pose = Pose.Hammer;
        w.St.LookX = 0.6f;
        float prev = ph;
        t += dt;
        ph = t / 0.62f % 1f;
        w.St.HammerPhase = ph;
        if (prev < 0.6f && ph >= 0.6f)
        {
            w.OnStrike();
            site?.Bump();
            if (h != null) { h.Offset(side * 4 * w.S, -2 * w.S); joltT = 0.09f; }
        }
        if (joltT > 0) { joltT -= dt; if (joltT <= 0) h?.Offset(0, 0); }

        if (site != null)
        {
            site.Progress = MathF.Min(1f, site.Progress + dt / site.BuildTime);
            return site.Progress >= until && ph >= 0.62f && ph < 0.9f;
        }
        return t >= duration && ph >= 0.62f && ph < 0.9f;
    }
    public override void End(Worker w) { w.St.LookX = 0; h?.Restore(); h = null; }
}

class SitBreakStep(float dur, Prop prop, bool keepFacing = false) : Step
{
    const float Cycle = 5.4f, Start = 1.0f;
    float t, wisp;
    public override void Begin(Worker w) { w.SinceBreak = 0; t = Start; w.St.Prop = prop; if (!keepFacing && w.R.NextDouble() < 0.5) w.Facing = -w.Facing; }
    public override bool Update(Worker w, float dt)
    {
        w.St.Pose = Pose.Sit;
        float prevC = t % Cycle;
        t += dt;
        float c = t % Cycle;
        float k = c < 2.4f ? 0 : c < 3.0f ? (c - 2.4f) / 0.6f : c < 4.0f ? 1 : c < 4.6f ? 1 - (c - 4.0f) / 0.6f : 0;
        w.St.HandToMouth = k;
        w.St.EyesClosed = c > 3.1f && c < 3.95f;
        if (prop == Prop.Cig)
        {
            w.St.CigGlow = c > 3.05f && c < 4.0f ? 1f : 0.35f + 0.15f * MathF.Sin(t * 3f);
            w.St.MouthO = c >= 4.75f && c < 5.25f;
            if (prevC < 4.75f && c >= 4.75f) w.Exhale();
        }
        else if (prevC < 4.7f && c >= 4.7f && w.R.NextDouble() < 0.35) w.Say(prop == Prop.Sandwich ? "Miam." : "Ahh…", 1.2f);
        wisp -= dt;
        if (wisp <= 0) { wisp = prop == Prop.Cig ? 0.13f : 0.2f; if (k < 0.5f) w.Wisp(); }
        return t - Start >= dur && c > 0.3f && c < 2.2f;
    }
    public override void End(Worker w) { w.St.HandToMouth = 0; w.St.EyesClosed = false; w.St.MouthO = false; }
}

class ThumbsStep(float dur, Func<PointF?> sparkleAt = null, bool hop = false) : Step
{
    float t;
    public override void Begin(Worker w)
    {
        w.St.Wink = true;
        if (sparkleAt?.Invoke() is PointF p) w.Fx.Twinkles(p.X, p.Y, 16 * w.S, 6, w.S);
    }
    public override bool Update(Worker w, float dt)
    {
        w.St.Pose = Pose.Thumbs;
        t += dt;
        w.St.JumpY = hop && t < 0.8f ? -MathF.Abs(MathF.Sin(t * MathF.PI * 2.5f)) * 7f : 0;
        return t >= dur;
    }
    public override void End(Worker w) { w.St.Wink = false; w.St.JumpY = 0; }
}

class SurpriseStep(float dur) : Step
{
    float t;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.St.Pose = Pose.Surprise;
        w.St.MouthO = true;
        w.St.JumpY = t < 0.35f ? -MathF.Sin(t / 0.35f * MathF.PI) * 8f : 0;
        return t >= dur;
    }
    public override void End(Worker w) { w.St.MouthO = false; w.St.JumpY = 0; }
}

class StretchStep(float dur) : Step
{
    float t;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.St.Pose = Pose.Stretch;
        w.St.EyesClosed = true;
        w.St.MouthO = t > dur * 0.2f && t < dur * 0.85f;
        return t >= dur;
    }
    public override void End(Worker w) { w.St.EyesClosed = false; w.St.MouthO = false; }
}

class NapStep(float dur) : Step
{
    float t, z = 1f;
    public override void Begin(Worker w) { w.SinceNap = 0; }
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.St.Pose = Pose.Nap;
        w.St.EyesClosed = true;
        w.St.Snot = MathF.Max(0, MathF.Sin(t * 1.3f));
        z -= dt;
        if (z <= 0) { z = 1.4f; w.Snore(); }
        return t >= dur;
    }
    public override void End(Worker w) { w.St.EyesClosed = false; w.St.Snot = 0; }
}

class DizzyStep(float dur) : Step
{
    float t;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.St.Pose = Pose.Stand;
        w.St.Dizzy = true;
        w.St.JumpY = MathF.Sin(t * 9f) * 0.8f;
        if (t > 0.3f && t < 1.2f) w.Facing = MathF.Sin(t * 7f) > 0 ? 1 : -1;
        return t >= dur;
    }
    public override void End(Worker w) { w.St.Dizzy = false; w.St.JumpY = 0; }
}

/// <summary>Balaie en avançant doucement.</summary>
class SweepStep(Func<PointF> target, float dur) : Step
{
    float t, dust;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        bool arrived = w.MoveToward(target(), 22, dt);
        w.St.Pose = Pose.Sweep;
        w.St.SweepPhase += dt * 8f;
        dust -= dt;
        if (dust <= 0) { dust = 0.16f; w.BroomDust(); }
        return arrived && t > 1.5f || t >= dur;
    }
}

/// <summary>Soulève une icône (pour de vrai) et balaie dessous.</summary>
class SweepUnderStep(string name, int side, float dur) : Step
{
    float t, dust;
    IconHandle h;
    public override void Begin(Worker w) { h = IconHandle.Grab(w.App.IconOf(name)); if (h != null) h.Light = true; }
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.Facing = side;
        w.St.Pose = Pose.Sweep;
        w.St.SweepPhase += dt * 10f;
        float up = Art.Ease(t / 0.35f) * (1 - Art.Ease((t - (dur - 0.45f)) / 0.3f));
        float bounce = t > dur - 0.15f ? 2f : 0f;
        h?.Offset(MathF.Sin(t * 10f) * 1.5f * w.S * up, (-14 * up + bounce) * w.S);
        dust -= dt;
        if (dust <= 0)
        {
            dust = 0.1f;
            w.BroomDust(3);
            if (h != null && up > 0.5f)
            {
                var g = h.OrigGlyph;
                w.Fx.SweepDust(g.X + g.Width / 2 + (float)(w.R.NextDouble() - 0.5) * g.Width, g.Bottom, side, w.S, 1);
            }
        }
        return t >= dur;
    }
    public override void End(Worker w) { h?.Restore(); h = null; }
}

class CarryCtx
{
    public DesktopIcon Icon;
    public IconHandle H;
    public bool Failed;
    /// <summary>Centre de la case où la poser pour de bon (mode Place).</summary>
    public PointF? Target;
}

/// <summary>Porter une icône au-dessus de sa tête (elle bouge vraiment sur le bureau).</summary>
class CarryStep(CarryCtx ctx, CarryStep.Mode mode, PointF? dest, float dur, float speed = 55) : Step
{
    public enum Mode { Lift, Walk, Hold, Drop, Place }
    float t;
    PointF? wp;

    public override void Begin(Worker w)
    {
        if (mode == Mode.Lift)
        {
            ctx.H = IconHandle.Grab(ctx.Icon);
            ctx.Failed = ctx.H == null;
        }
        if (mode == Mode.Walk && dest is PointF d) wp = w.Waypoint(w.Pos, d);
        if (mode == Mode.Place && ctx.H != null)
        {
            // la case a été prise entre-temps : il pose l'icône à ses pieds et elle file vers la case libre la plus proche
            var g0 = ctx.H.OrigGlyph;
            if (ctx.Target is not PointF tc || !w.App.Loose.CellFree(tc, ctx.Icon.Name))
            {
                w.Say("Ah, c'est pris… débrouille-toi.", 1.8f);
                w.App.Loose.Drop(ctx.H, w.Pos.Y - 2 * w.S - g0.Height / 2);
                ctx.H = null;
                w.St.ArmsUp = false;
            }
        }
    }

    public override bool Update(Worker w, float dt)
    {
        if (ctx.Failed || ctx.H == null) { w.St.ArmsUp = false; return true; }
        t += dt;
        var g = ctx.H.OrigGlyph;
        bool done;
        switch (mode)
        {
            case Mode.Lift:
            {
                w.St.Pose = Pose.Stand;
                w.St.ArmsUp = true;
                float k = Art.Ease(t / dur);
                var c = w.CarriedIconCenter(g.Height);
                var o = Worker.Center(g);
                ctx.H.CenterAt(new PointF(o.X + (c.X - o.X) * k, o.Y + (c.Y - o.Y) * k - MathF.Sin(k * MathF.PI) * 5 * w.S));
                done = t >= dur;
                break;
            }
            case Mode.Walk:
            {
                w.St.ArmsUp = true;
                var target = wp ?? dest.Value;
                bool arrived = w.MoveToward(target, speed, dt);
                if (arrived && wp != null) { wp = null; arrived = false; }
                ctx.H.CenterAt(w.CarriedIconCenter(g.Height));
                done = arrived;
                break;
            }
            case Mode.Hold:
            {
                w.St.Pose = Pose.Stand;
                w.St.ArmsUp = true;
                ctx.H.CenterAt(w.CarriedIconCenter(g.Height));
                done = t >= dur;
                break;
            }
            case Mode.Place:
            {
                w.St.Pose = Pose.Stand;
                w.St.ArmsUp = t < dur * 0.6f;
                float k = Art.Ease(t / dur);
                var c = w.CarriedIconCenter(g.Height);
                var o = ctx.Target.Value;
                float dip = MathF.Sin(k * MathF.PI) * 4 * w.S;
                ctx.H.CenterAt(new PointF(c.X + (o.X - c.X) * k, c.Y + (o.Y - c.Y) * k + dip));
                done = t >= dur;
                if (done)
                {
                    ctx.H.CenterAt(o);
                    ctx.H.Commit();
                    w.App.Moved(ctx.Icon.Name, IconGrid.GlyphAt(o, g.Width));
                    w.Stat("icônes déménagées");
                    w.Fx.Dust(o.X, o.Y + g.Height / 2, w.S);
                    w.Fx.Dust(o.X, o.Y + g.Height / 2, w.S);
                }
                break;
            }
            default: // Drop
            {
                w.St.Pose = Pose.Stand;
                w.St.ArmsUp = t < dur * 0.7f;
                float k = Art.Ease(t / dur);
                var c = w.CarriedIconCenter(g.Height);
                var o = Worker.Center(g);
                ctx.H.CenterAt(new PointF(c.X + (o.X - c.X) * k, c.Y + (o.Y - c.Y) * k));
                done = t >= dur;
                if (done)
                {
                    ctx.H.Restore();
                    w.Fx.Dust(o.X, g.Bottom, w.S);
                    w.Fx.Dust(o.X, g.Bottom, w.S);
                }
                break;
            }
        }
        return done;
    }

    public override void End(Worker w) { if (mode is Mode.Drop or Mode.Place) w.St.ArmsUp = false; }
}
