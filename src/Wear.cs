using System.Drawing.Drawing2D;

namespace Ouvrier;

enum WearKind { Dust, Web, Crack, Leak, Stain }

/// <summary>Un travail que le marteau, le chiffon ou le balai fait avancer (chantier d'installation ou dégât).</summary>
interface IWork
{
    bool Active { get; }
    float Progress { get; set; }
    float BuildTime { get; }
    void Bump();
}

class Drip { public float Y, V, Grow; public bool Falling; }

/// <summary>
/// Dessin d'un dégât, sans fenêtre (sert aussi à la planche --preview).
/// <c>G</c> = image de l'icône abîmée (écran), <c>spot</c> = centre d'une tache au sol.
/// </summary>
class DamageLook
{
    public readonly WearKind Kind;
    public readonly int Variant;          // tache : 0 café, 1 huile, 2 peinture
    public float Severity = 0.25f;        // 0..1, grandit avec le temps
    public float Progress;                // réparation 0..1 (fuite : 0..0,5 colmatage, 0,5..1 serpillière)
    public float Puddle = 0.12f, Time, Alpha = 1f, Bandage;
    public readonly float SourceX;        // fuite : position du trou sur la largeur de l'icône
    public readonly List<Drip> Drips = new();
    public readonly List<float> Ripples = new();

    readonly List<PointF[]> cracks = new();
    readonly (float X, float Y, float R)[] specks;
    readonly float[] blob;
    readonly bool webRight;
    readonly Color paint;

    static readonly Color[] Paints =
    {
        Color.FromArgb(230, 60, 120), Color.FromArgb(60, 170, 90), Color.FromArgb(60, 110, 230), Color.FromArgb(250, 180, 30),
    };
    static readonly Color Water = Color.FromArgb(90, 160, 235);

    public DamageLook(WearKind kind, int seed, int variant = -1)
    {
        Kind = kind;
        var r = new Random(seed);
        float F() => (float)r.NextDouble();
        Variant = variant >= 0 ? variant : r.Next(3);
        SourceX = 0.25f + F() * 0.5f;
        webRight = r.Next(2) == 0;
        paint = Paints[r.Next(Paints.Length)];
        specks = Enumerable.Range(0, 22).Select(_ => (F(), F(), 0.6f + F())).ToArray();
        blob = Enumerable.Range(0, 14).Select(_ => 0.78f + F() * 0.36f).ToArray();

        // fissure : un tronc qui part du haut de l'icône, puis deux branches
        var p = new PointF(0.2f + F() * 0.6f, 0f);
        float ang = MathF.PI / 2 + (F() - 0.5f) * 0.9f;
        var trunk = new List<PointF> { p };
        for (int i = 0; i < 7; i++)
        {
            ang = Math.Clamp(ang + (F() - 0.5f) * 1.2f, 0.35f, MathF.PI - 0.35f);
            p = new PointF(Math.Clamp(p.X + MathF.Cos(ang) * 0.14f, 0.04f, 0.96f), Math.Clamp(p.Y + MathF.Sin(ang) * 0.14f, 0f, 0.96f));
            trunk.Add(p);
        }
        cracks.Add(trunk.ToArray());
        for (int b = 0; b < 2; b++)
        {
            int k = 2 + b * 2;
            var q = trunk[k];
            float a2 = MathF.Atan2(trunk[k].Y - trunk[k - 1].Y, trunk[k].X - trunk[k - 1].X) + (b == 0 ? -1 : 1) * (0.7f + F() * 0.5f);
            var br = new List<PointF> { q };
            for (int i = 0; i < 3; i++)
            {
                a2 += (F() - 0.5f) * 0.9f;
                q = new PointF(Math.Clamp(q.X + MathF.Cos(a2) * 0.12f, 0.03f, 0.97f), Math.Clamp(q.Y + MathF.Sin(a2) * 0.12f, 0.03f, 0.97f));
                br.Add(q);
            }
            cracks.Add(br.ToArray());
        }
    }

    float V => Severity * (1 - Progress) * Alpha;
    static Color A(Color c, float a) => Art.A(c, Math.Clamp(a, 0, 1));
    public float MopDone => Math.Clamp((Progress - 0.5f) * 2, 0, 1);

    public static float FloorY(RectangleF g) => g.Bottom + g.Height * 0.85f;

