namespace Ouvrier;

partial class Worker
{
    public float SinceFoot = 240f;
}

// ============================================================================
//  Match de foot : ils dégagent le milieu de l'écran à coups de pied, plantent
//  chacun deux icônes en poteaux, prennent une icône pour ballon… et jouent.
//  Tout est vrai : les icônes bougent sur le bureau (jamais l'une sur l'autre).
// ============================================================================
class Foot : Scene
{
    static readonly string[] Invite = { "Un petit foot ?", "On se fait un match ?", "Le chef est pas là… petit foot ?", "Allez, un match vite fait !" };
    static readonly string[] Accept = { "Chiche !", "Prépare-toi à perdre.", "Ok, mais c'est moi qui gagne.", "J'arrive, je mets mes crampons !" };
    static readonly string[] ClearLines = { "On dégage le terrain !", "Faut de la place, hop !", "Du balai, les icônes !" };
    static readonly string[] ClearKicks = { "Dégage !", "Hop !", "Pousse-toi !", "Touche !" };
    static readonly string[] PostLines = { "Voilà ma cage !", "Deux icônes, ça fait un but.", "Mes poteaux sont prêts !" };
    static readonly string[] BallLines = { "Et ça, ce sera le ballon.", "Le ballon officiel !", "Elle roule bien, celle-là ?" };
    static readonly string[] ShotLines = { "Frappe !", "Pleine lucarne !", "Tiens !", "Tir !" };
    static readonly string[] GoalLines = { "BUUUUT !", "GOOOAL !", "Dans la cage !", "Et c'est le but !", "Lucarne !" };
    static readonly string[] Conceded = { "Pfff…", "Il était hors-jeu !", "Y'avait main !", "Mon gardien dormait.", "La prochaine, tu vas voir…" };
    static readonly string[] Saved = { "Arrêté !", "Pas aujourd'hui !", "Le mur !", "Même pas peur !" };
    static readonly string[] PostHit = { "Poteau !", "Ohhh, le poteau !", "Sur le montant !" };
    static readonly string[] Win = { "Champion du monde !", "Et c'est qui le meilleur ?", "Trop facile !" };
    static readonly string[] Lose = { "Revanche demain.", "Le terrain était penché.", "J'avais pas mes crampons." };

    enum Ph { Intro, Clear, Posts, Ball, Kickoff, Play, Goal, Done }
    Ph ph;
    float phT, matchT;
    const int ToWin = 3;
    const float MaxTime = 80f;

    // terrain : centres des cases (repère des icônes)
    PointF mid;
    int half;
    float cx, cy, r;
    string screen;
    // au sol (le bas des icônes, là où ils ont les pieds) : lignes de but, de touche et ouverture des buts
    float x0, x1, yTop, yBot, mouthTop, mouthBot;
    float MidFloor => mid.Y + r;
    PointF Spot => new(mid.X, MidFloor);
    readonly PointF[] posts = new PointF[4];      // 0-1 : but de gauche (haut, bas) ; 2-3 : but de droite
    readonly string[] postIcon = new string[4];
    readonly bool[] postReady = new bool[4];
    bool postsOpen;
    readonly HashSet<string> reserved = new();
    readonly List<string> kicked = new();

    // ballon
    string ballName;
    IconHandle ball;
    float ballHalf;
    PointF bp, bv;          // point au sol et vitesse (px/s)
    float bz, bvz;          // hauteur d'un ballon piqué
    bool returning;
    PointF retFrom;
    float retT, saidT;
    int netSide;
    Worker lastTouch, kickoffBy;
    bool firstKickoff = true, kickoffTouch;

    Worker left, right;
    readonly Dictionary<Worker, int> score = new();
    readonly Dictionary<Worker, Player> pl = new();

    class Player { public float KickT = -1, Cool, Block, Dust; public bool Struck; }

    public Foot(App app, Worker a, Worker b) : base(app, a, b) { }

    static float Rf(float a, float b) => a + (float)R.NextDouble() * (b - a);
    int Att(Worker w) => w == left ? 1 : -1;
    float GoalX(int att) => att > 0 ? x1 : x0;

    // ------------------------------------------------------------------ le terrain
    record Field(PointF Mid, int Half, float CX, float CY, List<DesktopIcon> Inside);

    static bool InZone(PointF c, PointF mid, int half, float cx, float cy) =>
        MathF.Abs(c.X - mid.X) < (half + 0.5f) * cx && MathF.Abs(c.Y - mid.Y) < 1.5f * cy;

    bool InZone(PointF c) => InZone(c, mid, half, cx, cy);
    bool IsPost(PointF c) => posts.Any(p => MathF.Abs(c.X - p.X) < cx * 0.5f && MathF.Abs(c.Y - p.Y) < cy * 0.5f);

