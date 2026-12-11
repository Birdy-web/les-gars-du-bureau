namespace Ouvrier;

partial class Worker
{
    public float SinceJuggle = 200f;
    int slamDir;
    float slamT, stickT;
    static readonly string[] Splat = { "Aïïïe !", "Splatch…", "Ouch !", "Mon dos !" };

    /// <summary>Il se prend le ballon en pleine poire : il part en pantin jusqu'au bord de l'écran et s'y écrase.</summary>
    public void Slam(int dir)
    {
        var b = Screen.FromPoint(Point.Round(Pos)).Bounds;
        float dist = dir > 0 ? b.Right - Pos.X : Pos.X - b.Left;
        float vx = dir * Math.Clamp(dist * 1.9f + 300 * S, 900 * S, 3600 * S);
        Knock(vx, -620 * S);
        if (rag == null) return;
        rag.Walls = new RectangleF(b.X, SystemInformation.VirtualScreen.Top, b.Width, SystemInformation.VirtualScreen.Height);
        slamDir = dir;
        slamT = 3f;
        stickT = 0;
        App.Trace($"{Name} éjecté : écran {b}, distance au bord {dist:0}, vx={vx:0} (S={S:0.00})");
    }

    /// <summary>Le pantin touche le bord : il reste collé un instant, puis glisse le long du bord.</summary>
    void SlamTick(float dt)
    {
        if (stickT > 0)
        {
            stickT -= dt;
            for (int i = 0; i < Ragdoll.N; i++)
            {
                var p = rag.P[i]; var o = rag.O[i];
                rag.O[i] = new PointF(p.X, p.Y - (p.Y - o.Y) * 0.25f);
            }
            return;
        }
        if (slamT <= 0) return;
        slamT -= dt;
        if (slamT <= 0) App.Trace($"{Name} n'a pas atteint le bord : pantin {rag.Bounds}, murs {rag.Walls}");
        var bb = rag.Bounds;
        bool hit = slamDir > 0 ? bb.Right >= rag.Walls.Right - 4 * S : bb.Left <= rag.Walls.Left + 4 * S;
        if (!hit) return;
        slamT = 0;
        stickT = 0.7f;
        float x = slamDir > 0 ? rag.Walls.Right : rag.Walls.Left;
        var hd = rag.P[Ragdoll.Head];
        Fx.Twinkles(hd.X, hd.Y, 16 * S, 9, S);
        for (int i = 0; i < 6; i++) Fx.Dust(x - slamDir * 6 * S, hd.Y + (i - 3) * 12 * S, S);
        St.Scared = false;
        St.Dizzy = true;
        Say(Pick(Splat), 1.4f);
        Stat("plaqués au bord");
        App.Trace($"{Name} plaqué contre le bord de l'écran ({(slamDir > 0 ? "droit" : "gauche")}) à {hd}");
    }
}

// ============================================================================
//  Jongles : l'un fait jongler une icône, la passe à l'autre, qui jongle et la
//  renvoie… jusqu'au raté, ou jusqu'au retourné acrobatique dans la figure de
//  l'autre, qui va s'écraser contre le bord de l'écran.
// ============================================================================
class Juggle : Scene
{
    static readonly string[] Show = { "Regarde ce que je sais faire !", "Tu sais jongler, toi ?", "Petit échauffement !", "Regarde, comme à la télé !" };
    static readonly string[] Watch = { "Vas-y, montre !", "Frimeur…", "Allez, fais tourner !", "On va voir ça." };
    static readonly string[] Praise = { "Pas mal !", "Oh, la technique !", "T'as fait ça où ?" };
    static readonly string[] PassLines = { "À toi !", "Tiens !", "Reprends-la !", "Passe !" };
    static readonly string[] GotIt = { "Contrôle parfait !", "Je l'ai !", "Facile !", "Amorti !" };
    static readonly string[] BikeStart = { "Et maintenant… le retourné !", "Regarde bien !", "Attention les yeux !" };
    static readonly string[] BikeHit = { "Oups… pardon !", "Retourné acrobatique !!!", "C'était pas fait exprès… enfin si.", "Il était pas censé être là !" };
    static readonly string[] VictimAfter = { "Je l'ai pas vue venir…", "Tu vas me le payer !", "Plus jamais je joue avec toi.", "Carton rouge !" };
    static readonly string[] MissLines = { "Oups…", "Elle m'a échappé !", "C'est le vent…" };
    static readonly string[] Mock = { "Ha ha ! Nul !", "Champion du monde, hein ?", "Même le chef fait mieux." };