    public void Paint(Graphics g, RectangleF G, PointF spot, float S)
    {
        switch (Kind)
        {
            case WearKind.Dust: PaintDust(g, G, S); break;
            case WearKind.Web: PaintWeb(g, G, S); break;
            case WearKind.Crack: PaintCrack(g, G, S); break;
            case WearKind.Leak: PaintLeak(g, G, S); break;
            default: PaintStain(g, spot, S); break;
        }
    }

    // ---------------- poussière ----------------
    void PaintDust(Graphics g, RectangleF G, float S)
    {
        float v = V;
        if (v <= 0.01f) return;
        using (var path = Art.RoundRect(G.X, G.Y, G.Width, G.Height, 5 * S))
        using (var b = new SolidBrush(A(Color.FromArgb(150, 138, 112), 0.5f * v))) g.FillPath(b, path);
        // la couche accumulée sur le dessus
        using (var b = new SolidBrush(A(Color.FromArgb(178, 168, 146), v)))
            for (int i = 0; i < 9; i++)
            {
                float x = G.X + G.Width * (i + 0.5f) / 9, r = (1.3f + specks[i].R * 1.4f) * S * (0.5f + v);
                g.FillEllipse(b, x - r, G.Y - r * 0.6f, r * 2, r * 1.3f);
            }
        using (var b = new SolidBrush(A(Color.FromArgb(95, 85, 70), 0.85f * v)))
            foreach (var (x, y, r) in specks)
            {
                float rr = r * 1.1f * S;
                g.FillEllipse(b, G.X + x * G.Width - rr / 2, G.Y + y * G.Height - rr / 2, rr, rr);
            }
        if (v > 0.55f) // mouton de poussière
        {
            float k = (v - 0.55f) / 0.45f, r = (3 + 3 * k) * S;
            var c = new PointF(G.Right - r * 0.6f, G.Bottom - r * 0.5f);
            using var b = new SolidBrush(A(Color.FromArgb(160, 152, 140), 0.9f * k));
            g.FillEllipse(b, c.X - r, c.Y - r * 0.8f, r * 2, r * 1.6f);
            using var p = Art.P(A(Color.FromArgb(120, 112, 100), 0.9f * k), 0.8f * S);
            for (int i = 0; i < 7; i++)
            {
                float a = i * 0.9f;
                g.DrawLine(p, c.X + MathF.Cos(a) * r * 0.7f, c.Y + MathF.Sin(a) * r * 0.6f, c.X + MathF.Cos(a) * r * 1.3f, c.Y + MathF.Sin(a) * r * 1.1f);
            }
        }
    }

    // ---------------- toile d'araignée ----------------
    void PaintWeb(Graphics g, RectangleF G, float S)
    {
        float v = V;
        if (v <= 0.01f) return;
        var o = new PointF(webRight ? G.Right : G.Left, G.Top);
        float dir = webRight ? -1 : 1;
        float R = G.Width * (0.35f + 0.5f * Severity);
        const int rays = 5;
        PointF Ray(int i, float f)
        {
            float a = i / (float)(rays - 1) * MathF.PI / 2;
            return new PointF(o.X + dir * MathF.Cos(a) * R * f, o.Y + MathF.Sin(a) * R * f);
        }
        using var shadow = new Pen(A(Color.FromArgb(50, 50, 50), 0.35f * v), 1.8f * S);
        using var silk = new Pen(A(Color.White, 0.85f * v), 0.9f * S);
        foreach (var pen in new[] { shadow, silk })
        {
            for (int i = 0; i < rays; i++) g.DrawLine(pen, o, Ray(i, 1));
            foreach (float f in new[] { 0.3f, 0.55f, 0.8f, 1f })
                for (int i = 0; i < rays - 1; i++)
                {
                    var a = Ray(i, f); var b = Ray(i + 1, f);
                    var q = new PointF((a.X + b.X) / 2 + (o.X - (a.X + b.X) / 2) * 0.12f, (a.Y + b.Y) / 2 + (o.Y - (a.Y + b.Y) / 2) * 0.12f);
                    g.DrawBezier(pen, a, q, q, b);
                }
        }
        if (Severity > 0.35f)
        {
            var top = Ray(2, 0.8f);
            float len = G.Height * (0.35f + 0.25f * Severity) + MathF.Sin(Time * 1.7f) * 3 * S;
            var sp = new PointF(top.X, top.Y + len);
            using (var th = new Pen(A(Color.White, 0.7f * v), 0.7f * S)) g.DrawLine(th, top, sp);
            DrawSpider(g, sp.X, sp.Y, 2.6f * S, Time * 6, v * 1.5f);
        }
    }

