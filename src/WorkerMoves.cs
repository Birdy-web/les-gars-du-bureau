namespace Ouvrier;

// ============================================================================
//  Icônes bousculées : poussées au balai, shootées quand il est énervé
// ============================================================================
partial class Worker
{
    static readonly string[] Angry = { "Grrr… ça m'énerve !", "Ah c'est comme ça ?!", "Je vais me défouler, moi…", "Pas content. Pas content du tout." };
    internal static readonly string[] KickDone = { "Et toc !", "Ça soulage.", "Ça t'apprendra !", "But !!!" };
    internal static readonly string[] KickHurt = { "Aïe, mon pied !", "Ouille ouille ouille…", "Elle est dure, celle-là !" };
    static readonly string[] PushStart = { "Allez, pousse-toi de là.", "Un coup de balai… et on pousse !", "Celle-là gêne le passage." };
    internal static readonly string[] PushDone = { "Voilà, c'est dégagé.", "Bien mieux comme ça.", "Et hop, poussée !" };
    internal static readonly string[] PushStuck = { "Elle veut pas bouger…", "Collée au bureau, celle-là.", "Bon, elle reste là." };
    static readonly string[] DrivePoked = { "Je conduis, là !", "Pas pendant la manœuvre !", "Attention, engin en mouvement !" };

    public string PickLine(string[] a) => a[R.Next(a.Length)];

    /// <summary>Où il se tient pour shooter dans une icône (le pied touche le bas de l'image).</summary>
    public PointF KickPoint(RectangleF icon, int side) =>
        new(side > 0 ? icon.Left - 14 * S : icon.Right + 14 * S, icon.Bottom + 2 * S);

    /// <summary>Énervé : il va shooter dans l'icône la plus proche.</summary>
    public void PlanKick()
    {
        var wa = Screen.FromPoint(Point.Round(Pos)).WorkingArea;
        DesktopIcon best = null; int side = 1; float bd = 520 * S;
        if (IconMover.CanMove)
            foreach (var ic in App.Icons)
            {
                if (App.IconBusy(ic.Name, this)) continue;
                var g = ic.Glyph;
                // il shoote vers l'intérieur de l'écran (là où il y a de la place)
                float roomR = wa.Right - g.Right, roomL = g.Left - wa.Left;
                int sd = roomR >= roomL ? 1 : -1;
                var kp = KickPoint(g, sd);
                if (!wa.Contains(Point.Round(kp)) || kp.Y - 90 * S < wa.Top) continue;
                float d = Dist(Pos, kp);
                if (d < bd) { bd = d; best = ic; side = sd; }
            }
        if (best == null)
        {
            Say("Grrr… même pas une icône à shooter.", 2f);
            Enqueue(new IdleStep(1.2f));
            return;
        }
        string n = best.Name;
        TargetIcon = n;
        Activity = "kick";
        Enqueue(new WalkStep(() => App.GlyphOf(n) is RectangleF g ? KickPoint(g, side) : null, 120, run: true),
                new KickStep(n, side),
                new IdleStep(0.8f));
    }

    /// <summary>Il pousse une icône au balai : d'une case ou deux (elle reste là), ou juste un peu si elles sont fixes.</summary>
    public bool PlanSweepPush()
    {
        if (!IconMover.CanMove) return false;
        var grid = App.Grid;
        bool fixedIcons = App.Cfg.Fixed;
        var opts = new List<(DesktopIcon I, int Dir, PointF? Cell)>();
        foreach (var ic in App.Icons)
        {
            if (App.IconBusy(ic.Name, this) || Dist(Pos, Center(ic.Glyph)) > 900 * S) continue;
            var c0 = Center(ic.Glyph);
            string scr = Screen.FromPoint(Point.Round(c0)).DeviceName;
            foreach (int dir in new[] { 1, -1 })
            {
                if (!OnAnyScreen(SweepPoint(ic.Glyph, dir), 18 * S)) continue;
                if (fixedIcons || grid == null) { opts.Add((ic, dir, null)); continue; }
                // cases libres d'affilée dans la direction de la poussée
                for (int k = 1; k <= 3; k++)
                {
                    var c = grid.Cell(c0, dir * k, 0);
                    if (grid.Occupied(c, ic.Name) || !grid.Fits(c, ic.Glyph.Width) || Screen.FromPoint(Point.Round(c)).DeviceName != scr) break;
                    if (R.NextDouble() < 0.6 || k == 1) opts.Add((ic, dir, c));
                }
            }
        }
        if (opts.Count == 0) return false;
        var pick = opts.OrderBy(o => Dist(Pos, SweepPoint(o.I.Glyph, o.Dir)) * (0.4 + R.NextDouble())).First();
        string n = pick.I.Name;
        int side = pick.Dir;
        TargetIcon = n;
        Activity = "push";
        Say(Pick(PushStart), 2.2f);
        Enqueue(new WalkStep(() => App.GlyphOf(n) is RectangleF g ? SweepPoint(g, side) : null, 75),
                new SweepPushStep(n, side, pick.Cell),
                new IdleStep(0.6f));
        return true;
    }
}