    enum Ph { Intro, Play, Outro }
    enum Mode { Flick, Air, Pop, Shot, Gone }
    Ph ph;
    Mode mode;
    float now, t, T, flickT;
    const float G = 1500f;

    readonly string ballName;
    readonly int side;
    readonly PointF spot;
    IconHandle h;
    float half;
    PointF from, P, V, tgt;
    Worker holder, catcher, shooter, victim;
    bool catchHead, justPassed;
    int touchesLeft, passesLeft, count;
    float bikeT = -99;
    bool bikeDone, praised;
    Rectangle wa;
    readonly Dictionary<Worker, float> lastTouch = new(), nextTouch = new();
    readonly Dictionary<Worker, bool> nextHead = new();

    Juggle(App app, Worker a, Worker b, string ball, int side, PointF spot) : base(app, a, b)
    {
        ballName = ball; this.side = side; this.spot = spot;
    }

    static float Rf(float a, float b) => a + (float)R.NextDouble() * (b - a);

    /// <summary>Une icône à faire jongler près de <paramref name="a"/>, avec la place pour l'autre en face et en hauteur.</summary>
    static bool Plan(App app, Worker a, out DesktopIcon icon, out int side, out PointF spot)
    {
        icon = null; side = 1; spot = PointF.Empty;
        float S = app.Scale;
        var wa = Screen.FromPoint(Point.Round(a.Pos)).WorkingArea;
        string scr = Screen.FromPoint(Point.Round(a.Pos)).DeviceName;
        float bd = float.MaxValue;
        foreach (var ic in app.Icons)
        {
            if (app.IconBusy(ic.Name)) continue;
            var c = Worker.Center(ic.Glyph);
            if (Screen.FromPoint(Point.Round(c)).DeviceName != scr) continue;
            foreach (int sd in new[] { 1, -1 })
            {
                var kp = a.KickPoint(ic.Glyph, sd);
                var sp = new PointF(kp.X + sd * 270 * S, kp.Y);
                float lo = wa.Left + 70 * S, hi = wa.Right - 70 * S;
                if (kp.X < lo || kp.X > hi || sp.X < lo || sp.X > hi) continue;
                if (kp.Y - 320 * S < wa.Top || kp.Y > wa.Bottom - 2) continue;
                float d = Worker.Dist(a.Pos, kp) * (0.8f + (float)R.NextDouble() * 0.4f);
                if (d < bd) { bd = d; icon = ic; side = sd; spot = sp; }
            }
        }
        return icon != null;
    }

    /// <summary>Pourquoi on ne peut pas jongler (null : on peut).</summary>
    public static string Why(Worker a, Worker b)
    {
        if (a == null || b == null) return "Jongler tout seul, c'est moins drôle…";
        var app = a.App;
        if (app.Cfg.Fixed) return "Les icônes sont fixées : pas de jongles.";
        if (!IconMover.CanMove) return "Les icônes sont collées (organisation auto)…";
        if (app.Scenes.Any(s => (s is Foot || s is Duel || s is Juggle) && !s.Over)) return "On est déjà occupés !";
        if (!Plan(app, a, out _, out _, out _)) return "Pas d'icône à faire jongler par ici…";
        return null;
    }

    public static bool Possible(Worker a, Worker b) => Why(a, b) == null;

    /// <summary>Lance les jongles (null si c'est impossible).</summary>
    public static Juggle Make(App app, Worker a, Worker b) =>
        Why(a, b) == null && Plan(app, a, out var ic, out int sd, out var sp) ? new Juggle(app, a, b, ic.Name, sd, sp) : null;

    public override bool Uses(string icon) => icon == ballName;

    protected override void Begin()
    {
        A.SinceJuggle = B.SinceJuggle = 0;
        wa = Screen.FromPoint(Point.Round(A.Pos)).WorkingArea;
        passesLeft = R.Next(2, 6);
        App.Trace($"jongles {A.Name} et {B.Name} : ballon {ballName}, côté {side}, passes prévues {passesLeft}");
        string n = ballName;
        Do(A, new ActionStep(w => w.Say(Pick(Show), 2f)),
              new WalkStep(() => App.GlyphOf(n) is RectangleF g ? A.KickPoint(g, side) : null, 120),
              new ActionStep(w => w.Facing = side));
        Do(B, new IdleStep(0.9f), new ActionStep(w => w.Say(Pick(Watch), 1.8f)),
              new WalkStep(() => spot, 120), new FaceStep(A, 0.3f));
    }

