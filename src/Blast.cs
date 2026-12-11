namespace Ouvrier;

// ============================================================================
//  Secoué trop fort : il devient survolté, rebondit partout sur les bords de
//  l'écran quand on le lâche, puis se relève et lâche un rayon d'énergie qui
//  fait valser les icônes.
// ============================================================================
partial class Worker
{
    static readonly string[] ShakeLines = { "Arrête de me secouer !", "Hé ! Doucement !", "Je vais vomir…", "Je suis pas un shaker !" };
    static readonly string[] ChargedLines = { "Là… tu m'as vraiment énervé !!!", "OK. Tu l'auras voulu.", "Je sens une force monter en moi…" };
    static readonly string[] SuperLines = { "WAAAAAAAAH !!!", "BOING BOING BOING !", "Plus rien ne m'arrête !!!" };
    internal static readonly string[] BlastDone = { "Ouf… ça va mieux.", "Voilà. Range-moi tout ça maintenant.", "Ça, c'était pour le shaker.", "Faut pas me chercher." };
    internal static readonly string[] BlastMiss = { "Raté… bon, ça défoule quand même.", "Même pas une icône. Pfff." };

    // secousse
    float shake; int shakeSaid; bool charged, shakeInit;
    PointF shakeLast; int shakeDirX, shakeDirY; float shakeRunX, shakeRunY, auraT;
    // super rebonds
    float superT, superFx; int superBounces; bool blastNext;

    /// <summary>Secoué assez fort : au prochain lâcher il part en super rebonds.</summary>
    public bool Charged => charged;
    public bool SuperBouncing => superT > 0;

    void ResetShake()
    {
        shake = 0; shakeSaid = 0; shakeInit = false;
        shakeDirX = shakeDirY = 0; shakeRunX = shakeRunY = 0;
    }

    /// <summary>Chaque demi-tour franc de la souris pendant qu'on le tient compte comme une secousse.</summary>
    void TrackShake(PointF c)
    {
        if (!shakeInit) { shakeInit = true; shakeLast = c; return; }
        float dx = c.X - shakeLast.X, dy = c.Y - shakeLast.Y;
        shakeLast = c;
        ShakeAxis(dx, ref shakeDirX, ref shakeRunX);
        ShakeAxis(dy, ref shakeDirY, ref shakeRunY);
    }

    void ShakeAxis(float d, ref int dir, ref float run)
    {
        if (MathF.Abs(d) < 0.5f) return;
        int s = d > 0 ? 1 : -1;
        if (s == dir) { run += MathF.Abs(d); return; }
        if (dir != 0 && run > 28 * S) shake += 1;
        dir = s;
        run = MathF.Abs(d);
    }

    /// <summary>Pendant qu'on le tient : la jauge retombe doucement, il râle, puis il devient survolté.</summary>
    void ShakeTick(float dt)
    {
        if (charged)
        {
            St.Angry = true;
            Aura(dt);
            return;
        }
        shake = MathF.Max(0, shake - dt * 1.5f);
        if (shake >= 3 && shakeSaid == 0) { shakeSaid = 1; Say(Pick(ShakeLines), 1.5f); }
        if (shake >= 7)
        {
            charged = true;
            St.Angry = true;
            Say(Pick(ChargedLines), 2f);
            var h = rag.P[Ragdoll.Head];
            Fx.Twinkles(h.X, h.Y, 26 * S, 8, S);
            App.Trace($"{Name} survolté (secoué)");
        }
    }

    /// <summary>Petites étincelles dorées qui montent autour de lui.</summary>
    void Aura(float dt)
    {
        auraT -= dt;
        if (auraT > 0 || rag == null) return;
        auraT = 0.045f;
        var b = rag.Bounds;
        float x = Particles.Rnd(b.Left, b.Right), y = Particles.Rnd(b.Top, b.Bottom);
        Fx.Add(new Particle
        {
            K = PK.Spark, X = x, Y = y, VX = Particles.Rnd(-30, 30) * S, VY = -Particles.Rnd(90, 170) * S,
            Life = Particles.Rnd(0.25f, 0.45f), Size = Particles.Rnd(1.6f, 2.6f) * S,
            C = R.NextDouble() < 0.5 ? Color.FromArgb(255, 226, 90) : Color.FromArgb(150, 220, 255),
        });
    }