/// <summary>Arme la jambe… et shoote dans l'icône (elle s'envole et reste où elle retombe).</summary>
class KickStep(string name, int side) : Step
{
    float t;
    bool hit;
    IconHandle h;
    float joltT;

    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.Facing = side;
        w.St.Pose = Pose.Kick;
        w.St.KickPhase = t < 0.45f ? -Art.Ease(t / 0.45f)
                       : t < 0.56f ? -1 + 2 * (t - 0.45f) / 0.11f
                       : 1 - Art.Ease((t - 0.7f) / 0.4f);
        if (!hit && t >= 0.53f)
        {
            hit = true;
            Impact(w);
        }
        if (joltT > 0) { joltT -= dt; if (joltT <= 0) { h?.Restore(); h = null; } }
        return t >= 1.15f;
    }

    void Impact(Worker w)
    {
        var ic = w.App.IconOf(name);
        h = IconHandle.Grab(ic);
        var foot = w.ToWorld(new PointF(22, -10));
        w.Fx.Twinkles(foot.X, foot.Y, 10 * w.S, 5, w.S);
        w.Stat("coups de pied");
        bool hurt;
        if (h == null) hurt = true;
        else if (w.App.Cfg.Fixed)
        {
            // icônes fixes : elle tressaute à peine… et c'est son pied qui prend
            h.Light = true;
            h.Offset(side * 7 * w.S, -4 * w.S);
            joltT = 0.16f;
            hurt = true;
        }
        else
        {
            var c = Worker.Center(h.Glyph);
            var v = new PointF(side * (560 + (float)w.R.NextDouble() * 360) * w.S, -(420 + (float)w.R.NextDouble() * 240) * w.S);
            w.App.Loose.Throw(h, c, v, c.Y);
            w.App.Trace($"kick {name} by {w.Name} v={v}");
            h = null;
            hurt = w.R.NextDouble() < 0.3;
        }
        w.TargetIcon = null;
        w.Insert(hurt
            ? new Step[] { new SurpriseStep(0.6f), new ActionStep(x => x.Say(x.PickLine(Worker.KickHurt), 2f)), new DizzyStep(0.9f) }
            : new Step[] { new ActionStep(x => x.Say(x.PickLine(Worker.KickDone), 1.8f)), new ThumbsStep(1.2f) });
    }

    public override void End(Worker w)
    {
        w.St.KickPhase = 0;
        h?.Restore();
        h = null;
    }
}

/// <summary>
/// Balaie contre une icône puis la pousse en avançant. Sans case d'arrivée (icônes fixes),
/// elle bouge à peine et revient à sa place.
/// </summary>
class SweepPushStep(string name, int dir, PointF? cell) : Step
{
    float t, dust, back;
    IconHandle h;
    PointF start, c0;
    float dist;
    int ph;

    public override void Begin(Worker w)
    {
        h = IconHandle.Grab(w.App.IconOf(name));
        if (h == null) return;
        if (cell == null) h.Light = true;
        start = w.Pos;
        c0 = Worker.Center(h.OrigGlyph);
        dist = cell is PointF c ? MathF.Abs(c.X - c0.X) : 10 * w.S;
    }

    public override bool Update(Worker w, float dt)
    {
        t += dt;
        if (h == null) return t > 0.5f;
        w.Facing = dir;
        dust -= dt;
        switch (ph)
        {
            case 0: // il balaie contre l'icône
                w.St.Pose = Pose.Sweep;
                w.St.SweepPhase += dt * 10f;
                h.Offset(MathF.Sin(t * 22f) * 1.2f * w.S, 0);
                if (dust <= 0) { dust = 0.12f; w.BroomDust(2); }
                if (t > 0.9f) { ph = 1; t = 0; }
                break;
            case 1: // il pousse
            {
                var to = new PointF(start.X + dir * dist, start.Y + (cell is PointF cc ? cc.Y - c0.Y : 0));
                bool arrived = w.MoveToward(to, cell == null ? 12 : 34, dt);
                w.St.Pose = Pose.Sweep;
                w.St.SweepPhase += dt * 12f;
                float moved = MathF.Abs(w.Pos.X - start.X);
                float k = dist > 0 ? Math.Clamp(moved / dist, 0, 1) : 1;
                var target = cell ?? new PointF(c0.X + dir * dist, c0.Y);
                h.CenterAt(new PointF(c0.X + (target.X - c0.X) * k + MathF.Sin(t * 18f) * 0.8f * w.S, c0.Y + (target.Y - c0.Y) * k));
                if (dust <= 0)
                {
                    dust = 0.1f;
                    w.BroomDust(2);
                    var g = h.Glyph;
                    w.Fx.SweepDust(dir > 0 ? g.Left : g.Right, g.Bottom, dir, w.S, 1);
                }
                if (!arrived) break;
                if (cell is PointF taken && !w.App.Loose.CellFree(taken, name))
                {
                    // quelqu'un s'est mis là entre-temps : elle file vers la case libre la plus proche
                    w.App.Loose.Drop(h, Worker.Center(h.Glyph).Y);
                    h = null;
                    w.Say("Oups, c'était pris.", 1.6f);
                    return true;
                }
                if (cell is PointF dest)
                {
                    h.CenterAt(dest);
                    h.Commit();
                    w.App.Moved(name, IconGrid.GlyphAt(dest, h.OrigGlyph.Width));
                    w.Stat("icônes poussées");
                    w.Say(w.PickLine(Worker.PushDone), 2f);
                    var g = h.Glyph;
                    w.Fx.Dust(dest.X, dest.Y + g.Height / 2, w.S);
                    h = null;
                    return true;
                }
                ph = 2; t = 0;
                w.Say(w.PickLine(Worker.PushStuck), 1.8f);
                break;
            }
            default: // icônes fixes : elle revient en place
                w.St.Pose = Pose.Stand;
                back = Art.Ease(t / 0.35f);
                h.Offset(dir * dist * (1 - back), 0);
                if (t < 0.6f) break;
                h.Restore();
                h = null;
                return true;
        }
        return false;
    }

    public override void End(Worker w)
    {
        // interrompu en pleine poussée : un petit mouvement revient, une vraie poussée est lâchée sur place
        if (h != null && h.Light) h.Restore();
        h = null;
    }
}