    /// <summary>
    /// Le terrain : trois rangées de cases sur 7 à 11 colonnes, au milieu de l'écran,
    /// décalé de quelques cases si ça évite de déplacer beaucoup d'icônes.
    /// </summary>
    static Field PlanField(App app, PointF near)
    {
        var grid = app.Grid;
        if (grid == null) return null;
        float S = app.Scale;
        var wa = Screen.FromPoint(Point.Round(near)).WorkingArea;
        int half = Math.Clamp((int)(wa.Width * 0.62f / grid.CX / 2), 3, 5);
        var c0 = grid.Snap(new PointF(wa.X + wa.Width / 2f, wa.Y + wa.Height * 0.52f));
        Field best = null;
        float bs = float.MaxValue;
        for (int di = -3; di <= 3; di++)
            for (int dj = -2; dj <= 2; dj++)
            {
                var m = grid.Cell(c0, di, dj);
                if (m.X - (half + 0.8f) * grid.CX < wa.Left || m.X + (half + 0.8f) * grid.CX > wa.Right) continue;
                if (m.Y - 1.5f * grid.CY - 80 * S < wa.Top || m.Y + 1.5f * grid.CY + 40 * S > wa.Bottom) continue;
                var inside = app.Icons.Where(i => InZone(Worker.Center(i.Glyph), m, half, grid.CX, grid.CY)).ToList();
                if (inside.Any(i => app.IconBusy(i.Name))) continue;
                float s = inside.Count * 2.5f + Math.Abs(di) + Math.Abs(dj) * 1.3f;
                if (s < bs) { bs = s; best = new Field(m, half, grid.CX, grid.CY, inside); }
            }
        return best != null && best.Inside.Count <= 18 ? best : null;
    }

    /// <summary>Pourquoi on ne peut pas jouer (null : on peut).</summary>
    public static string Why(Worker a, Worker b)
    {
        if (a == null || b == null) return "Un foot tout seul ? Bof…";
        var app = a.App;
        if (app.Cfg.Fixed) return "Les icônes sont fixées : pas de foot.";
        if (!IconMover.CanMove) return "Les icônes sont collées (organisation auto)…";
        if (app.Scenes.Any(s => (s is Foot || s is Duel || s is Juggle) && !s.Over)) return "On est déjà occupés !";
        var wa = Screen.FromPoint(Point.Round(a.Pos)).WorkingArea;
        if (wa.Width < 760 * a.S || wa.Height < 460 * a.S) return "L'écran est trop petit pour un terrain.";
        int n = app.Icons.Count(i => !app.IconBusy(i.Name) && wa.Contains(Point.Round(Worker.Center(i.Glyph))));
        if (n < 5) return "Pas assez d'icônes pour les buts et le ballon…";
        if (PlanField(app, a.Pos) == null) return "Trop d'icônes au milieu, pas la place pour un terrain.";
        return null;
    }

    public static bool Possible(Worker a, Worker b) => Why(a, b) == null;

    public override bool Uses(string icon) => reserved.Contains(icon) || icon == ballName;

    protected override void Begin()
    {
        A.SinceFoot = B.SinceFoot = 0;
        var f = PlanField(App, A.Pos);
        if (f == null) { App.Trace("foot: pas de terrain"); Finish(); return; }
        mid = f.Mid; half = f.Half; cx = f.CX; cy = f.CY;
        screen = Screen.FromPoint(Point.Round(mid)).DeviceName;
        var hs = App.Icons.Select(i => i.Glyph.Height).OrderBy(h => h).ToList();
        r = hs.Count > 0 ? hs[hs.Count / 2] / 2 : 24 * S;
        x0 = mid.X - half * cx; x1 = mid.X + half * cx;
        yTop = mid.Y - 1.35f * cy + r; yBot = mid.Y + 1.35f * cy + r;
        posts[0] = new(x0, mid.Y - cy); posts[1] = new(x0, mid.Y + cy);
        posts[2] = new(x1, mid.Y - cy); posts[3] = new(x1, mid.Y + cy);
        mouthTop = posts[0].Y + r * 1.8f; mouthBot = posts[1].Y + r * 0.2f;
        left = A.Pos.X <= B.Pos.X ? A : B;
        right = Other(left);
        score[A] = score[B] = 0;
        pl[A] = new(); pl[B] = new();
        // personne ne pose d'icône sur le terrain pendant le match (les cases des poteaux s'ouvrent au bon moment)
        IconGrid.Blocked = c => InZone(c) && !(postsOpen && IsPost(c));
        App.Trace($"foot start {A.Name} vs {B.Name} : terrain {mid} demi={half} case={cx:0}x{cy:0} r={r:0} icônes dedans={f.Inside.Count}");
        App.Trace($"foot buts x0={x0:0} x1={x1:0} ouverture {mouthTop:0}..{mouthBot:0} touches {yTop:0}..{yBot:0}");

        Do(A, new ActionStep(w => w.Say(Pick(Invite), 2.2f)), new FaceStep(B, 1.6f));
        Do(B, new IdleStep(0.9f), new SurpriseStep(0.5f), new ActionStep(w => w.Say(Pick(Accept), 2.2f)), new FaceStep(A, 1.0f));
        foreach (var w in new[] { left, right })
        {
            var ww = w;
            Do(w, new WalkStep(() => Home(ww), 130, run: true));
        }
    }