    public static void DrawSpider(Graphics g, float x, float y, float r, float legPh, float a)
    {
        a = Math.Clamp(a, 0, 1);
        using (var lp = Art.P(A(Color.FromArgb(25, 20, 20), a), 0.55f * r))
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 4; i++)
                {
                    float ay = (i - 1.5f) * 0.55f * r + MathF.Sin(legPh + i * 1.3f) * 0.25f * r;
                    var knee = new PointF(x + s * r * 1.5f, y + ay - r * 0.6f);
                    var foot = new PointF(x + s * r * 2.3f, y + ay * 1.4f + r * 0.4f);
                    g.DrawLines(lp, new[] { new PointF(x, y), knee, foot });
                }
        using var b = new SolidBrush(A(Color.FromArgb(30, 24, 24), a));
        g.FillEllipse(b, x - r, y - r * 0.9f, r * 2, r * 1.8f);
        g.FillEllipse(b, x - r * 0.55f, y - r * 1.6f, r * 1.1f, r);
        using var e = new SolidBrush(A(Color.White, a));
        g.FillEllipse(e, x - r * 0.4f, y - r * 1.35f, r * 0.3f, r * 0.3f);
        g.FillEllipse(e, x + r * 0.1f, y - r * 1.35f, r * 0.3f, r * 0.3f);
    }

    // ---------------- fissure ----------------
    public PointF CrackMid => cracks[0][3];

    void PaintCrack(Graphics g, RectangleF G, float S)
    {
        PointF M(PointF p) => new(G.X + p.X * G.Width, G.Y + p.Y * G.Height);
        float a = (1 - Progress) * Alpha;
        if (a > 0.01f)
        {
            using var dark = Art.P(A(Color.FromArgb(35, 25, 20), 0.9f * a), 2.1f * S);
            using var light = Art.P(A(Color.White, 0.5f * a), 1.1f * S);
            for (int li = 0; li < cracks.Count; li++)
            {
                var line = cracks[li];
                float sev = li == 0 ? Severity : (Severity - 0.3f) / 0.7f; // les branches viennent plus tard
                if (sev <= 0) continue;
                float f = Math.Clamp(sev, 0, 1) * (line.Length - 1);
                int n = (int)f;
                var pts = new List<PointF>();
                for (int i = 0; i <= n; i++) pts.Add(M(line[i]));
                if (n < line.Length - 1 && f - n > 0.01f)
                {
                    var p0 = M(line[n]); var p1 = M(line[n + 1]);
                    pts.Add(new PointF(p0.X + (p1.X - p0.X) * (f - n), p0.Y + (p1.Y - p0.Y) * (f - n)));
                }
                if (pts.Count < 2) continue;
                var arr = pts.ToArray();
                g.DrawLines(light, arr.Select(p => new PointF(p.X + 0.8f * S, p.Y + 0.8f * S)).ToArray());
                g.DrawLines(dark, arr);
            }
        }
        if (Bandage > 0.01f) Plaster(g, M(CrackMid), S, Bandage);
    }

    static void Plaster(Graphics g, PointF c, float S, float a)
    {
        foreach (float ang in new[] { -35f, 35f })
        {
            var st = g.Save();
            g.TranslateTransform(c.X, c.Y);
            g.RotateTransform(ang);
            using (var path = Art.RoundRect(-9 * S, -3 * S, 18 * S, 6 * S, 2.5f * S))
            {
                using (var b = new SolidBrush(A(Color.FromArgb(244, 206, 166), a))) g.FillPath(b, path);
                using (var p = new Pen(A(Color.FromArgb(170, 120, 80), a), S)) g.DrawPath(p, path);
            }
            using (var b = new SolidBrush(A(Color.FromArgb(225, 180, 140), a))) g.FillRectangle(b, -3 * S, -2.2f * S, 6 * S, 4.4f * S);
            g.Restore(st);
        }
    }

    // ---------------- fuite d'eau ----------------
    void PaintLeak(Graphics g, RectangleF G, float S)
    {
        var src = new PointF(G.X + SourceX * G.Width, G.Bottom - 3 * S);
        float plug = Progress < 0.5f ? 1 : 1 - MopDone;
        // trace humide sur l'icône + le trou
        float wet = (0.25f + 0.25f * Severity) * Alpha * plug;
        if (wet > 0.01f)
        {
            float top = G.Y + G.Height * 0.45f;
            using (var path = Art.RoundRect(src.X - 2.5f * S, top, 5 * S, G.Bottom - top, 2.5f * S))
            using (var b = new SolidBrush(A(Water, wet))) g.FillPath(b, path);
        }
        if (Progress < 0.5f)
            using (var b = new SolidBrush(A(Color.FromArgb(30, 40, 60), 0.8f * Alpha))) g.FillEllipse(b, src.X - 2 * S, src.Y - 1.2f * S, 4 * S, 2.4f * S);

        // flaque
        float pa = Alpha * (1 - MopDone);
        if (pa > 0.01f)
        {
            float rx = G.Width * (0.16f + 0.55f * Puddle) * (1 - 0.6f * MopDone), ry = rx * 0.32f;
            var c = new PointF(src.X, FloorY(G));
            using (var b = new SolidBrush(A(Color.FromArgb(80, 150, 230), 0.55f * pa))) g.FillEllipse(b, c.X - rx, c.Y - ry, rx * 2, ry * 2);
            using (var p = new Pen(A(Color.FromArgb(40, 100, 190), 0.7f * pa), 1.2f * S)) g.DrawEllipse(p, c.X - rx, c.Y - ry, rx * 2, ry * 2);
            using (var b = new SolidBrush(A(Color.White, 0.35f * pa))) g.FillEllipse(b, c.X - rx * 0.55f, c.Y - ry * 0.55f, rx * 0.55f, ry * 0.4f);
            foreach (var age in Ripples)
            {
                float k = age / 0.7f, rr = rx * (0.2f + 0.7f * k);
                using var p = new Pen(A(Color.White, 0.6f * (1 - k) * pa), S);
                g.DrawEllipse(p, c.X - rr, c.Y - rr * 0.32f, rr * 2, rr * 0.64f);
            }
        }

        // gouttes
        using var wb = new SolidBrush(A(Water, 0.95f * Alpha));
        using var hl = new SolidBrush(A(Color.White, 0.75f * Alpha));
        foreach (var d in Drips)
        {
            float r = d.Falling ? 2.2f * S : (0.8f + 1.8f * d.Grow) * S;
            float y = d.Falling ? src.Y + d.Y : src.Y + r;
            g.FillEllipse(wb, src.X - r, y - r, r * 2, r * 2);
            g.FillPolygon(wb, new[] { new PointF(src.X - r * 0.7f, y - r * 0.5f), new PointF(src.X, y - r * 2.1f), new PointF(src.X + r * 0.7f, y - r * 0.5f) });
            g.FillEllipse(hl, src.X - r * 0.5f, y - r * 0.4f, r * 0.5f, r * 0.5f);
        }
    }

    // ---------------- tache au sol ----------------
    void PaintStain(Graphics g, PointF spot, float S)
    {
        float a = Alpha * (1 - Progress);
        if (a <= 0.01f) return;
        float R = (9 + 17 * Severity) * S;
        var pts = new PointF[blob.Length];
        for (int i = 0; i < blob.Length; i++)
        {
            float an = i * MathF.PI * 2 / blob.Length;
            pts[i] = new PointF(spot.X + MathF.Cos(an) * R * blob[i], spot.Y + MathF.Sin(an) * R * blob[i] * 0.6f);
        }
        using var path = new GraphicsPath();
        path.AddClosedCurve(pts, 0.5f);
        switch (Variant)
        {
            case 0: // café
            {
                using (var b = new SolidBrush(A(Color.FromArgb(110, 66, 30), 0.45f * a))) g.FillPath(b, path);
                using (var p = new Pen(A(Color.FromArgb(80, 45, 20), 0.6f * a), 1.6f * S)) g.DrawPath(p, path);
                float rr = R * 0.42f;
                using var ring = new Pen(A(Color.FromArgb(90, 52, 24), 0.5f * a), 1.4f * S);
                g.DrawEllipse(ring, spot.X + R * 0.35f - rr, spot.Y - R * 0.1f - rr * 0.6f, rr * 2, rr * 1.2f);
                break;
            }
            case 1: // huile
            {
                using (var b = new SolidBrush(A(Color.FromArgb(28, 28, 36), 0.6f * a))) g.FillPath(b, path);
                var bounds = path.GetBounds();
                var st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                using (var lb = new LinearGradientBrush(bounds, A(Color.FromArgb(150, 100, 230), 0.35f * a), A(Color.FromArgb(60, 200, 170), 0.35f * a), 35f))
                    g.FillEllipse(lb, spot.X - R * 0.7f, spot.Y - R * 0.45f, R * 1.2f, R * 0.6f);
                g.Restore(st);
                using (var p = new Pen(A(Color.FromArgb(10, 10, 14), 0.5f * a), 1.2f * S)) g.DrawPath(p, path);
                break;
            }
            default: // peinture
            {
                using (var b = new SolidBrush(A(paint, 0.85f * a))) g.FillPath(b, path);
                var dark = Color.FromArgb(paint.R * 2 / 3, paint.G * 2 / 3, paint.B * 2 / 3);
                using (var p = new Pen(A(dark, 0.8f * a), 1.3f * S)) g.DrawPath(p, path);
                using var b2 = new SolidBrush(A(paint, 0.85f * a));
                for (int i = 0; i < 5; i++)
                {
                    float an = i * 1.37f + blob[i], d = R * (1.25f + blob[i + 5] * 0.4f), s = (1 + blob[i + 8] * 1.5f) * S;
                    g.FillEllipse(b2, spot.X + MathF.Cos(an) * d - s, spot.Y + MathF.Sin(an) * d * 0.6f - s, s * 2, s * 2);
                }
                using (var hl = new SolidBrush(A(Color.White, 0.3f * a))) g.FillEllipse(hl, spot.X - R * 0.45f, spot.Y - R * 0.35f, R * 0.5f, R * 0.22f);
                break;
            }
        }
    }
}

