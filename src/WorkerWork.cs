namespace Ouvrier;

/// <summary>Entretien du bureau (dégâts dus à l'usure) et sieste dans le hamac.</summary>
partial class Worker
{
    static readonly string[] DustStart = { "Ça prend la poussière ici…", "Un petit coup de chiffon.", "Qui a laissé traîner ça ?" };
    static readonly string[] WebStart = { "Une toile d'araignée ?!", "Dehors, l'araignée !", "On n'est pas au grenier ici." };
    static readonly string[] CleanDone = { "Ça brille !", "Propre !", "Comme au premier jour." };
    static readonly string[] CrackStart = { "Ça se fissure…", "Faut colmater ça.", "Hmm, ça craque là-dedans." };
    static readonly string[] CrackDone = { "Un petit pansement et ça repart.", "Réparé, garanti 2 ans.", "Solide !" };
    static readonly string[] LeakNotice = { "Hein ? Ça goutte quelque part…", "J'entends un goutte-à-goutte…" };
    static readonly string[] LeakStart = { "Une fuite ! Vite !", "Ça goutte de partout !", "Qui a laissé le robinet ouvert ?!" };
    static readonly string[] LeakPlugged = { "Fuite colmatée !", "Et voilà, ça goutte plus.", "Bouché !" };
    static readonly string[] StainStart = { "Beurk, une tache.", "Faut frotter ça.", "C'est quoi cette tache ?" };
    static readonly string[] MopDone = { "Impeccable !", "Plus de trace !", "Nickel chrome." };
    static readonly string[] Spilled = { "Oups… mon café.", "Zut, j'ai renversé…", "Je nettoierai plus tard." };
    static readonly string[] TidyStart = { "On va ranger un peu.", "Celle-là, je la change de place.", "Un peu de rangement !" };
    static readonly string[] CarryKeep = { "Si, elle est mieux ici !", "Adjugé, elle reste là.", "Nouvelle adresse !" };
    static readonly string[] HamStart = { "Un petit hamac, ça vous dit ?", "C'est l'heure de la pause… version luxe.", "Ces deux-là feront de bons poteaux." };
    static readonly string[] HamPrep = { "Il me faut un deuxième poteau…", "Toi, tu viens par ici.", "Je prépare le coin sieste." };
    static readonly string[] HamTied = { "Un bon nœud de marin.", "Ça tiendra.", "Bien serré." };
    static readonly string[] HamIn = { "Ahhh… le grand luxe.", "Personne me dérange.", "Le paradis…" };
    static readonly string[] HamOut = { "Bien reposé !", "Allez, on range.", "Quelle sieste !" };
    static readonly string[] HamBroke = { "Saleté de nœud…", "Le nœud a lâché !", "J'avais dit nœud de marin…" };
    static readonly string[] HamDone = { "Et hop, rangé !", "Hamac plié." };
    static readonly string[] HamAbort = { "Bon, tant pis pour le hamac.", "Finalement, non." };

    const float HamMinGap = 78, HamMaxGap = 240;

    public PointF HandPoint() => St.Pose == Pose.Wipe ? ToWorld(Art.WipeHand(St)) : ToWorld(new PointF(11, -30));

    /// <summary>Où se tenir pour que le balai frotte sur <paramref name="spot"/>.</summary>
    public PointF MopPoint(PointF spot, int side) => new(spot.X - side * Art.BroomTip.X * S, spot.Y + 2 * S);

    /// <summary>Un nouveau dégât vient d'apparaître.</summary>
    public void Notice(Damage d)
    {
        if (Building || rag != null || Ham != null || cur is NapStep || d.Kind != WearKind.Leak) return;
        Say(Pick(LeakNotice), 2.2f);
    }