    PointF Home(Worker w) => new(mid.X - Att(w) * MathF.Min(2 * cx, half * cx * 0.5f), MidFloor + 2 * S);

    bool SameScreen(DesktopIcon i) => Screen.FromPoint(Point.Round(Worker.Center(i.Glyph))).DeviceName == screen;
    bool Near(PointF a, PointF b) => MathF.Abs(a.X - b.X) < cx * 0.5f && MathF.Abs(a.Y - b.Y) < cy * 0.5f;

    // ------------------------------------------------------------------ préparation
    /// <summary>Qui sert de poteau, qui sert de ballon, et qui dégage du terrain.</summary>
    void Assign()
    {
        var used = new HashSet<string>();
        bool Free(DesktopIcon i) => !used.Contains(i.Name) && !App.IconBusy(i.Name) && SameScreen(i);
        // une icône déjà à la place d'un poteau y reste
        for (int k = 0; k < 4; k++)
        {
            var at = App.Icons.FirstOrDefault(i => Free(i) && Near(Worker.Center(i.Glyph), posts[k]));
            if (at != null) { postIcon[k] = at.Name; postReady[k] = true; used.Add(at.Name); }
        }
        var zone = App.Icons.Where(i => InZone(Worker.Center(i.Glyph))).ToList();
        var ballIc = zone.Where(Free).OrderBy(i => Worker.Dist(Worker.Center(i.Glyph), mid)).FirstOrDefault()
                     ?? App.Icons.Where(i => Free(i) && A.CarryOk(i.Glyph)).OrderBy(i => Worker.Dist(Worker.Center(i.Glyph), mid)).FirstOrDefault();
        ballName = ballIc?.Name;
        if (ballName != null) used.Add(ballName);
        for (int k = 0; k < 4; k++)
        {
            if (postIcon[k] != null) continue;
            var pk = posts[k];
            var pick = zone.Where(Free).OrderBy(i => Worker.Dist(Worker.Center(i.Glyph), pk)).FirstOrDefault()
                       ?? App.Icons.Where(i => Free(i) && A.CarryOk(i.Glyph) && Worker.Dist(Worker.Center(i.Glyph), pk) < 1100 * S)
                                   .OrderBy(i => Worker.Dist(Worker.Center(i.Glyph), pk)).FirstOrDefault();
            if (pick != null) { postIcon[k] = pick.Name; used.Add(pick.Name); }
        }
        foreach (var n in used) reserved.Add(n);
        App.Trace($"foot ballon={ballName} poteaux={string.Join(" | ", postIcon.Select((n, k) => $"{n}{(postReady[k] ? "(déjà là)" : "")}"))}");

        // le reste du terrain : dégagé à coups de pied, chacun de son côté, vers son propre but
        var rest = zone.Where(i => !used.Contains(i.Name) && !App.IconBusy(i.Name)).ToList();
        foreach (var i in rest) reserved.Add(i.Name);
        App.Trace($"foot à dégager : {rest.Count}");
        foreach (var w in new[] { left, right })
        {
            int side = w == left ? -1 : 1;
            var mine = rest.Where(i => (Worker.Center(i.Glyph).X < mid.X) == (w == left)).ToList();
            if (mine.Count == 0) continue;
            if (w == A || rest.Count(i => (Worker.Center(i.Glyph).X < mid.X) == (Other(w) == left)) == 0) Do(w, new ActionStep(x => x.Say(Pick(ClearLines), 2f)));
            var pos = Home(w);
            while (mine.Count > 0)
            {
                var p0 = pos;
                var nx = mine.OrderBy(i => Worker.Dist(p0, w.KickPoint(i.Glyph, side))).First();
                mine.Remove(nx);
                pos = w.KickPoint(nx.Glyph, side);
                string n = nx.Name;
                var ww = w;
                Do(w, new WalkStep(() => App.GlyphOf(n) is RectangleF g ? ww.KickPoint(g, side) : null, 125, run: true),
                      new ClearKickStep(n, side, this));
            }
        }
    }

    /// <summary>Coup de pied pour dégager le terrain : l'icône vole, puis file vers une case libre hors du terrain.</summary>
    internal void ClearKick(Worker w, string name, int side)
    {
        var h = IconHandle.Grab(App.IconOf(name));
        reserved.Remove(name);
        if (h == null) return;
        var c = Worker.Center(h.Glyph);
        var v = new PointF(side * Rf(480, 680) * S, -Rf(360, 500) * S);
        App.Loose.Throw(h, c, v, c.Y, n => App.Trace($"foot dégagée {n} -> {App.GlyphOf(n)}"));
        kicked.Add(name);
        var foot = w.ToWorld(new PointF(22, -10));
        w.Fx.Twinkles(foot.X, foot.Y, 8 * S, 4, S);
        w.Stat("coups de pied");
        if (R.NextDouble() < 0.3) w.Say(Pick(ClearKicks), 1.2f);
    }