/// <summary>Un dégât posé sur le bureau (fenêtre transparente au-dessus de l'icône ou du sol).</summary>
class Damage : LayeredWindow, IWork
{
    readonly App app;
    public readonly DamageLook Look;
    public readonly string IconName;   // null = tache au sol
    public PointF Spot { get; }
    public bool Claimed;

    int state;                     // 0 actif, 1 réparé, 2 annulé
    float endT, missingT, shake, dripT = 0.6f;
    RectangleF glyph; bool hasGlyph;
    readonly Particles fx = new();
    string lastKey;

    public Damage(App app, WearKind kind, string icon, PointF spot, int seed, int variant = -1)
    {
        this.app = app; IconName = icon; Spot = spot;
        Look = new DamageLook(kind, seed, variant);
        if (icon != null && app.GlyphNow(icon) is RectangleF r) { glyph = r; hasGlyph = true; }
    }

    public WearKind Kind => Look.Kind;
    public bool Active => state == 0;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float Progress { get => Look.Progress; set => Look.Progress = value; }
    public float BuildTime => (Kind switch { WearKind.Crack => 5f, WearKind.Leak => 9f, WearKind.Stain => 5f, WearKind.Web => 3.5f, _ => 4f }) * (0.7f + 0.5f * Look.Severity);
    public void Bump() { shake = 0.1f; }
    public bool Finished => state == 2 || (state == 1 && endT > (Kind == WearKind.Crack ? 12f : 0.7f));
    public bool Reachable => IconName == null || hasGlyph;