    /// <summary>Lâché survolté : il rebondit sans perdre de vitesse sur les quatre bords de l'écran.</summary>
    void StartSuper()
    {
        var wa = Screen.FromPoint(Point.Round(rag.P[Ragdoll.Pelvis])).WorkingArea;
        rag.Walls = wa;
        rag.Ground = wa.Bottom - 2;
        rag.Bouncy = 0.97f;
        var v = rag.Velocity;
        float sp = MathF.Sqrt(v.X * v.X + v.Y * v.Y);
        if (sp < 2 * S)
        {
            // lâché tout doucement : il jaillit quand même de la main
            int side = rag.P[Ragdoll.Pelvis].X < wa.X + wa.Width / 2f ? 1 : -1;
            rag.Push(side * 14 * S - v.X, -16 * S - v.Y);
        }
        superT = 3.6f; superFx = 0; superBounces = 0;
        blastNext = true; flung = true;
        St.Scared = false; St.Dizzy = false; St.MouthO = true;
        Say(Pick(SuperLines), 1.6f);
        Stat("vols planés");
        App.Trace($"{Name} super rebonds");
    }

    void SuperTick(float dt)
    {
        superT -= dt;
        superFx -= dt;
        // il garde son élan (ni trop lent, ni au point de traverser l'écran en une image)
        var v = rag.Velocity;
        float sp = MathF.Sqrt(v.X * v.X + v.Y * v.Y), min = 13 * S, max = 22 * S;
        if (sp < 0.5f) rag.Push((R.NextDouble() < 0.5 ? -1 : 1) * min * 0.7f, -min * 0.7f);
        else if (sp < min) rag.Push(v.X / sp * (min - sp), v.Y / sp * (min - sp));
        else if (sp > max) rag.Push(-v.X / sp * (sp - max), -v.Y / sp * (sp - max));
        if (rag.WallImpact > 4 * S && superFx <= 0)
        {
            superFx = 0.09f;
            superBounces++;
            var p = rag.WallAt;
            Fx.Twinkles(p.X, p.Y, 14 * S, 4, S);
            for (int i = 0; i < 3; i++) Fx.Dust(p.X, p.Y, S);
            for (int i = 0; i < 6; i++)
            {
                float a = Particles.Rnd(0, MathF.PI * 2), s = Particles.Rnd(160, 320) * S;
                Fx.Add(new Particle { K = PK.Spark, X = p.X, Y = p.Y, VX = MathF.Cos(a) * s, VY = MathF.Sin(a) * s, Life = 0.25f, Size = 2.2f * S, C = Color.FromArgb(255, 236, 120), Drag = 0.02f });
            }
        }
        // traînée d'étincelles
        var pel = rag.P[Ragdoll.Pelvis];
        Fx.Add(new Particle { K = PK.Spark, X = pel.X, Y = pel.Y, VX = -v.X * 4, VY = -v.Y * 4, Life = 0.2f, Size = 2 * S, C = Color.FromArgb(150, 220, 255) });
        St.Angry = true; St.MouthO = true; St.Scared = false; St.Dizzy = false;
        if (superT > 0) return;
        // fin du délire : il retombe normalement
        rag.Bouncy = 0;
        rag.Walls = SystemInformation.VirtualScreen;
        St.MouthO = false;
        ragT = settleT = 0;
        App.Trace($"{Name} fin des super rebonds ({superBounces} rebonds)");
    }

    /// <summary>On le rattrape en plein vol survolté : les rebonds s'arrêtent, mais il reste chargé.</summary>
    void StopSuper()
    {
        if (superT <= 0 || rag == null) return;
        superT = 0;
        rag.Bouncy = 0;
        rag.Walls = SystemInformation.VirtualScreen;
        St.MouthO = false;
    }

    /// <summary>Le rayon : il vise la direction où il y a le plus d'icônes à souffler.</summary>
    public void PlanBlast()
    {
        var wa = Screen.FromPoint(Point.Round(Pos)).WorkingArea;
        int bestSide = Pos.X < wa.X + wa.Width / 2f ? 1 : -1;
        float bestAim = -12; int bestN = 0;
        if (IconMover.CanMove)
        {
            var icons = App.Icons.Where(ic => !App.IconBusy(ic.Name, this)).Select(ic => Center(ic.Glyph)).ToList();
            foreach (int side in new[] { 1, -1 })
                for (float a = -60; a <= 10; a += 5)
                {
                    float ra = a * MathF.PI / 180f;
                    var d = new PointF(side * MathF.Cos(ra), MathF.Sin(ra));
                    var o = new PointF(Pos.X + side * 22 * S, Pos.Y - 46 * S);
                    float len = BlastStep.Reach(o, d, wa, S);
                    int n = icons.Count(c => BlastStep.InBeam(o, d, len, c, S, out _));
                    if (n > bestN || n == bestN && n > 0 && MathF.Abs(a + 12) < MathF.Abs(bestAim + 12)) { bestN = n; bestSide = side; bestAim = a; }
                }
        }
        Activity = "blast";
        App.Trace($"{Name} rayon : vise {(bestSide > 0 ? "à droite" : "à gauche")} à {-bestAim:0}° ({bestN} icônes dans l'axe)");
        Enqueue(new BlastStep(bestSide, bestAim), new IdleStep(0.5f));
    }
}