    // ---------------- réparations ----------------
    public void PlanFix(Damage d)
    {
        if (d == null || !d.Active) { PlanWander(); return; }
        d.Claimed = true;
        currentDamage = d;
        TargetIcon = d.IconName;
        RectangleF? G() => d.Active ? App.GlyphNow(d.IconName) : null;
        PointF? Spark() => d.IconName == null ? d.Spot : App.GlyphNow(d.IconName) is RectangleF g ? Center(g) : null;
        var done = new ActionStep(w => w.FinishFix(d));

        if (d.Kind == WearKind.Stain)
        {
            int side = d.Spot.X >= Pos.X ? 1 : -1;
            if (!OnAnyScreen(MopPoint(d.Spot, side), 10 * S)) side = -side;
            Say(Pick(StainStart), 2.2f);
            Enqueue(new WalkStep(() => d.Active ? MopPoint(d.Spot, side) : null, 75),
                    new MopStep(() => d.Spot, side, d, false),
                    done, new ThumbsStep(1.2f, Spark), new IdleStep(0.5f));
            return;
        }

        if (G() is not RectangleF g0) { ReleaseFix(); PlanWander(); return; }
        int s = ChooseSide(g0);
        PointF? Stand() => G() is RectangleF g ? StandPoint(g, s) : null;
        switch (d.Kind)
        {
            case WearKind.Dust:
            case WearKind.Web:
                Say(Pick(d.Kind == WearKind.Dust ? DustStart : WebStart), 2.2f);
                Enqueue(new WalkStep(Stand, 85), new WipeStep(G, s, d), done, new ThumbsStep(1.3f, Spark), new IdleStep(0.5f));
                break;
            case WearKind.Crack:
                Say(Pick(CrackStart), 2.2f);
                Enqueue(new WalkStep(Stand, 85), new HammerStep(G, s, 0, d, 1f, jolt: d.IconName), done, new ThumbsStep(1.3f, Spark), new IdleStep(0.5f));
                break;
            default: // fuite : on colmate au marteau, puis un coup de balai-serpillière dans la flaque
                Bang(0.8f);
                Enqueue(new ActionStep(w => w.Say(Pick(LeakStart), 2.2f)),
                        new WalkStep(Stand, 150, run: true),
                        new HammerStep(G, s, 0, d, 0.5f, jolt: d.IconName),
                        new ActionStep(w => w.Say(Pick(LeakPlugged), 2f)),
                        new IdleStep(0.3f),
                        new WalkStep(() => d.Active && d.PuddleCenter is PointF p ? MopPoint(p, s) : null, 70),
                        new MopStep(() => d.PuddleCenter, s, d, true),
                        done, new ThumbsStep(1.2f, Spark), new IdleStep(0.5f));
                break;
        }
    }

    void FinishFix(Damage d)
    {
        bool ok = d.Active;
        d.Complete();
        d.Claimed = false;
        if (currentDamage == d) currentDamage = null;
        if (ok) Stat("dégâts réparés");
        // les gravats (poussière, toiles, plâtre) partent à la benne, s'il y en a une
        if (ok && d.Kind is WearKind.Dust or WearKind.Web or WearKind.Crack && App.Test != "benne" && R.NextDouble() < 0.6) PlanSack();
        if (ok) Say(Pick(d.Kind switch { WearKind.Crack => CrackDone, WearKind.Leak or WearKind.Stain => MopDone, _ => CleanDone }), 2.2f);
    }

    void ReleaseFix()
    {
        if (currentDamage == null) return;
        currentDamage.Claimed = false;
        currentDamage = null;
    }

    // ---------------- hamac ----------------
    bool HamPairOk(RectangleF ga, RectangleF gb, string an, string bn)
    {
        if (Screen.FromPoint(Point.Round(Center(ga))).DeviceName != Screen.FromPoint(Point.Round(Center(gb))).DeviceName) return false;
        if (!OnAnyScreen(StandPoint(ga, -1), 18 * S) || !OnAnyScreen(StandPoint(gb, 1), 18 * S)) return false;
        float y = Center(ga).Y;
        foreach (var c in App.Icons) // rien entre les deux poteaux
        {
            if (c.Name == an || c.Name == bn) continue;
            var cc = Center(c.Glyph);
            if (cc.X > ga.Left && cc.X < gb.Right && MathF.Abs(cc.Y - y) < ga.Height * 1.2f) return false;
        }
        return true;
    }

    /// <summary>Deux icônes sur la même rangée, assez écartées, sans rien entre elles.</summary>
    (DesktopIcon A, DesktopIcon B)? FindHammockPair()
    {
        var found = new List<(DesktopIcon, DesktopIcon)>();
        foreach (var a in App.Icons)
            foreach (var b in App.Icons)
            {
                if (a.Name == b.Name || App.IconBusy(a.Name, this) || App.IconBusy(b.Name, this)) continue;
                float gap = b.Glyph.Left - a.Glyph.Right;
                if (gap < HamMinGap * S || gap > HamMaxGap * S) continue;
                if (MathF.Abs(Center(a.Glyph).Y - Center(b.Glyph).Y) > a.Glyph.Height * 0.3f) continue;
                if (HamPairOk(a.Glyph, b.Glyph, a.Name, b.Name)) found.Add((a, b));
            }
        if (found.Count == 0) return null;
        return found.OrderBy(p => Dist(Pos, Center(p.Item1.Glyph)) * (0.5 + R.NextDouble())).First();
    }