    /// <summary>Envie de s'en occuper (0..1).</summary>
    public float Urgency => Kind == WearKind.Leak ? MathF.Min(1, Look.Severity * 0.6f + Look.Puddle * 0.8f) : Look.Severity;
    public PointF Where => IconName == null ? Spot : Worker.Center(glyph);

    /// <summary>Centre de la flaque (fuite) ou de la tache.</summary>
    public PointF? PuddleCenter =>
        Kind == WearKind.Stain ? Spot :
        Kind == WearKind.Leak && hasGlyph ? new PointF(glyph.X + Look.SourceX * glyph.Width, DamageLook.FloorY(glyph)) : null;

    public void Complete()
    {
        if (state != 0) return;
        state = 1;
        Progress = 1;
        float S = app.Scale;
        var c = Where;
        switch (Kind)
        {
            case WearKind.Dust: if (hasGlyph) fx.Poof(glyph, S); break;
            case WearKind.Web:
                if (hasGlyph) fx.SpiderRun(c.X, DamageLook.FloorY(glyph), Particles.Rnd(0, 1) < 0.5f ? -1 : 1, S);
                fx.Twinkles(c.X, c.Y, 14 * S, 4, S);
                break;
            case WearKind.Crack: Look.Bandage = 1; fx.Twinkles(c.X, c.Y, 14 * S, 5, S); break;
            default: fx.Twinkles(PuddleCenter?.X ?? c.X, PuddleCenter?.Y ?? c.Y, 16 * S, 6, S); break;
        }
    }