/// <summary>Charge (« Kaaa… mééé… »), puis le rayon part et souffle les icônes sur son passage.</summary>
class BlastStep(int side, float aimDeg) : Step
{
    const float ChargeT = 2.1f, FireT = 1.25f, FadeT = 0.35f;
    float t, fx, len, maxLen;
    int ph, hits;
    bool said2;
    PointF origin, dir;
    readonly HashSet<string> done = new();
    RectangleF? bounds;

    /// <summary>Zone couverte par le rayon (pour agrandir la fenêtre de l'ouvrier pendant le tir).</summary>
    public RectangleF? Bounds => bounds;

    /// <summary>Longueur du rayon jusqu'au bord de l'écran (plafonnée).</summary>
    public static float Reach(PointF o, PointF d, Rectangle wa, float s)
    {
        float t = 1600 * s;
        if (d.X > 0.001f) t = MathF.Min(t, (wa.Right - o.X) / d.X);
        if (d.X < -0.001f) t = MathF.Min(t, (wa.Left - o.X) / d.X);
        if (d.Y > 0.001f) t = MathF.Min(t, (wa.Bottom - o.Y) / d.Y);
        if (d.Y < -0.001f) t = MathF.Min(t, (wa.Top - o.Y) / d.Y);
        return MathF.Max(60 * s, t);
    }

    /// <summary>Le point <paramref name="c"/> est-il dans le faisceau (qui s'évase un peu en s'éloignant) ?</summary>
    public static bool InBeam(PointF o, PointF d, float len, PointF c, float s, out float along)
    {
        float rx = c.X - o.X, ry = c.Y - o.Y;
        along = rx * d.X + ry * d.Y;
        float perp = MathF.Abs(rx * d.Y - ry * d.X);
        return along > -10 * s && along <= len + 20 * s && perp < 44 * s + along * 0.06f;
    }

    public override void Begin(Worker w)
    {
        w.Facing = side;
        w.St.Pose = Pose.Blast;
        w.St.BlastAim = aimDeg - Art.BlastLean;
        w.St.BlastCharge = 0; w.St.BlastFire = 0;
        w.St.Angry = true;
        w.Say("Kaaa… mééé…", 1.2f);
    }

    public override bool Update(Worker w, float dt)
    {
        t += dt;
        fx -= dt;
        w.Facing = side;
        w.St.Pose = Pose.Blast;
        switch (ph)
        {
            case 0: // charge : la boule grossit, des étincelles sont aspirées vers ses mains
            {
                float k = Math.Clamp(t / ChargeT, 0, 1);
                w.St.BlastCharge = k;
                w.St.MouthO = false;
                if (!said2 && t > ChargeT * 0.5f) { said2 = true; w.Say("…haaa… mééé…", 1.2f); }
                var c = w.ToWorld(Art.BlastHand(w.St));
                if (fx <= 0)
                {
                    fx = 0.035f;
                    float a = Particles.Rnd(0, MathF.PI * 2), r = Particles.Rnd(45, 75) * w.S, life = 0.28f;
                    w.Fx.Add(new Particle
                    {
                        K = PK.Spark, X = c.X + MathF.Cos(a) * r, Y = c.Y + MathF.Sin(a) * r,
                        VX = -MathF.Cos(a) * r / life, VY = -MathF.Sin(a) * r / life,
                        Life = life, Size = 1.8f * w.S, C = Color.FromArgb(170, 225, 255),
                    });
                    if (w.R.NextDouble() < 0.12 * k) w.Fx.Dust(w.Pos.X + Particles.Rnd(-14, 14) * w.S, w.Pos.Y, w.S);
                }
                if (t < ChargeT) return false;
                Fire(w);
                return false;
            }
            case 1: // tir
            {
                // il recule un peu sous la poussée
                var wa = Screen.FromPoint(Point.Round(w.Pos)).WorkingArea;
                float nx = Math.Clamp(w.Pos.X - side * 26 * w.S * dt, wa.Left + 20 * w.S, wa.Right - 20 * w.S);
                w.Pos = new PointF(nx, w.Pos.Y);
                origin = BeamOrigin(w);
                len = MathF.Min(maxLen, len + 3400 * w.S * dt);
                Hit(w);
                if (fx <= 0)
                {
                    fx = 0.03f;
                    float along = Particles.Rnd(0, len);
                    w.Fx.Add(new Particle
                    {
                        K = PK.Spark, X = origin.X + dir.X * along, Y = origin.Y + dir.Y * along,
                        VX = (dir.X * 200 + Particles.Rnd(-120, 120)) * w.S, VY = (dir.Y * 200 + Particles.Rnd(-120, 120)) * w.S,
                        Life = 0.3f, Size = 2 * w.S, C = Color.FromArgb(220, 240, 255),
                    });
                    if (w.R.NextDouble() < 0.35) w.Fx.Dust(w.Pos.X - side * 10 * w.S, w.Pos.Y, w.S);
                }
                if (t < FireT) return false;
                ph = 2; t = 0;
                return false;
            }
            default: // le rayon s'éteint
                origin = BeamOrigin(w);
                if (t < FadeT) return false;
                w.App.Trace($"rayon : {hits} icônes soufflées");
                w.Say(w.PickLine(hits > 0 ? Worker.BlastDone : Worker.BlastMiss), 2.2f);
                return true;
        }
    }