    /// <summary>Pas de paire toute prête : il choisit une icône A et une case libre à sa droite où apporter une icône B.</summary>
    bool PlanHammockMove(out DesktopIcon a, out DesktopIcon b, out PointF cell)
    {
        a = b = null; cell = default;
        var grid = App.Grid;
        if (grid == null || !App.Cfg.Relocate || !IconMover.CanMove) return false;
        var opts = new List<(DesktopIcon A, PointF C)>();
        foreach (var ic in App.Icons)
        {
            if (App.IconBusy(ic.Name, this)) continue;
            var c0 = Center(ic.Glyph);
            for (int k = 2; k <= 5; k++)
            {
                float gap = k * grid.CX - ic.Glyph.Width;
                if (gap < HamMinGap * S) continue;
                if (gap > HamMaxGap * S) break;
                bool free = true;
                for (int m = 1; m <= k && free; m++) free = !grid.Occupied(grid.Cell(c0, m, 0));
                if (!free) break;
                var c = grid.Cell(c0, k, 0);
                var gb = IconGrid.GlyphAt(c, ic.Glyph.Width);
                if (grid.Fits(c, ic.Glyph.Width) && CarryOk(gb) && HamPairOk(ic.Glyph, gb, ic.Name, null)) { opts.Add((ic, c)); break; }
            }
        }
        if (opts.Count == 0) return false;
        var pick = opts.OrderBy(o => Dist(Pos, o.C) * (0.5 + R.NextDouble())).First();
        b = App.Icons.Where(i => i.Name != pick.A.Name && CarryOk(i.Glyph) && !App.IconBusy(i.Name, this))
                     .OrderBy(i => Dist(Center(i.Glyph), pick.C) * (0.6 + R.NextDouble() * 0.8)).FirstOrDefault();
        if (b == null) return false;
        a = pick.A; cell = pick.C;
        return true;
    }

    public bool PlanHammock()
    {
        if (App.Icons.Count < 2) return false;
        string an, bn;
        if (FindHammockPair() is (DesktopIcon pa, DesktopIcon pb))
        {
            an = pa.Name; bn = pb.Name;
            Say(Pick(HamStart), 2.4f);
        }
        else if (PlanHammockMove(out var a, out var b, out var cell))
        {
            // il déménage d'abord une icône pour se faire un deuxième poteau (elle reste là après)
            an = a.Name; bn = b.Name;
            var ctx = new CarryCtx { Icon = b, Target = cell };
            var from = CarryPoint(b.Glyph);
            Say(Pick(HamPrep), 2.4f);
            Enqueue(new WalkStep(() => from, 85),
                    new CarryStep(ctx, CarryStep.Mode.Lift, null, 0.5f),
                    new CarryStep(ctx, CarryStep.Mode.Walk, CarryPoint(IconGrid.GlyphAt(cell, b.Glyph.Width)), 0),
                    new CarryStep(ctx, CarryStep.Mode.Place, null, 0.45f),
                    new IdleStep(0.4f),
                    new ActionStep(w => w.Say(Pick(HamStart), 2.4f)));
        }
        else return false;
        TargetIcon = an;
        Activity = "hammock";
        Stat("siestes");

        RectangleF? GA() => App.GlyphNow(an);
        RectangleF? GB() => App.GlyphNow(bn);
        Enqueue(
            new ActionStep(w =>
            {
                if (GA() is not RectangleF ga || GB() is not RectangleF gb || gb.Left - ga.Right < HamMinGap * w.S * 0.85f || !w.HamPairOk(ga, gb, an, bn))
                { w.AbortPlan(Pick(HamAbort)); return; }
                w.Ham = new Hammock(an, bn);
            }),
            new WalkStep(() => GA() is RectangleF g ? StandPoint(g, -1) : null, 80),
            new WipeStep(GA, -1, null, 1.6f, rope: true),
            new ActionStep(w => { if (w.Ham != null) { w.Ham.Stage = HamStage.Holding; w.Say(Pick(HamTied), 1.8f); } }),
            new WalkStep(() => Ham != null && GB() is RectangleF g ? StandPoint(g, 1) : null, 60),
            new WipeStep(GB, 1, null, 1.6f, rope: true),
            new ActionStep(w => { if (w.Ham != null) w.Ham.Stage = HamStage.Full; }),
            new WalkStep(() => Ham?.GroundCenter(this), 60),
            new HamClimbStep(),
            new HamRestStep(Rf(18f, 32f)));
        return true;
    }