    public void Cancel() { if (state == 0) state = 2; }

    public void Tick(float dt, float rate)
    {
        Look.Time += dt;
        shake = MathF.Max(0, shake - dt);
        if (IconName != null)
        {
            if (app.GlyphNow(IconName) is RectangleF r) { glyph = r; hasGlyph = true; missingT = 0; }
            else { missingT += dt; if (missingT > 4f) Cancel(); }
        }
        if (state == 0) Look.Severity = MathF.Min(1, Look.Severity + dt * rate / 200f);
        else
        {
            endT += dt;
            if (Kind == WearKind.Crack) Look.Bandage = Math.Clamp((12f - endT) / 2f, 0, 1);
            else Look.Alpha = MathF.Max(0, 1 - endT / 0.5f);
        }
        if (Kind == WearKind.Leak) TickLeak(dt);
        for (int i = Look.Ripples.Count - 1; i >= 0; i--)
        {
            Look.Ripples[i] += dt;
            if (Look.Ripples[i] > 0.7f) Look.Ripples.RemoveAt(i);
        }
        fx.Update(dt);
    }

    void TickLeak(float dt)
    {
        if (!hasGlyph) return;
        float S = app.Scale;
        bool dripping = state == 0 && Progress < 0.5f;
        if (dripping)
        {
            dripT -= dt * (0.5f + Look.Severity);
            if (dripT <= 0) { dripT = 1f; Look.Drips.Add(new Drip()); }
        }
        float fall = DamageLook.FloorY(glyph) - (glyph.Bottom - 3 * S);
        for (int i = Look.Drips.Count - 1; i >= 0; i--)
        {
            var d = Look.Drips[i];
            if (!d.Falling)
            {
                if (!dripping) { Look.Drips.RemoveAt(i); continue; }
                d.Grow += dt / 0.7f;
                if (d.Grow >= 1) d.Falling = true;
                continue;
            }
            d.V += 900 * S * dt;
            d.Y += d.V * dt;
            if (d.Y < fall) continue;
            Look.Drips.RemoveAt(i);
            if (PuddleCenter is PointF pc) fx.Splash(pc.X, pc.Y, S);
            Look.Ripples.Add(0);
            if (state == 0) Look.Puddle = MathF.Min(1, Look.Puddle + 0.012f);
        }
    }

    public void Render()
    {
        float S = app.Scale;
        RectangleF b;
        if (IconName != null)
        {
            if (!hasGlyph) return;
            var G = glyph;
            b = RectangleF.FromLTRB(G.X - G.Width * 0.8f, G.Y - 14 * S, G.Right + G.Width * 0.8f, G.Bottom + G.Height * 1.25f);
        }
        else b = RectangleF.FromLTRB(Spot.X - 50 * S, Spot.Y - 40 * S, Spot.X + 50 * S, Spot.Y + 30 * S);

        int wx = (int)MathF.Floor(b.X), wy = (int)MathF.Floor(b.Y), w = (int)MathF.Ceiling(b.Width), h = (int)MathF.Ceiling(b.Height);
        bool anim = Kind == WearKind.Leak || (Kind == WearKind.Web && Look.Severity > 0.35f) || state != 0 || shake > 0 || fx.L.Count > 0;
        string key = anim ? null : $"{wx},{wy},{w},{h},{(int)(Look.Severity * 200)},{(int)(Progress * 200)}";
        if (key != null && key == lastKey) return; // rien n'a changé : pas besoin de redessiner
        lastKey = key;

        var g = Begin(w, h);
        g.TranslateTransform(-wx, -wy);
        var s = g.Save();
        if (shake > 0) g.TranslateTransform(Particles.Rnd(-1, 1) * 1.2f * S, Particles.Rnd(-1, 1) * 0.8f * S);
        Look.Paint(g, glyph, Spot, S);
        g.Restore(s);
        fx.Draw(g);
        End(g, wx, wy);
    }
}

/// <summary>L'usure naturelle : fait apparaître des dégâts de temps en temps et les fait vieillir.</summary>
class WearManager
{
    readonly App app;
    public readonly List<Damage> List = new();
    float timer = 25f;
    static readonly Random R = new();