    void PlanPosts()
    {
        postsOpen = true;
        foreach (var w in new[] { left, right })
        {
            int k0 = w == left ? 0 : 2;
            bool any = false;
            for (int k = k0; k < k0 + 2; k++)
            {
                if (postReady[k] || postIcon[k] == null) continue;
                string n = postIcon[k];
                var cell = posts[k];
                float gw = App.GlyphOf(n)?.Width ?? 2 * r;
                var ctx = new CarryCtx { Target = cell };
                var ww = w;
                any = true;
                Do(w, new WalkStep(() => App.GlyphOf(n) is RectangleF g ? ww.CarryPoint(g) : null, 125, run: true),
                      new ActionStep(_ => ctx.Icon = App.IconOf(n)),
                      new CarryStep(ctx, CarryStep.Mode.Lift, null, 0.35f),
                      new CarryStep(ctx, CarryStep.Mode.Walk, w.CarryPoint(IconGrid.GlyphAt(cell, gw)), 0, 100),
                      new CarryStep(ctx, CarryStep.Mode.Place, null, 0.4f));
            }
            if (any) Do(w, new ActionStep(x => x.Say(Pick(PostLines), 1.8f)));
        }
    }

    void PlanBall()
    {
        string n = ballName;
        var ctx = new CarryCtx();
        float gw = App.GlyphOf(n)?.Width ?? 2 * r;
        var carrier = A;
        Do(carrier, new WalkStep(() => App.GlyphOf(n) is RectangleF g ? carrier.CarryPoint(g) : null, 125, run: true),
                    new ActionStep(w => { ctx.Icon = App.IconOf(n); w.Say(Pick(BallLines), 1.8f); }),
                    new CarryStep(ctx, CarryStep.Mode.Lift, null, 0.35f),
                    new CarryStep(ctx, CarryStep.Mode.Walk, carrier.CarryPoint(IconGrid.GlyphAt(mid, gw)), 0, 100),
                    new BallDownStep(ctx, this, mid));
        Do(Other(carrier), new FaceStep(carrier, 0.6f));
    }

    internal void TakeBall(IconHandle h)
    {
        ball = h;
        h.Owner = this;
        h.Light = false;
        ballHalf = h.OrigGlyph.Height / 2;
        bp = Spot; bv = PointF.Empty; bz = bvz = 0;
        App.Trace($"foot ballon posé au centre {Worker.Center(h.Glyph)}");
    }

    void Kickoff(Worker kicker)
    {
        ph = Ph.Kickoff;
        phT = 0;
        kickoffBy = kicker;
        retFrom = bp; retT = 0;
        returning = Worker.Dist(bp, Spot) > 2 * S || bz > 0;
        bv = PointF.Empty; bvz = 0;
        foreach (var q in pl.Values) { q.KickT = -1; q.Cool = 0; }
        foreach (var w in new[] { A, B })
        {
            var ww = w;
            Do(w, new WalkStep(() => KickoffSpot(ww), 125, run: true), new IdleStep(0.3f), new ActionStep(x => x.Facing = Att(x)));
        }
    }

    PointF KickoffSpot(Worker w) => w == kickoffBy
        ? new PointF(mid.X - Att(w) * (r + 13 * S), MidFloor + 2 * S)
        : new PointF(mid.X - Att(w) * MathF.Min(2 * cx, half * cx * 0.5f), MidFloor + 2 * S);

    // ------------------------------------------------------------------ déroulé
    protected override void Update(float dt)
    {
        phT += dt;
        BallTick(dt);
        switch (ph)
        {
            case Ph.Intro:
                if (!BothIdle) break;
                Assign();
                if (ballName == null)
                {
                    App.Trace("foot: pas de ballon");
                    Do(A, new ActionStep(w => w.Say("Pas de ballon… tant pis.", 2f)), new IdleStep(1f));
                    ph = Ph.Done;
                    break;
                }
                ph = Ph.Clear; phT = 0;
                break;

            case Ph.Clear:
                // on attend que les icônes dégagées soient posées hors du terrain
                if (!BothIdle || phT < 0.5f || phT < 8 && kicked.Any(n => IconMover.Live.Any(h => h.Name == n))) break;
                App.Trace($"foot terrain dégagé ({kicked.Count} icônes) en {phT:0.0} s");
                PlanPosts();
                ph = Ph.Posts; phT = 0;
                break;

            case Ph.Posts:
                if (!BothIdle) break;
                for (int k = 0; k < 4; k++)
                    App.Trace($"foot poteau {k} : {postIcon[k]} à {(postIcon[k] != null ? App.GlyphOf(postIcon[k]) is RectangleF g ? Worker.Center(g).ToString() : "?" : "-")} (case {posts[k]})");
                PlanBall();
                ph = Ph.Ball; phT = 0;
                break;

            case Ph.Ball:
                if (!BothIdle) break;
                if (ball == null) { App.Trace("foot: ballon perdu"); Do(A, new ActionStep(w => w.Say("Il est où, le ballon ?", 2f)), new IdleStep(1f)); ph = Ph.Done; break; }
                Kickoff(R.NextDouble() < 0.5 ? A : B);
                break;

            case Ph.Kickoff:
                if (!BothIdle || returning) break;
                if (firstKickoff) { firstKickoff = false; kickoffBy.Say("Coup d'envoi !", 1.4f); }
                ph = Ph.Play; phT = 0;
                kickoffTouch = true;
                Do(A, new PlayStep(this));
                Do(B, new PlayStep(this));
                break;

            case Ph.Play:
                matchT += dt;
                if (matchT > MaxTime && bz <= 0) EndMatch(timeUp: true);
                break;

            case Ph.Goal:
                if (phT < 1.2f || !BothIdle) break;
                var scorer = netSide < 0 ? right : left;
                if (score[scorer] >= ToWin) EndMatch(timeUp: false);
                else Kickoff(Other(scorer));
                break;

            default:
                if (BothIdle) { App.Trace("foot finished"); Finish(); }
                break;
        }
    }