    /// <summary>Le pantin dans la position allongée du hamac.</summary>
    Ragdoll LoungeRag(PointF center, float ground)
    {
        float a = -80f * Facing, ra = a * MathF.PI / 180f;
        var feet = new PointF(center.X - 40 * MathF.Sin(ra) * S, center.Y + 40 * MathF.Cos(ra) * S);
        return new Ragdoll(feet, Facing, S, SystemInformation.VirtualScreen, ground, a);
    }

    /// <summary>Il sort du hamac (ou en tombe), puis le décroche.</summary>
    internal void LeaveHammock(bool? fall = null)
    {
        var h = Ham;
        if (h == null) return;
        var c = h.BodyCenter(this) ?? Pos;
        var gc = h.GroundCenter(this) ?? Pos;
        h.Occupied = false; h.Load = 0;
        h.Release();
        St.EyesClosed = false; St.Snot = 0; St.Pose = Pose.Stand;
        Pos = gc;
        string an = h.A, bn = h.B;
        var untieA = new Step[]
        {
            new WalkStep(() => App.GlyphNow(an) is RectangleF g ? StandPoint(g, -1) : null, 75),
            new WipeStep(() => App.GlyphNow(an), -1, null, 1.2f, rope: true),
            new ActionStep(w => { w.Ham = null; w.Say(Pick(HamDone), 2f); }),
            new IdleStep(0.6f),
        };
        if (fall ?? R.NextDouble() < 0.22)
        {
            h.Stage = HamStage.Drape;
            h.SwayV += 40 * S;
            rag = LoungeRag(c, gc.Y);
            ragT = settleT = 0;
            dragging = false;
            St.Scared = true;
            Say(Pick(Thrown), 1.4f);
            Insert(new Step[] { new ActionStep(w => w.Say(Pick(HamBroke), 2.4f)) }.Concat(untieA).ToArray());
        }
        else
        {
            Insert(new Step[]
            {
                new ActionStep(w => w.Say(Pick(HamOut), 2f)),
                new StretchStep(1.4f),
                new WalkStep(() => App.GlyphNow(bn) is RectangleF g ? StandPoint(g, 1) : null, 75),
                new WipeStep(() => App.GlyphNow(bn), 1, null, 1.2f, rope: true),
                new ActionStep(w => { if (w.Ham != null) w.Ham.Stage = HamStage.Drape; }),
            }.Concat(untieA).ToArray());
        }
    }

    void UpdateHammock(float dt)
    {
        var h = Ham;
        h.SwayV += (-9f * h.Sway - 0.6f * h.SwayV) * dt;
        if (h.Occupied && R.NextDouble() < dt * 0.4) h.SwayV += Rf(-1, 1) * 20 * S; // petit coup de vent
        h.Sway += h.SwayV * dt;
        if (h.Occupied)
        {
            float pull = 2.5f * S * h.Load, sw = h.Sway * 0.12f;
            h.HA?.Offset(pull + sw, h.Load * S);
            h.HB?.Offset(-pull + sw, h.Load * S);
        }
    }

    public void SayHamIn() => Say(Pick(HamIn), 2.2f);

    public void SnoreAt()
    {
        var p = Ham?.BodyCenter(this) ?? Pos;
        Fx.Zzz(p.X - 14 * S * Facing, p.Y - 22 * S, S);
    }
}

// ======================= étapes =======================