    // ------------------------------------------------------------------ le ballon
    PointF Contact(Worker w, bool head)
    {
        var c = head ? Art.JuggleHead : Art.JuggleFoot;
        return new PointF(w.Pos.X + c.X * S * w.Facing, w.Pos.Y + c.Y * S - half);
    }

    /// <summary>Vol en cloche de la position actuelle jusqu'à <paramref name="to"/>, en passant par la hauteur <paramref name="apexY"/>.</summary>
    void Launch(PointF to, float apexY, Worker target, bool head)
    {
        apexY = MathF.Max(apexY, wa.Top + half + 6);
        apexY = MathF.Min(apexY, MathF.Min(P.Y, to.Y) - 8 * S);
        float g = G * S;
        float vy0 = -MathF.Sqrt(2 * g * (P.Y - apexY));
        T = (-vy0 + MathF.Sqrt(2 * g * (to.Y - apexY))) / g;
        from = P; t = 0; tgt = to;
        V = new PointF((to.X - P.X) / T, vy0);
        catcher = target; catchHead = head;
        nextTouch[target] = now + T;
        nextHead[target] = head;
    }

    void Place() { h?.CenterAt(P); }

    protected override void Update(float dt)
    {
        now += dt;
        switch (ph)
        {
            case Ph.Intro:
                if (!BothIdle) break;
                ph = Ph.Play;
                mode = Mode.Flick; flickT = 0;
                holder = A;
                nextTouch[A] = now + 0.2f; nextHead[A] = false;
                Do(A, new BallerStep(this));
                Do(B, new BallerStep(this));
                break;
            case Ph.Play:
                BallTick(dt);
                break;
            default:
                if (BothIdle) { App.Trace("jongles finished"); Finish(); }
                break;
        }
    }

    void BallTick(float dt)
    {
        switch (mode)
        {
            case Mode.Flick:
                flickT += dt;
                if (flickT < 0.2f) return;
                h = IconHandle.Grab(App.IconOf(ballName));
                if (h == null)
                {
                    App.Trace("jongles: icône introuvable");
                    ph = Ph.Outro;
                    Do(A, new ActionStep(w => w.Say("Elle est collée, celle-là…", 2f)), new IdleStep(1f));
                    return;
                }
                h.Owner = this;
                half = h.OrigGlyph.Height / 2;
                P = Worker.Center(h.Glyph);
                lastTouch[A] = now;
                touchesLeft = R.Next(4, 9);
                var c0 = Contact(A, false);
                Launch(c0, MathF.Min(P.Y, c0.Y) - 100 * S, A, false);
                mode = Mode.Air;
                App.Trace($"jongles: {A.Name} lève {ballName} du pied");
                break;

            case Mode.Air:
            case Mode.Pop:
                t += dt;
                if (t >= T)
                {
                    P = tgt;
                    Place();
                    if (mode == Mode.Pop) Strike(); else Touch();
                    return;
                }
                P = new PointF(from.X + V.X * t, from.Y + V.Y * t + 0.5f * G * S * t * t);
                Place();
                break;

            case Mode.Shot:
            {
                t += dt;
                V = new PointF(V.X, V.Y + 300 * S * dt);
                P = new PointF(P.X + V.X * dt, P.Y + V.Y * dt);
                Place();
                var body = new PointF(victim.Pos.X, victim.Pos.Y - 38 * S);
                if (!victim.IsRagdoll && Worker.Dist(P, body) < half + 24 * S) { Hit(); return; }
                if (t > 1.6f || !wa.Contains(Point.Round(P)))
                {
                    App.Trace("jongles: le retourné rate sa cible");
                    LetGo(V, victim.Pos.Y - half);
                    Outro(null);
                }
                break;
            }
        }
    }