    void Goal(int side)
    {
        ph = Ph.Goal; phT = 0;
        netSide = side;
        var scorer = side < 0 ? right : left;
        var other = Other(scorer);
        score[scorer]++;
        scorer.Stat("buts marqués");
        int mine = score[scorer], theirs = score[other];
        App.Trace($"foot BUT de {scorer.Name} : {left.Name} {score[left]} - {score[right]} {right.Name} (à {matchT:0.0} s)");
        var c = new PointF(bp.X, bp.Y - ballHalf - bz);
        scorer.Fx.Twinkles(c.X, c.Y, 18 * S, 10, S);
        string tally = mine > theirs ? $"{mine} à {theirs} !" : mine == theirs ? $"{mine} partout !" : $"{mine} à {theirs}, je reviens !";
        Do(scorer, new ActionStep(w => w.Say(Pick(GoalLines), 1.6f)), new ThumbsStep(1.7f, hop: true),
                   new ActionStep(w => w.Say(tally, 1.5f)), new IdleStep(0.5f));
        Do(other, new IdleStep(0.8f), new ActionStep(w => w.Say(Pick(Conceded), 1.8f)), new IdleStep(1.6f));
    }

    void EndMatch(bool timeUp)
    {
        ph = Ph.Done; phT = 0;
        int sl = score[left], sr = score[right];
        App.Trace($"foot fin ({(timeUp ? "temps écoulé" : "3 buts")}) : {left.Name} {sl} - {sr} {right.Name}, {matchT:0} s de jeu");
        ReleaseBall();
        var wn = sl > sr ? left : sr > sl ? right : null;
        if (timeUp) Do(A, new ActionStep(w => w.Say("Coup de sifflet final !", 1.6f)), new IdleStep(1.2f));
        if (wn == null)
        {
            Do(A, new ActionStep(w => w.Say($"{sl} partout… match nul !", 2f)), new IdleStep(1.2f));
            Do(B, new IdleStep(1.6f), new ActionStep(w => w.Say("On remet ça demain.", 1.8f)), new IdleStep(0.8f));
        }
        else
        {
            var lo = Other(wn);
            wn.Stat("matchs gagnés");
            Do(wn, new ActionStep(w => w.Say(Pick(Win), 2f)), new ThumbsStep(2f, hop: true));
            Do(lo, new IdleStep(0.9f), new ActionStep(w => w.Say(Pick(Lose), 2f)), new IdleStep(1.2f));
        }
        Do(R.NextDouble() < 0.5 ? A : B, new ActionStep(w => w.Say("On laisse les buts pour la revanche.", 2.2f)), new IdleStep(1f));
    }

    /// <summary>Fin du match : le terrain se rouvre, le ballon file vers une case libre.</summary>
    void ReleaseBall()
    {
        IconGrid.Blocked = null;
        if (ball == null) return;
        var h = ball;
        ball = null;
        var c = Worker.Center(h.Glyph);
        if (App.Cfg.Fixed) h.Restore();
        else App.Loose.Throw(h, c, PointF.Empty, c.Y, n => App.Trace($"foot ballon rangé : {n} -> {App.GlyphOf(n)}"));
    }

    // ------------------------------------------------------------------ les joueurs
    bool Reach(Worker w, int att, float tol) =>
        MathF.Abs(bp.X - (w.Pos.X + att * (r + 12 * S))) < (10 * S + r * 0.5f) * tol &&
        MathF.Abs(bp.Y - w.Pos.Y) < 16 * S * tol && bz < 22 * S && (bp.X - w.Pos.X) * att > 0;

    PointF InField(PointF p) => new(Math.Clamp(p.X, x0, x1), Math.Clamp(p.Y, yTop, yBot));