    public WearManager(App app) { this.app = app; }

    /// <summary>Vitesse d'usure selon le réglage (0 = aucune).</summary>
    public float Rate => app.Cfg.Wear switch { 0 => 0f, 1 => 0.5f, 3 => 2.5f, _ => 1f };
    int Cap => Rate > 1 ? 7 : 4;

    public void Tick(float dt)
    {
        float rate = Rate;
        if (rate > 0)
        {
            timer -= dt * rate;
            if (timer <= 0)
            {
                timer = 45 + (float)R.NextDouble() * 75;
                if (List.Count(d => d.Active) < Cap) SpawnRandom();
            }
        }
        foreach (var d in List) d.Tick(dt, MathF.Max(rate, 0.5f));
        for (int i = List.Count - 1; i >= 0; i--)
        {
            if (!List[i].Finished) continue;
            List[i].Close();
            List[i].Dispose();
            List.RemoveAt(i);
        }
    }

    public void Render() { foreach (var d in List) d.Render(); }

    public void SetVisible(bool v) { foreach (var d in List) { if (v) d.Show(); else d.Hide(); } }

    public Damage SpawnRandom()
    {
        var kinds = new (WearKind K, int W)[] { (WearKind.Dust, 25), (WearKind.Web, 15), (WearKind.Crack, 20), (WearKind.Leak, 15), (WearKind.Stain, 25) };
        int r = R.Next(kinds.Sum(k => k.W));
        foreach (var (k, w) in kinds)
        {
            if ((r -= w) < 0) return Spawn(k);
        }
        return Spawn(WearKind.Stain);
    }

    /// <summary>Crée un dégât. Pour une tache, <paramref name="at"/> choisit l'endroit (sinon au hasard).</summary>
    public Damage Spawn(WearKind kind, PointF? at = null, int variant = -1, string onIcon = null)
    {
        string icon = null;
        PointF spot = default;
        if (kind == WearKind.Stain) spot = at ?? RandomFloorSpot();
        else
        {
            var ic = onIcon != null && app.IconOf(onIcon) is DesktopIcon oi && !List.Any(d => d.Active && d.IconName == onIcon) ? oi : FreeIcon();
            if (ic == null) return Spawn(WearKind.Stain, at, variant);
            icon = ic.Name;
        }
        var d = new Damage(app, kind, icon, spot, R.Next(), variant);
        d.Look.Severity = 0.25f + (float)R.NextDouble() * 0.15f;
        d.Show();
        List.Add(d);
        app.ZOrderSoon();
        app.Nearest(d.Where).Notice(d);
        return d;
    }

    DesktopIcon FreeIcon()
    {
        var busy = List.Where(d => d.Active && d.IconName != null).Select(d => d.IconName).ToHashSet();
        var ok = app.Icons.Where(i => !busy.Contains(i.Name) && !app.IconBusy(i.Name)).ToList();
        return ok.Count == 0 ? null : ok[R.Next(ok.Count)];
    }

    PointF RandomFloorSpot()
    {
        float S = app.Scale;
        var screens = Screen.AllScreens;
        var scr = R.NextDouble() < 0.7 ? Screen.FromPoint(Point.Round(app.Crew[R.Next(app.Crew.Count)].Pos)) : screens[R.Next(screens.Length)];
        var wa = scr.WorkingArea;
        var best = new PointF(wa.X + wa.Width / 2f, wa.Bottom - 60 * S);
        for (int k = 0; k < 12; k++)
        {
            var p = new PointF(wa.Left + 90 * S + (float)R.NextDouble() * Math.Max(1, wa.Width - 180 * S),
                               wa.Top + 160 * S + (float)R.NextDouble() * Math.Max(1, wa.Height - 200 * S));
            if (app.Icons.All(i => Worker.Dist(Worker.Center(i.Glyph), p) > 70 * S)) return p;
            best = p;
        }
        return best;
    }

    /// <summary>Le dégât à traiter en priorité (urgence, puis proximité).</summary>
    public Damage Next(PointF from) => List
        .Where(d => d.Active && !d.Claimed && d.Reachable)
        .OrderByDescending(d => d.Urgency - Worker.Dist(from, d.Where) / 4000f)
        .FirstOrDefault();

    public void Dispose()
    {
        foreach (var d in List) d.Dispose();
        List.Clear();
    }
}