    PointF BeamOrigin(Worker w)
    {
        var h = w.ToWorld(Art.BlastHand(w.St));
        return new PointF(h.X + dir.X * 5 * w.S, h.Y + dir.Y * 5 * w.S);
    }

    void Fire(Worker w)
    {
        ph = 1; t = 0;
        w.St.BlastFire = 1;
        w.St.BlastCharge = 1;
        w.St.MouthO = true;
        var ld = Art.BlastDir(w.St);
        dir = new PointF(ld.X * side, ld.Y);
        origin = BeamOrigin(w);
        var wa = Screen.FromPoint(Point.Round(w.Pos)).WorkingArea;
        maxLen = Reach(origin, dir, wa, w.S);
        len = 0;
        var end = new PointF(origin.X + dir.X * maxLen, origin.Y + dir.Y * maxLen);
        var r = RectangleF.FromLTRB(MathF.Min(origin.X, end.X), MathF.Min(origin.Y, end.Y), MathF.Max(origin.X, end.X), MathF.Max(origin.Y, end.Y));
        r.Inflate(70 * w.S, 70 * w.S);
        bounds = r;
        w.Say("HAAAAAAAAA !!!", 1.4f);
        w.Stat("rayons d'énergie");
        // l'onde de choc au départ souffle ce qui est collé à lui
        var body = new PointF(w.Pos.X, w.Pos.Y - 40 * w.S);
        foreach (var ic in w.App.Icons.ToList())
        {
            var c = Worker.Center(ic.Glyph);
            float d = Worker.Dist(c, body);
            if (d > 120 * w.S || d < 1) continue;
            Fling(w, ic, new PointF((c.X - body.X) / d, (c.Y - body.Y) / d), 0.6f);
        }
    }

    void Hit(Worker w)
    {
        if (!IconMover.CanMove || hits >= 16) return;
        foreach (var ic in w.App.Icons.ToList())
        {
            if (done.Contains(ic.Name)) continue;
            if (!InBeam(origin, dir, len, Worker.Center(ic.Glyph), w.S, out _)) continue;
            Fling(w, ic, dir, 1f);
        }
    }

    void Fling(Worker w, DesktopIcon ic, PointF d, float power)
    {
        if (hits >= 16 || !IconMover.CanMove || done.Contains(ic.Name) || w.App.IconBusy(ic.Name, w)) return;
        done.Add(ic.Name);
        var h = IconHandle.Grab(ic);
        if (h == null) return;
        var c = Worker.Center(h.Glyph);
        var wa = Screen.FromPoint(Point.Round(c)).WorkingArea;
        float sp = (900 + (float)w.R.NextDouble() * 600) * w.S * power;
        // un peu de travers aussi, pour que ça s'éparpille
        float side2 = (float)(w.R.NextDouble() * 2 - 1) * 260 * w.S * power;
        var v = new PointF(d.X * sp - d.Y * side2, d.Y * sp + d.X * side2 - (200 + (float)w.R.NextDouble() * 400) * w.S * power);
        float ground = MathF.Min(c.Y + (float)w.R.NextDouble() * 180 * w.S, wa.Bottom);
        w.App.Loose.Throw(h, c, v, ground);
        w.Fx.Twinkles(c.X, c.Y, 16 * w.S, 4, w.S);
        hits++;
        w.App.Trace($"rayon souffle {ic.Name}");
    }

    public void Draw(Graphics g, Worker w)
    {
        if (ph == 0 || len <= 0) return;
        float k = ph == 1 ? Math.Clamp(t / 0.08f, 0, 1) : 1 - Math.Clamp(t / FadeT, 0, 1);
        Art.DrawBeam(g, origin, dir, len, w.S, w.St.Time, k);
    }

    public override void End(Worker w)
    {
        w.St.BlastCharge = 0; w.St.BlastFire = 0;
        w.St.Angry = false; w.St.MouthO = false;
        w.St.Pose = Pose.Stand;
        bounds = null;
        if (w.Activity == "blast") w.Activity = "idle";
    }
}