    /// <summary>Un joueur pendant le jeu : il court au ballon (ou garde son but) et shoote. Fini quand le jeu s'arrête.</summary>
    internal bool Drive(Worker w, float dt)
    {
        if (ph != Ph.Play) return true;
        var p = pl[w];
        int att = Att(w);
        p.Cool -= dt;
        if (p.KickT >= 0)
        {
            p.KickT += dt;
            float t = p.KickT;
            w.Facing = att;
            w.St.Pose = Pose.Kick;
            w.St.KickPhase = t < 0.16f ? -Art.Ease(t / 0.16f) : t < 0.22f ? -1 + 2 * (t - 0.16f) / 0.06f : 1 - Art.Ease((t - 0.26f) / 0.2f);
            if (!p.Struck && t >= 0.2f) { p.Struck = true; Strike(w, p, att); }
            if (t >= 0.46f) { p.KickT = -1; w.St.KickPhase = 0; }
            return false;
        }
        if (p.Cool <= 0 && Reach(w, att, 1f)) { p.KickT = 0; p.Struck = false; w.Facing = att; return false; }

        var o = Other(w);
        var pred = InField(new PointF(bp.X + bv.X * 0.25f, bp.Y + bv.Y * 0.25f));
        var appr = new PointF(pred.X - att * (r + 12 * S), pred.Y + 2 * S);
        var oappr = new PointF(pred.X + att * (r + 12 * S), pred.Y + 2 * S);
        bool ownHalf = (bp.X - mid.X) * att < 0;
        bool chase = ownHalf || Worker.Dist(w.Pos, appr) <= Worker.Dist(o.Pos, oappr) * 1.3f;
        PointF target;
        float speed;
        bool danger = bv.X * att < -300 * S && (w.Pos.X - bp.X) * att < -r && bz < 26 * S;
        if (danger)
        {
            // le ballon file vers son but : il se jette sur la trajectoire
            float y = bp.Y + bv.Y * (w.Pos.X - bp.X) / bv.X;
            target = new PointF(w.Pos.X, Math.Clamp(y, yTop, yBot));
            speed = 200;
        }
        else if (chase)
        {
            speed = 165;
            if ((w.Pos.X - bp.X) * att > -r * 0.6f)
            {
                // du mauvais côté du ballon : il le contourne
                float side = w.Pos.Y < bp.Y ? -1 : 1;
                target = new PointF(bp.X - att * (r + 18 * S), bp.Y + side * (r + 24 * S));
            }
            else target = appr;
        }
        else
        {
            // il garde son but : entre le ballon et sa cage
            speed = 115;
            float gx = GoalX(-att);
            target = new PointF(gx + (bp.X - gx) * 0.25f, MidFloor + (bp.Y - MidFloor) * 0.45f);
            target.X = att > 0 ? MathF.Max(target.X, x0 + r + 10 * S) : MathF.Min(target.X, x1 - r - 10 * S);

        }
        var wa = Screen.FromPoint(Point.Round(mid)).WorkingArea;
        target = new PointF(Math.Clamp(target.X, wa.Left + 20 * S, wa.Right - 20 * S), Math.Clamp(target.Y, wa.Top + 90 * S, wa.Bottom - 2));
        if (Worker.Dist(w.Pos, target) > 3 * S)
        {
            w.MoveToward(target, speed, dt);
            if (speed > 140) { p.Dust -= dt; if (p.Dust <= 0) { p.Dust = 0.12f; w.FeetDust(); } }
            if (Worker.Dist(w.Pos, bp) < r + 40 * S) w.Facing = att;
        }
        else
        {
            w.St.Pose = Pose.Stand;
            w.Facing = MathF.Abs(bp.X - w.Pos.X) > 6 * S ? (bp.X > w.Pos.X ? 1 : -1) : att;
        }
        return false;
    }

    /// <summary>Le pied touche le ballon : petite passe vers l'avant, ou vraie frappe près du but.</summary>
    void Strike(Worker w, Player p, int att)
    {
        if (!Reach(w, att, 1.8f)) return; // le ballon est parti entre-temps : dans le vent
        p.Cool = 0.35f;
        p.Block = 0.3f;
        lastTouch = w;
        float gx = GoalX(att);
        bool kickoff = kickoffTouch;
        kickoffTouch = false;
        var o = Other(w);
        float far = MathF.Abs(gx - bp.X) / (x1 - x0);
        bool shot = !kickoff && (far < 0.45f || far < 0.8f && R.NextDouble() < 0.2);
        var aim = shot ? new PointF(gx + att * r, MidFloor + Rf(-0.6f, 0.6f) * (mouthBot - mouthTop) / 2)
                       : new PointF(gx, MidFloor + Rf(-1f, 1f) * (yBot - yTop) * 0.25f);
        // angle compté depuis « droit devant », sans jamais tirer en arrière ni à la verticale
        float a = MathF.Atan2(aim.Y - bp.Y, (aim.X - bp.X) * att) + Rf(-1, 1) * (shot ? 0.12f : 0.2f);
        float ahead = (o.Pos.X - bp.X) * att;
        bool inTheWay = ahead > 0 && ahead < 230 * S && MathF.Abs(o.Pos.Y - bp.Y) < 80 * S;
        // l'autre est collé devant : le plus souvent, il dribble au lieu de lui tirer dans les jambes
        if (shot && inTheWay && far > 0.2f && R.NextDouble() < 0.7) shot = false;
        if (!shot && inTheWay)
        {
            // l'autre est devant : il le contourne (côté où il y a de la place)
            float dir = o.Pos.Y > bp.Y ? -1 : 1;
            if (bp.Y + dir * 60 * S < yTop || bp.Y + dir * 60 * S > yBot) dir = -dir;
            a = dir * Rf(0.55f, 0.85f);
        }
        a = Math.Clamp(a, -1.15f, 1.15f);
        float spd = (shot ? Rf(560 + 300 * (1 - far), 700 + 300 * (1 - far)) : kickoff ? Rf(160, 220) : Rf(190, 250)) * S;
        bv = new PointF(att * MathF.Cos(a) * spd, MathF.Sin(a) * spd);
        if (shot && R.NextDouble() < 0.25) bvz = Rf(220, 320) * S;
        var c = new PointF(bp.X, bp.Y - r);
        w.Fx.Twinkles(c.X, c.Y, 6 * S, shot ? 5 : 2, S);
        if (shot && R.NextDouble() < 0.35) w.Say(Pick(ShotLines), 1.1f);
        App.Trace($"foot {w.Name} {(shot ? "tire" : "pousse")} depuis {bp} v={bv.X:0},{bv.Y:0}{(bvz > 0 ? " piqué" : "")} ({o.Name} en {o.Pos.X:0},{o.Pos.Y:0})");
    }