    /// <summary>Le ballon arrive sur le pied (ou la tête) de celui qui l'attend.</summary>
    void Touch()
    {
        var w = catcher;
        holder = w;
        lastTouch[w] = now;
        nextTouch[w] = float.MaxValue;
        count++;
        w.Stat("jongles");
        var o = Other(w);
        if (justPassed)
        {
            justPassed = false;
            touchesLeft = R.Next(3, 8);
            if (R.NextDouble() < 0.4) w.Say(Pick(GotIt), 1.3f);
        }
        else if (count % 5 == 0 && R.NextDouble() < 0.7) w.Say($"{count} !", 0.9f);
        else if (!praised && count > 6 && R.NextDouble() < 0.3) { praised = true; o.Say(Pick(Praise), 1.5f); }

        if (touchesLeft > 0)
        {
            touchesLeft--;
            bool head = R.NextDouble() < 0.22;
            var c = Contact(w, head);
            Launch(c, MathF.Min(P.Y, c.Y) - Rf(60, 115) * S, w, head);
            return;
        }
        // fin de son tour : il passe, ou il tente le tout pour le tout
        if (passesLeft > 0)
        {
            passesLeft--;
            justPassed = true;
            o.Facing = w.Pos.X > o.Pos.X ? 1 : -1;
            if (R.NextDouble() < 0.5) w.Say(Pick(PassLines), 1.2f);
            var c = Contact(o, false);
            Launch(c, MathF.Min(P.Y, c.Y) - Rf(120, 170) * S, o, false);
            App.Trace($"jongles: passe de {w.Name} à {o.Name} (jongle n°{count})");
            return;
        }
        if (R.NextDouble() < 0.75) StartBike(w, o); else Miss(w);
    }

    void StartBike(Worker w, Worker o)
    {
        shooter = w; victim = o;
        int toV = o.Pos.X > w.Pos.X ? 1 : -1;
        w.Facing = -toV; // dos à l'autre : le retourné part par-dessus sa tête
        o.Facing = -toV;
        var f = Art.BicycleFoot(Art.BicycleStrike);
        var m = new PointF(w.Pos.X + f.X * S * w.Facing, w.Pos.Y + f.Y * S - half * 0.7f);
        Launch(m, MathF.Min(P.Y, m.Y) - 150 * S, w, false);
        nextTouch[w] = float.MaxValue;
        bikeT = -MathF.Max(0.05f, T - Art.BicycleStrike * Art.BicycleDur);
        mode = Mode.Pop;
        w.Say(Pick(BikeStart), 1.6f);
        App.Trace($"jongles: {w.Name} tente le retourné sur {o.Name} après {count} jongles (vol {T:0.00} s)");
    }

    void Strike()
    {
        var body = new PointF(victim.Pos.X, victim.Pos.Y - 38 * S);
        float dx = body.X - P.X, dy = body.Y - P.Y, d = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
        V = new PointF(dx / d * 1350 * S, dy / d * 1350 * S);
        t = 0;
        mode = Mode.Shot;
        shooter.Fx.Twinkles(P.X, P.Y, 14 * S, 8, S);
        shooter.Stat("retournés");
        App.Trace($"jongles: retourné ! frappe en {P} vers {victim.Name}");
    }

    void Hit()
    {
        int dir = V.X > 0 ? 1 : -1;
        App.Trace($"jongles: {victim.Name} touché, il part vers le bord {(dir > 0 ? "droit" : "gauche")}");
        victim.Fx.Twinkles(P.X, P.Y, 16 * S, 8, S);
        victim.Slam(dir);
        LetGo(new PointF(-V.X * 0.12f, -320 * S), victim.Pos.Y - half);
        Outro(true);
    }

    void Miss(Worker w)
    {
        App.Trace($"jongles: {w.Name} rate après {count} jongles");
        LetGo(new PointF(w.Facing * Rf(160, 260) * S, -Rf(260, 360) * S), w.Pos.Y - half);
        w.Say(Pick(MissLines), 1.6f);
        Outro(false);
    }

    /// <summary>Le ballon part tout seul : il retombe et file vers une case libre.</summary>
    void LetGo(PointF v, float ground)
    {
        if (h == null) return;
        var hh = h;
        h = null;
        mode = Mode.Gone;
        App.Loose.Throw(hh, P, v, ground, n => App.Trace($"jongles: ballon posé : {n} -> {App.GlyphOf(n)}"));
    }