/// <summary>Frotte une icône au chiffon (ou fait un nœud avec une corde, si <paramref name="rope"/>).</summary>
class WipeStep(Func<RectangleF?> rect, int side, IWork work, float dur = 0, bool rope = false) : Step
{
    float t, puff;
    public override void Begin(Worker w) { w.St.Rope = rope; }
    public override bool Update(Worker w, float dt)
    {
        var r = rect();
        if (r == null || (work != null && !work.Active)) return true;
        var stand = w.StandPoint(r.Value, side);
        float dx = stand.X - w.Pos.X, dy = stand.Y - w.Pos.Y;
        if (dx * dx + dy * dy > 9 * w.S * w.S) { w.MoveToward(stand, 120, dt); return false; }
        w.Pos = stand;
        w.Facing = side;
        w.St.Pose = Pose.Wipe;
        w.St.Rope = rope;
        w.St.LookX = 0.5f;
        t += dt;
        w.St.WipePhase += dt * (rope ? 14f : 11f);
        puff -= dt;
        if (puff <= 0 && !rope)
        {
            puff = 0.12f;
            var h = w.HandPoint();
            w.Fx.Fluff(h.X + side * 3 * w.S, h.Y, w.S, work is Damage { Kind: WearKind.Web } ? Color.White : Color.FromArgb(190, 182, 166));
        }
        if (work != null)
        {
            work.Progress = MathF.Min(1, work.Progress + dt / work.BuildTime);
            return work.Progress >= 1;
        }
        return t >= dur;
    }
    public override void End(Worker w) { w.St.Rope = false; w.St.LookX = 0; }
}

/// <summary>Frotte au balai sur place (tache, flaque).</summary>
class MopStep(Func<PointF?> spot, int side, IWork work, bool water) : Step
{
    float fx;
    public override bool Update(Worker w, float dt)
    {
        if (spot() is not PointF p || !work.Active) return true;
        var stand = w.MopPoint(p, side);
        float dx = stand.X - w.Pos.X, dy = stand.Y - w.Pos.Y;
        if (dx * dx + dy * dy > 9 * w.S * w.S) { w.MoveToward(stand, 70, dt); return false; }
        w.Pos = stand;
        w.Facing = side;
        w.St.Pose = Pose.Sweep;
        w.St.SweepPhase += dt * 11f;
        fx -= dt;
        if (fx <= 0)
        {
            fx = 0.12f;
            if (water)
            {
                var tip = w.ToWorld(new PointF(Art.BroomTip.X + MathF.Sin(w.St.SweepPhase) * 7f, 0));
                w.Fx.Splash(tip.X, tip.Y, w.S);
            }
            else w.BroomDust(2, Color.FromArgb(170, 140, 110));
        }
        work.Progress = MathF.Min(1, work.Progress + dt / work.BuildTime);
        return work.Progress >= 1;
    }
}

/// <summary>Un petit saut et il s'installe dans le hamac.</summary>
class HamClimbStep : Step
{
    float t;
    bool inside;
    public override bool Update(Worker w, float dt)
    {
        var h = w.Ham;
        if (h == null || h.Stage != HamStage.Full) return true;
        t += dt;
        if (!inside)
        {
            w.St.Pose = Pose.Stand;
            w.St.JumpY = -MathF.Sin(MathF.Min(1, t / 0.35f) * MathF.PI) * 10f;
            if (t < 0.3f) return false;
            inside = true;
            w.St.JumpY = 0;
            w.Facing = w.R.Next(2) == 0 ? 1 : -1;
            h.Occupied = true;
            h.Grab(w);
            h.SwayV += 25 * w.S;
            w.Say(w.R.NextDouble() < 0.5 ? "Ahhh…" : "Hop !", 1.2f);
        }
        w.St.Pose = Pose.Lounge;
        if (h.GroundCenter(w) is PointF gc) w.Pos = gc;
        h.Load = MathF.Min(1, h.Load + dt / 0.4f);
        return t >= 0.8f;
    }
}

/// <summary>La sieste dans le hamac. À la fin, il en sort… ou le nœud lâche.</summary>
class HamRestStep(float dur) : Step
{
    float t, z = 1.5f;
    bool said, finished;
    public override void Begin(Worker w) { w.SinceNap = 0; w.SinceBreak = 0; }
    public override bool Update(Worker w, float dt)
    {
        var h = w.Ham;
        if (h == null || !h.Occupied) return true;
        if (h.GroundCenter(w) == null) { finished = true; return true; } // une icône a disparu
        t += dt;
        w.St.Pose = Pose.Lounge;
        if (!said && t > 1.2f) { said = true; w.SayHamIn(); }
        w.St.EyesClosed = t > 3f;
        w.St.Snot = t > 5f ? MathF.Max(0, MathF.Sin(t * 1.3f)) : 0;
        if (t > 4f) { z -= dt; if (z <= 0) { z = 1.6f; w.SnoreAt(); } }
        if (t < dur) return false;
        finished = true;
        return true;
    }
    public override void End(Worker w)
    {
        w.St.EyesClosed = false;
        w.St.Snot = 0;
        if (finished) w.LeaveHammock();
    }
}