    // ------------------------------------------------------------------ le ballon
    void BallTick(float dt)
    {
        if (ball == null) return;
        if (returning)
        {
            // il revient au rond central en sautillant
            retT += dt / 0.8f;
            float k = Math.Clamp(retT, 0, 1);
            float e = 1 - (1 - k) * (1 - k);
            float hop = MathF.Abs(MathF.Sin(k * 3 * MathF.PI)) * 14 * S * (1 - 0.6f * k);
            bp = new PointF(retFrom.X + (Spot.X - retFrom.X) * e, retFrom.Y + (Spot.Y - retFrom.Y) * e);
            bz = hop;
            if (k >= 1) { returning = false; bp = Spot; bz = 0; }
        }
        else if (ph is Ph.Play or Ph.Goal)
        {
            saidT -= dt;
            foreach (var q in pl.Values) q.Block -= dt;
            for (int i = 0; i < 3 && ball != null; i++) Physics(dt / 3);
        }
        ball?.CenterAt(new PointF(bp.X, bp.Y - ballHalf - bz));
    }

    void Physics(float dt)
    {
        bp = new PointF(bp.X + bv.X * dt, bp.Y + bv.Y * dt);
        float f = MathF.Exp(-(bz > 0 ? 0.4f : 1.15f) * dt);
        bv = new PointF(bv.X * f, bv.Y * f);
        if (bz > 0 || bvz != 0)
        {
            bvz -= 1900 * S * dt;
            bz += bvz * dt;
            if (bz <= 0)
            {
                bz = 0;
                if (bvz < -90 * S) { bvz = -bvz * 0.4f; App.Nearest(bp).Fx.Dust(bp.X, bp.Y, S); }
                else bvz = 0;
            }
        }
        if (bv.X * bv.X + bv.Y * bv.Y < 64 * S * S) bv = PointF.Empty;

        if (ph == Ph.Goal)
        {
            // dans les filets
            float back = netSide < 0 ? x0 - 1.1f * r : x1 + 1.1f * r;
            if ((bp.X - back) * netSide > 0) { bp.X = back; bv = new PointF(0, bv.Y * 0.3f); }
            bp.Y = Math.Clamp(bp.Y, mouthTop, mouthBot);
            return;
        }

        // lignes de touche
        if (bp.Y < yTop) { bp.Y = yTop; bv.Y = MathF.Abs(bv.Y) * 0.6f; }
        if (bp.Y > yBot) { bp.Y = yBot; bv.Y = -MathF.Abs(bv.Y) * 0.6f; }

        // poteaux
        for (int k = 0; k < 4; k++)
        {
            var pp = new PointF(posts[k].X, posts[k].Y + r);
            float dx = bp.X - pp.X, dy = bp.Y - pp.Y, d = MathF.Sqrt(dx * dx + dy * dy), rr = r * 1.05f;
            if (d >= rr || d < 0.01f) continue;
            float nx = dx / d, ny = dy / d;
            bp = new PointF(pp.X + nx * rr, pp.Y + ny * rr);
            float vn = bv.X * nx + bv.Y * ny;
            if (vn >= 0) continue;
            bv = new PointF(bv.X - 1.7f * vn * nx, bv.Y - 1.7f * vn * ny);
            if (-vn > 250 * S)
            {
                App.Nearest(pp).Fx.Twinkles(pp.X, pp.Y - r, 10 * S, 5, S);
                App.Trace($"foot poteau ! ({lastTouch?.Name})");
                if (saidT <= 0 && lastTouch != null) { saidT = 1.5f; lastTouch.Say(Pick(PostHit), 1.4f); }
            }
        }

        // lignes de but : entre les poteaux c'est but, ailleurs ça rebondit
        foreach (int side in new[] { -1, 1 })
        {
            float gx = side < 0 ? x0 : x1;
            if ((bp.X - gx) * side <= 0) continue;
            if (bp.Y > mouthTop && bp.Y < mouthBot) { Goal(side); return; }
            bp.X = gx;
            bv.X = -side * MathF.Abs(bv.X) * 0.6f;
        }

        // le ballon rebondit sur les jambes (et le gardien arrête parfois une frappe)
        if (bz > 26 * S) return;
        foreach (var w in new[] { A, B })
        {
            var q = pl[w];
            if (q.Block > 0 || w.IsRagdoll) continue;
            float dx = bp.X - w.Pos.X, dy = bp.Y - w.Pos.Y, d = MathF.Sqrt(dx * dx + dy * dy), rr = r * 0.8f + 8 * S;
            if (d >= rr) continue;
            float nx = d > 0.01f ? dx / d : -Att(w), ny = d > 0.01f ? dy / d : 0;
            float vn = bv.X * nx + bv.Y * ny;
            if (vn >= 0) { bp = new PointF(w.Pos.X + nx * rr, w.Pos.Y + ny * rr); continue; }
            float sp = MathF.Sqrt(bv.X * bv.X + bv.Y * bv.Y);
            bool keeper = MathF.Abs(w.Pos.X - GoalX(-Att(w))) < (x1 - x0) * 0.3f;
            if (sp > 450 * S && R.NextDouble() < (keeper ? 0.45 : 0.5))
            {
                // trop rapide pour lui : le ballon passe entre ses jambes
                q.Block = 0.5f;
                App.Trace($"foot petit pont sur {w.Name}");
                if (saidT <= 0 && lastTouch != null && lastTouch != w) { saidT = 1.5f; lastTouch.Say(keeper ? "Entre les jambes !" : "Petit pont !", 1.3f); }
                continue;
            }
            bp = new PointF(w.Pos.X + nx * rr, w.Pos.Y + ny * rr);
            bv = new PointF(bv.X - 1.5f * vn * nx, bv.Y - 1.5f * vn * ny);
            q.Block = 0.25f;
            if (sp > 200 * S) App.Trace($"foot contre {w.Name} en {w.Pos.X:0},{w.Pos.Y:0} (ballon {sp / S:0} px/s)");
            if (sp > 450 * S && keeper && saidT <= 0)
            {
                saidT = 1.5f;
                App.Trace($"foot arrêt de {w.Name}");
                w.Say(Pick(Saved), 1.4f);
            }
        }
    }