    void Outro(bool? hit)
    {
        ph = Ph.Outro;
        if (hit == true)
        {
            Do(shooter, new IdleStep(0.5f), new ActionStep(w => w.Say(Pick(BikeHit), 2f)), new ThumbsStep(1.4f, hop: true));
            Do(victim, new IdleStep(0.4f), new ActionStep(w => w.Say(Pick(VictimAfter), 2f)), new IdleStep(1.2f));
        }
        else if (hit == false)
        {
            var o = Other(holder);
            Do(holder, new IdleStep(1.6f));
            Do(o, new IdleStep(0.7f), new ActionStep(w => w.Say(Pick(Mock), 1.8f)), new IdleStep(1f));
        }
        else
            Do(shooter, new IdleStep(0.5f), new ActionStep(w => w.Say("Raté… la prochaine fois !", 1.8f)), new IdleStep(0.8f));
    }

    // ------------------------------------------------------------------ les joueurs
    /// <summary>La pose de chacun pendant les jongles. Fini quand la scène passe à la suite (ou à la fin de son retourné).</summary>
    internal bool Drive(Worker w, float dt)
    {
        if (w == shooter && !bikeDone && bikeT > -90)
        {
            bikeT += dt;
            if (bikeT < 0)
            {
                w.St.Pose = Pose.Juggle;
                w.St.JuggleK = MathF.Max(0, 1 - (now - lastTouch.GetValueOrDefault(w, -9)) / 0.16f);
                w.St.LookX = -0.3f;
                return false;
            }
            w.St.Pose = Pose.Bicycle;
            w.St.Bicycle = MathF.Min(1, bikeT / Art.BicycleDur);
            w.St.LookX = 0;
            if (bikeT < Art.BicycleDur + 0.35f) return false;
            bikeDone = true;
            w.St.Bicycle = 0;
            w.Fx.Dust(w.Pos.X, w.Pos.Y, S);
            w.Fx.Dust(w.Pos.X - w.Facing * 20 * S, w.Pos.Y, S);
            return true;
        }
        if (ph != Ph.Play) return true;
        if (w == victim && mode == Mode.Shot)
        {
            w.St.Pose = Pose.Surprise;
            w.St.MouthO = true;
            return false;
        }
        float tn = nextTouch.GetValueOrDefault(w, float.MaxValue) - now;
        float tl = now - lastTouch.GetValueOrDefault(w, -9);
        bool active = w == holder && mode is Mode.Flick or Mode.Air || w == catcher && mode == Mode.Air;
        if (!active)
        {
            w.St.Pose = Pose.Stand;
            w.St.JuggleK = 0;
            var o = Other(w);
            if (MathF.Abs(o.Pos.X - w.Pos.X) > 4 * S) w.Facing = o.Pos.X > w.Pos.X ? 1 : -1;
            w.St.LookX = h != null && P.Y < w.Pos.Y - 110 * S ? -0.25f : 0;
            return false;
        }
        float x = MathF.Min(tn >= 0 ? tn : float.MaxValue, tl);
        float k = MathF.Max(0, 1 - x / 0.16f);
        bool head = tn >= 0 && tn < tl && nextHead.GetValueOrDefault(w);
        w.St.Pose = Pose.Juggle;
        w.St.LookX = -0.3f;
        w.St.JuggleK = head ? 0 : k;
        w.St.JumpY = head ? -3f * k : 0;
        return false;
    }

    protected override void Cleanup(bool aborted)
    {
        App.Trace($"jongles cleanup aborted={aborted}");
        if (h != null)
        {
            var hh = h;
            h = null;
            if (App.Cfg.Fixed) hh.Restore();
            else App.Loose.Throw(hh, P, mode is Mode.Shot or Mode.Air or Mode.Pop ? V : PointF.Empty, (holder ?? A).Pos.Y - half);
        }
        if (aborted)
            foreach (var w in new[] { A, B })
                if (!w.IsRagdoll && !w.MouseGrabbing) w.Say("Hé ! Rends-moi le ballon !", 2f);
    }
}

/// <summary>Pendant les jongles : c'est la scène qui lui donne sa pose.</summary>
class BallerStep(Juggle j) : Step
{
    public override bool Update(Worker w, float dt) => j.Drive(w, dt);
    public override void End(Worker w) { w.St.JuggleK = 0; w.St.Bicycle = 0; w.St.JumpY = 0; w.St.LookX = 0; w.St.MouthO = false; }
}