    protected override void Cleanup(bool aborted)
    {
        App.Trace($"foot cleanup aborted={aborted}");
        ReleaseBall();
        reserved.Clear();
        if (aborted)
            foreach (var w in new[] { A, B })
                if (!w.IsRagdoll && !w.MouseGrabbing) w.Say("Hé ! On jouait, là !", 2f);
    }
}

/// <summary>Le match en cours : c'est la scène qui le fait courir et shooter.</summary>
class PlayStep(Foot f) : Step
{
    public override bool Update(Worker w, float dt) => f.Drive(w, dt);
    public override void End(Worker w) { w.St.KickPhase = 0; }
}

/// <summary>Coup de pied pour dégager une icône du terrain.</summary>
class ClearKickStep(string name, int side, Foot f) : Step
{
    float t;
    bool hit;
    public override bool Update(Worker w, float dt)
    {
        t += dt;
        w.Facing = side;
        w.St.Pose = Pose.Kick;
        w.St.KickPhase = t < 0.3f ? -Art.Ease(t / 0.3f) : t < 0.38f ? -1 + 2 * (t - 0.3f) / 0.08f : 1 - Art.Ease((t - 0.5f) / 0.3f);
        if (!hit && t >= 0.36f) { hit = true; f.ClearKick(w, name, side); }
        return t >= 0.8f;
    }
    public override void End(Worker w) { w.St.KickPhase = 0; }
}

/// <summary>Pose le ballon au rond central et le confie au match.</summary>
class BallDownStep(CarryCtx ctx, Foot f, PointF to) : Step
{
    float t;
    public override bool Update(Worker w, float dt)
    {
        if (ctx.H == null) { w.St.ArmsUp = false; return true; }
        t += dt;
        w.St.Pose = Pose.Stand;
        w.St.ArmsUp = t < 0.25f;
        float k = Art.Ease(t / 0.4f);
        var c = w.CarriedIconCenter(ctx.H.OrigGlyph.Height);
        ctx.H.CenterAt(new PointF(c.X + (to.X - c.X) * k, c.Y + (to.Y - c.Y) * k));
        if (t < 0.4f) return false;
        f.TakeBall(ctx.H);
        ctx.H = null;
        w.St.ArmsUp = false;
        return true;
    }
    public override void End(Worker w) { w.St.ArmsUp = false; }
}
