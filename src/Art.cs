using System.Drawing.Drawing2D;

namespace Ouvrier;

enum Pose { Stand, Walk, Hammer, Sit, Thumbs, Surprise, Nap, Sweep, Stretch, Wipe, Lounge, Throw, Kick, Push, Dance, Blast, Juggle, Bicycle }
enum Prop { Cig, Coffee, Sandwich }

/// <summary>Tout ce qu'il faut pour dessiner une image de l'ouvrier.</summary>
class CharState
{
    public Pose Pose = Pose.Stand;
    public Prop Prop = Prop.Cig;
    public float Time;
    public float WalkPhase;     // radians
    public float HammerPhase;   // 0..1 (frappe à 0.6)
    public float HandToMouth;   // 0..1 (pose assise)
    public float SweepPhase;    // radians
    public float WipePhase;     // radians (chiffon / nœud)
    public bool Rope;           // pose Wipe : il noue une corde au lieu de frotter
    public float Snot;         // 0..1 bulle de morve pendant la sieste
    public float LookX;         // -1..1
    public float JumpY;         // px locaux (négatif = en l'air)
    public float KickPhase;     // -1 jambe en arrière, 0 repos, 1 jambe tendue devant
    public float CigGlow = 0.4f;
    public PointF PushHand = new(18f, -34f); // pose Push : où ses mains tiennent les bras de la brouette (local)
    public float DancePhase;    // pose Dance : 0..1 entre deux temps
    public float DanceBeat;     // pose Dance : 1 sur le temps, retombe à 0
    public int DanceStyle;      // pose Dance : 0 bras en l'air, 1 twist
    public float WalkSpeed = 1; // pose Walk : allure (1 = pas normal), pour l'amplitude des pas et l'inclinaison
    public bool Sack;           // il porte un sac de gravats sur l'épaule
    public float BlastAim;      // pose Blast : angle des bras en degrés (négatif = vers le haut)
    public float BlastCharge;   // pose Blast : 0..1 la boule d'énergie grossit
    public float BlastFire;     // pose Blast : 0 il charge (mains en arrière), 1 il tire (bras tendus)
    public bool Angry;          // sourcils froncés
    public float JuggleK;       // pose Juggle : 0 pied au sol, 1 pied levé qui touche le ballon
    public float Bicycle;       // pose Bicycle : 0..1 déroulé du retourné acrobatique
    public bool EyesClosed, Wink, Blink, MouthO, ArmsUp, Scared, Dizzy;
}

/// <summary>Allure d'un ouvrier de l'équipe : couleurs et petits signes distinctifs.</summary>
partial class Look
{
    /// <summary>Identifiant fixe (fichiers, rapport) ; <see cref="Name"/> est le nom affiché, modifiable.</summary>
    public string Key;
    public string Name;
    public Color Skin, SkinShade, Hair, Cap, CapShade, CapLight, Shirt, Overall, OverallDark, Cuff, Boot, Box, BoxDark;
    public bool Mustache, Glasses;
    public Mood Mood;

    /// <summary>Gégé (réglages de l'utilisateur appliqués au démarrage, voir <see cref="LoadAll"/>).</summary>
    public static readonly Look Gege = DefaultGege();
    public static readonly Look Momo = DefaultMomo();

    /// <summary>Gégé d'origine : casquette jaune, t-shirt orange, salopette bleue, caisse rouge.</summary>
    public static Look DefaultGege() => new()
    {
        Key = "Gégé", Name = "Gégé",
        Skin = Color.FromArgb(250, 206, 164), SkinShade = Color.FromArgb(222, 160, 120), Hair = Color.FromArgb(74, 44, 26),
        Cap = Color.FromArgb(255, 186, 10), CapShade = Color.FromArgb(240, 140, 0), CapLight = Color.FromArgb(255, 226, 120),
        Shirt = Color.FromArgb(247, 148, 29), Overall = Color.FromArgb(46, 110, 196), OverallDark = Color.FromArgb(30, 78, 150),
        Cuff = Color.FromArgb(112, 168, 232), Boot = Color.FromArgb(242, 160, 12),
        Box = Color.FromArgb(226, 36, 36), BoxDark = Color.FromArgb(160, 20, 20),
    };

    /// <summary>Momo d'origine : casquette rouge, t-shirt vert, salopette ardoise, moustache, caisse bleue.</summary>
    public static Look DefaultMomo() => new()
    {
        Key = "Momo", Name = "Momo",
        Skin = Color.FromArgb(214, 160, 118), SkinShade = Color.FromArgb(180, 122, 86), Hair = Color.FromArgb(34, 26, 22),
        Cap = Color.FromArgb(232, 78, 52), CapShade = Color.FromArgb(186, 48, 30), CapLight = Color.FromArgb(255, 152, 124),
        Shirt = Color.FromArgb(76, 176, 96), Overall = Color.FromArgb(84, 92, 112), OverallDark = Color.FromArgb(58, 64, 82),
        Cuff = Color.FromArgb(142, 152, 178), Boot = Color.FromArgb(132, 88, 54),
        Box = Color.FromArgb(40, 120, 214), BoxDark = Color.FromArgb(24, 80, 160),
        Mustache = true,
    };
}

/// <summary>
/// Dessin vectoriel de l'ouvrier (casquette jaune, t-shirt orange, salopette bleue, caisse rouge).
/// Repère local : origine entre les pieds, x vers l'avant (là où il regarde), y vers le bas, ~1 unité = 1 px à l'échelle 1.
/// </summary>
static partial class Art
{
    public static readonly Color Outline = Color.FromArgb(43, 27, 18);
    public static Color Skin = Color.FromArgb(250, 206, 164);
    public static Color SkinShade = Color.FromArgb(222, 160, 120);
    public static Color Hair = Color.FromArgb(74, 44, 26);
    public static Color Cap = Color.FromArgb(255, 186, 10);
    public static Color CapShade = Color.FromArgb(240, 140, 0);
    public static Color CapLight = Color.FromArgb(255, 226, 120);
    public static Color Shirt = Color.FromArgb(247, 148, 29);
    public static Color Overall = Color.FromArgb(46, 110, 196);
    public static Color OverallDark = Color.FromArgb(30, 78, 150);
    public static Color Cuff = Color.FromArgb(112, 168, 232);
    public static readonly Color Glove = Color.FromArgb(255, 196, 0);
    public static Color BootCol = Color.FromArgb(242, 160, 12);
    public static readonly Color Sole = Color.FromArgb(110, 100, 92);
    public static Color BoxRed = Color.FromArgb(226, 36, 36);
    public static Color BoxDark = Color.FromArgb(160, 20, 20);
    public static readonly Color Metal = Color.FromArgb(158, 168, 180);
    public static readonly Color MetalLight = Color.FromArgb(220, 228, 236);
    public static readonly Color Wood = Color.FromArgb(150, 92, 44);
    public static readonly Color Straw = Color.FromArgb(232, 192, 96);
    public static readonly Color EyeDark = Color.FromArgb(35, 22, 16);
    public static readonly Color MouthDark = Color.FromArgb(120, 28, 30);
    public static readonly Color Tongue = Color.FromArgb(255, 112, 120);
    public static readonly Color Blush = Color.FromArgb(120, 255, 110, 100);
    public static readonly Color ButtonCol = Color.FromArgb(255, 214, 40);
    public static readonly Color RopeCol = Color.FromArgb(222, 196, 140);
    public static readonly Color RopeDark = Color.FromArgb(160, 128, 80);
    public static readonly Color RagCol = Color.FromArgb(120, 200, 235);

    const float OW = 1.8f;

    static bool mustache, glasses;

    /// <summary>Choisit l'allure utilisée par les prochains dessins (à remettre sur Gégé après).</summary>
    public static void Use(Look l)
    {
        l ??= Look.Gege;
        Skin = l.Skin; SkinShade = l.SkinShade; Hair = l.Hair;
        Cap = l.Cap; CapShade = l.CapShade; CapLight = l.CapLight;
        Shirt = l.Shirt; Overall = l.Overall; OverallDark = l.OverallDark; Cuff = l.Cuff; BootCol = l.Boot;
        BoxRed = l.Box; BoxDark = l.BoxDark;
        mustache = l.Mustache;
        glasses = l.Glasses;
    }

    /// <summary>Point d'impact du marteau (local) au moment de la frappe.</summary>
    public static readonly PointF HitPoint = new(32f, -33.5f);
    /// <summary>Position locale de la bouche (pose assise).</summary>
    public static readonly PointF SitMouth = new(10.5f, -50f);
    /// <summary>Hauteur locale des mains quand il porte une icône au-dessus de sa tête.</summary>
    public const float CarryHandsY = -84f;
    /// <summary>Bout du balai (local) au milieu du mouvement.</summary>
    public static readonly PointF BroomTip = new(24f, -1f);
    /// <summary>Bouche pendant la sieste (local).</summary>
    public static readonly PointF NapMouth = new(-2f, -40f);

    /// <summary>Main qui frotte (pose Wipe), en petits cercles contre l'icône.</summary>
    public static PointF WipeHand(CharState st) =>
        new(HitPoint.X - 7f + MathF.Cos(st.WipePhase) * 4.5f, HitPoint.Y + MathF.Sin(st.WipePhase) * 4.5f);

    // ---------- primitives ----------
    public static Pen P(Color c, float w) => new(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    public static Color A(Color c, float a) => Color.FromArgb(Math.Clamp((int)(c.A * a), 0, 255), c.R, c.G, c.B);
    static PointF Pt(float x, float y) => new(x, y);
    static PointF Lerp(PointF a, PointF b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    static float Deg(PointF from, PointF to) => MathF.Atan2(to.Y - from.Y, to.X - from.X) * 180f / MathF.PI;
    public static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>
    /// Pas de marche : position du pied (par rapport à la hanche) pour la phase <paramref name="ph"/>.
    /// Première moitié du cycle : le pied est posé et recule sous le corps à vitesse constante (il ne glisse pas) ;
    /// seconde moitié : il se lève et revient devant.
    /// </summary>
    static float GaitFoot(float ph, float speed, out float lift)
    {
        float u = ph / (2 * MathF.PI);
        u -= MathF.Floor(u);
        float a = 7f * Math.Clamp(0.55f + 0.45f * speed, 0.6f, 1.15f);
        if (u < 0.5f) { lift = 0; return a - 4 * a * u; }
        float s = (u - 0.5f) * 2;
        lift = MathF.Sin(s * MathF.PI) * (2.6f + 1.4f * Math.Clamp(speed, 0, 1.2f));
        return -a + 2 * a * Ease(s);
    }

    /// <summary>Le corps monte quand une jambe passe sous lui, et redescend quand les deux pieds touchent le sol.</summary>
    public static float WalkBob(CharState st) => -MathF.Abs(MathF.Sin(st.WalkPhase)) * (0.9f + 0.9f * Math.Clamp(st.WalkSpeed, 0, 1.2f));

    public static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        r = Math.Min(r, Math.Min(w, h) / 2f);
        if (r < 0.05f) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, Color c, GraphicsPath path, float ow = OW)
    {
        using (var b = new SolidBrush(c)) g.FillPath(b, path);
        if (ow > 0) using (var p = P(Outline, ow)) g.DrawPath(p, path);
        path.Dispose();
    }

    public static void Ell(Graphics g, Color c, float cx, float cy, float rx, float ry, float ow = OW)
    {
        using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - rx, cy - ry, rx * 2, ry * 2);
        if (ow > 0) using (var p = P(Outline, ow)) g.DrawEllipse(p, cx - rx, cy - ry, rx * 2, ry * 2);
    }

    public static void Limb(Graphics g, Color c, float w, params PointF[] pts)
    {
        using var po = P(Outline, w + OW * 2);
        using var pc = P(c, w);
        g.DrawLines(po, pts);
        g.DrawLines(pc, pts);
    }

    static void Poly(Graphics g, Color c, float ow, params PointF[] pts)
    {
        using var path = new GraphicsPath();
        path.AddPolygon(pts);
        using (var b = new SolidBrush(c)) g.FillPath(b, path);
        if (ow > 0) using (var p = P(Outline, ow)) g.DrawPath(p, path);
    }

    /// <summary>Dessine <paramref name="draw"/> dans un repère tourné/miroir posé sur <paramref name="at"/>.</summary>
    static void At(Graphics g, PointF at, float deg, float flip, Action draw)
    {
        var s = g.Save();
        g.TranslateTransform(at.X, at.Y);
        g.RotateTransform(deg);
        g.ScaleTransform(flip, 1);
        draw();
        g.Restore(s);
    }

    // ---------- accessoires ----------
    /// <summary>Caisse à outils rouge. <paramref name="top"/> = haut de la poignée.</summary>
    public static void Toolbox(Graphics g, float cx, float top, float w, float h, bool handle = true)
    {
        if (handle)
            Limb(g, Color.FromArgb(55, 55, 62), 1.7f, Pt(cx - 6, top + 4.5f), Pt(cx - 6, top), Pt(cx + 6, top), Pt(cx + 6, top + 4.5f));
        float x = cx - w / 2, y = top + 4;
        Fill(g, BoxRed, RoundRect(x, y, w, h, 2.5f));
        using (var b = new SolidBrush(BoxDark)) g.FillRectangle(b, x + 1.3f, y + 1.3f, w - 2.6f, 3.2f);
        using (var p = P(Outline, 1.2f)) g.DrawLine(p, x + 0.5f, y + 4.8f, x + w - 0.5f, y + 4.8f);
        using (var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillRectangle(b, x + 2.5f, y + h - 4f, w - 5, 1.3f);
        Fill(g, Metal, RoundRect(cx - 2.6f, y + 3.2f, 5.2f, 4.2f, 1f), 1.2f);
    }

    static void Hammer(Graphics g, PointF hand, float angDeg)
    {
        float a = angDeg * MathF.PI / 180f;
        var d = Pt(MathF.Cos(a), MathF.Sin(a));
        var start = Pt(hand.X - d.X * 3, hand.Y - d.Y * 3);
        var end = Pt(hand.X + d.X * 13, hand.Y + d.Y * 13);
        Limb(g, Wood, 2.6f, start, end);
        At(g, end, angDeg, 1, () =>
        {
            Fill(g, Metal, RoundRect(-3.3f, -6.5f, 6.6f, 13f, 1.6f));
            using var b = new SolidBrush(MetalLight);
            g.FillRectangle(b, -1.9f, -5.2f, 1.4f, 10.4f);
        });
    }

    public static float HammerAngle(float ph)
    {
        const float rest = 20f, up = -125f;
        if (ph < 0.5f) { float k = ph / 0.5f; k = 1 - (1 - k) * (1 - k); return rest + (up - rest) * k; }
        if (ph < 0.6f) { float k = (ph - 0.5f) / 0.1f; k *= k; return up + (rest - up) * k; }
        float r = (ph - 0.6f) / 0.4f;
        return rest - MathF.Sin(MathF.Min(1f, r * 3f) * MathF.PI) * 6f;
    }

    static void Broom(Graphics g, PointF top, PointF tip)
    {
        var b = Lerp(top, tip, 0.8f);
        Limb(g, Wood, 2.4f, top, b);
        float dx = tip.X - top.X, dy = tip.Y - top.Y, len = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dy * dy));
        var d = Pt(dx / len, dy / len);
        var n = Pt(-d.Y, d.X);
        var e = Pt(tip.X + d.X * 2, tip.Y + d.Y * 2);
        Poly(g, Straw, 1.5f,
            Pt(b.X + n.X * 2.6f, b.Y + n.Y * 2.6f), Pt(e.X + n.X * 7f, e.Y + n.Y * 7f),
            Pt(e.X - n.X * 7f, e.Y - n.Y * 7f), Pt(b.X - n.X * 2.6f, b.Y - n.Y * 2.6f));
        using (var p = P(Color.FromArgb(180, 140, 60), 0.8f))
            for (int i = -2; i <= 2; i++)
                g.DrawLine(p, b.X + n.X * i, b.Y + n.Y * i, e.X + n.X * i * 2.4f - d.X, e.Y + n.Y * i * 2.4f - d.Y);
        Limb(g, BoxRed, 2.2f, Pt(b.X + n.X * 2.4f, b.Y + n.Y * 2.4f), Pt(b.X - n.X * 2.4f, b.Y - n.Y * 2.4f));
    }

    static void Mug(Graphics g, PointF c, float tilt)
    {
        At(g, c, tilt, 1, () =>
        {
            using (var p = P(Outline, 3.6f)) g.DrawArc(p, 1.6f, -2.8f, 4.6f, 5f, 270, 180);
            using (var p = P(Color.FromArgb(245, 245, 240), 1.4f)) g.DrawArc(p, 1.6f, -2.8f, 4.6f, 5f, 270, 180);
            Fill(g, Color.FromArgb(245, 245, 240), RoundRect(-3.8f, -4.8f, 7.6f, 9.6f, 1.6f), 1.5f);
            using (var b = new SolidBrush(BoxRed)) g.FillRectangle(b, -3f, -1f, 6f, 2.2f);
            Ell(g, Color.FromArgb(92, 52, 30), 0, -4.4f, 3f, 0.9f, 0);
        });
    }

    static void Rag(Graphics g, PointF h, float ph)
    {
        float w = MathF.Sin(ph * 2) * 1.2f;
        Poly(g, RagCol, 1.3f, Pt(h.X - 3, h.Y - 5), Pt(h.X + 6 + w, h.Y - 4), Pt(h.X + 7, h.Y + 4 - w), Pt(h.X + 1, h.Y + 7), Pt(h.X - 4, h.Y + 3));
        using var p = P(Color.FromArgb(80, 160, 200), 0.9f);
        g.DrawLine(p, h.X - 1, h.Y - 2, h.X + 5, h.Y + 3);
        g.DrawLine(p, h.X + 1, h.Y + 4, h.X + 5, h.Y - 1);
    }

    static void RopeCoil(Graphics g, PointF h, float ph)
    {
        Ell(g, RopeCol, h.X + 3, h.Y + 1, 5f, 4f, 1.3f);
        using var p = P(RopeDark, 0.9f);
        g.DrawEllipse(p, h.X + 0.5f, h.Y - 1f, 5f, 4f);
        // bout de corde qui pendouille
        Limb(g, RopeCol, 1.2f, Pt(h.X + 6, h.Y + 3), Pt(h.X + 7 + MathF.Sin(ph) * 1.5f, h.Y + 9), Pt(h.X + 5, h.Y + 13));
    }

    // ---------- corps ----------
    static void Arm(Graphics g, PointF sh, PointF hand, float bend, bool glove = true)
    {
        float dx = hand.X - sh.X, dy = hand.Y - sh.Y;
        float len = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dy * dy));
        var mid = Lerp(sh, hand, 0.5f);
        Arm3(g, sh, Pt(mid.X - dy / len * bend, mid.Y + dx / len * bend), hand, glove);
    }

    static void Arm3(Graphics g, PointF sh, PointF elbow, PointF hand, bool glove = true)
    {
        var sleeveEnd = Lerp(sh, elbow, 0.8f);
        using (var po = P(Outline, 7f + OW * 2)) g.DrawLine(po, sh, sleeveEnd);
        using (var po = P(Outline, 4.6f + OW * 2)) g.DrawLines(po, new[] { sleeveEnd, elbow, hand });
        using (var ps = P(Skin, 4.6f)) g.DrawLines(ps, new[] { sleeveEnd, elbow, hand });
        using (var pc = P(Shirt, 7f)) g.DrawLine(pc, sh, sleeveEnd);
        if (glove) Ell(g, Glove, hand.X, hand.Y, 4.2f, 4.2f);
    }

    static void DrawBoot(Graphics g, float fx, float gy)
    {
        Fill(g, BootCol, RoundRect(fx - 5f, gy - 6.8f, 12.5f, 6.8f, 3f));
        Fill(g, Sole, RoundRect(fx - 5f, gy - 2.3f, 12.5f, 2.3f, 1f), 1.2f);
        Fill(g, Cuff, RoundRect(fx - 5f, gy - 10f, 10.5f, 3.8f, 1.5f), 1.5f);
    }

    static void Leg(Graphics g, PointF hip, float fx, float gy)
    {
        Limb(g, Overall, 8.4f, hip, Pt(fx + 0.3f, gy - 8.5f));
        DrawBoot(g, fx, gy);
    }

    static void Torso(Graphics g, float oy)
    {
        Fill(g, Shirt, RoundRect(-11.5f, -46.5f + oy, 23, 21.5f, 7));
        Fill(g, Overall, RoundRect(-8.5f, -41.5f + oy, 17, 15, 2.5f));
        using (var p = P(OverallDark, 1.1f)) g.DrawRectangle(p, -4f, -37.5f + oy, 8f, 5f);
        Fill(g, Overall, RoundRect(-12.5f, -29f + oy, 25, 13.5f, 4f));
        using (var p = P(OverallDark, 1.1f)) g.DrawLine(p, 0, -24f + oy, 0, -16.5f + oy);
        Limb(g, Overall, 2.4f, Pt(-6.5f, -40.5f + oy), Pt(-9.5f, -46.5f + oy));
        Limb(g, Overall, 2.4f, Pt(6.5f, -40.5f + oy), Pt(9.5f, -46.5f + oy));
        Ell(g, ButtonCol, -6.3f, -39.8f + oy, 1.7f, 1.7f, 1f);
        Ell(g, ButtonCol, 6.3f, -39.8f + oy, 1.7f, 1.7f, 1f);
    }

    static void Eye(Graphics g, PointF c, bool closed, bool wink, bool big, bool dizzy)
    {
        using var brow = P(EyeDark, 1.3f);
        g.DrawArc(brow, c.X - 2.6f, c.Y - (big ? 8.5f : 7f), 5.2f, 3.2f, 200, 140);
        if (dizzy)
        {
            using var p = P(EyeDark, 1.5f);
            g.DrawLine(p, c.X - 2.2f, c.Y - 2.2f, c.X + 2.2f, c.Y + 2.2f);
            g.DrawLine(p, c.X - 2.2f, c.Y + 2.2f, c.X + 2.2f, c.Y - 2.2f);
            return;
        }
        if (wink)
        {
            using var p = P(EyeDark, 1.6f);
            g.DrawLines(p, new[] { Pt(c.X - 2.4f, c.Y - 2f), Pt(c.X + 1.8f, c.Y), Pt(c.X - 2.4f, c.Y + 2f) });
            return;
        }
        if (closed)
        {
            using var p = P(EyeDark, 1.5f);
            g.DrawArc(p, c.X - 2.4f, c.Y - 1.2f, 4.8f, 3f, 0, 180);
            return;
        }
        float rx = big ? 2.6f : 2.1f, ry = big ? 3.6f : 3.0f;
        Ell(g, EyeDark, c.X, c.Y, rx, ry, 0);
        Ell(g, Color.White, c.X + 0.7f, c.Y - 1.2f, 0.9f, 0.9f, 0);
    }

    static void Head(Graphics g, float oy, CharState st, bool lipsClosed)
    {
        float hx = 1, hy = -60 + oy;
        Ell(g, Hair, hx - 5f, hy - 3.5f, 15f, 12.5f);
        Ell(g, Skin, hx, hy, 16.5f, 15.5f);
        Ell(g, Skin, hx - 11.5f, hy + 1.5f, 3.3f, 4.3f, 1.5f);
        using (var p = P(SkinShade, 1.1f)) g.DrawArc(p, hx - 13f, hy - 0.5f, 3f, 4f, 270, 180);
        Poly(g, Hair, 1.4f, Pt(hx - 15.5f, hy - 6.5f), Pt(hx - 6f, hy - 7.5f), Pt(hx - 8.5f, hy - 3f), Pt(hx - 11f, hy - 4.5f), Pt(hx - 14.5f, hy + 1.5f));
        Poly(g, Hair, 1.4f, Pt(hx + 1f, hy - 8f), Pt(hx + 12f, hy - 8f), Pt(hx + 9.5f, hy - 3.5f), Pt(hx + 7f, hy - 6f), Pt(hx + 4.5f, hy - 3f), Pt(hx + 2.5f, hy - 6f));

        var dome = new GraphicsPath();
        dome.AddArc(hx - 17.5f, hy - 21.5f, 35f, 29f, 180, 180);
        dome.CloseFigure();
        Fill(g, Cap, dome);
        using (var p = P(CapLight, 2.4f)) g.DrawArc(p, hx - 12f, hy - 18f, 16f, 14f, 205, 60);
        using (var p = P(CapShade, 1.2f)) g.DrawBezier(p, hx + 1f, hy - 21f, hx + 6f, hy - 17f, hx + 8f, hy - 12f, hx + 8.5f, hy - 7.5f);
        var brim = new GraphicsPath();
        brim.AddEllipse(hx + 3.5f, hy - 10.8f, 27f, 7.2f);
        Fill(g, CapShade, brim);
        Ell(g, Cap, hx + 0.5f, hy - 21.3f, 2.4f, 1.5f, 1.3f);

        float lx = st.LookX * 1.5f;
        bool closed = st.EyesClosed || st.Blink;
        bool big = st.Pose == Pose.Surprise || st.Scared;
        Eye(g, Pt(hx + 2.5f + lx, hy + 0.5f), closed, false, big, st.Dizzy);
        Eye(g, Pt(hx + 11f + lx, hy + 0.5f), closed, st.Wink, big, st.Dizzy);

        if (st.Angry)
        {
            // sourcils froncés
            using var bp = P(Outline, 1.8f);
            g.DrawLine(bp, hx - 1.5f + lx, hy - 3.4f, hx + 5f + lx, hy - 1f);
            g.DrawLine(bp, hx + 8.5f + lx, hy - 1f, hx + 14.5f + lx, hy - 3.4f);
        }
        Ell(g, Blush, hx - 1.5f, hy + 6.5f, 3.2f, 2f, 0);
        Ell(g, Blush, hx + 15.2f, hy + 6f, 2.2f, 1.8f, 0);

        if (lipsClosed)
        {
            using var p = P(MouthDark, 1.4f);
            g.DrawLine(p, hx + 7f, hy + 8.5f, hx + 11.5f, hy + 8f);
        }
        else if (st.MouthO || st.Scared)
        {
            Ell(g, MouthDark, hx + 9f, hy + 8.5f, st.Scared ? 2.8f : 2.3f, st.Scared ? 3.3f : 2.7f, 1.3f);
        }
        else if (st.Dizzy)
        {
            using var p = P(MouthDark, 1.4f);
            g.DrawBezier(p, hx + 5f, hy + 9f, hx + 7f, hy + 7f, hx + 9f, hy + 11f, hx + 12f, hy + 8.5f);
        }
        else if (st.Pose is Pose.Stand or Pose.Walk or Pose.Nap or Pose.Sweep)
        {
            using var p = P(MouthDark, 1.5f);
            g.DrawArc(p, hx + 4.5f, hy + 3.5f, 9f, 6f, 15, 150);
        }
        else
        {
            using var mouth = new GraphicsPath();
            mouth.AddArc(hx + 3.5f, hy + 3f, 11f, 10f, 0, 180);
            mouth.CloseFigure();
            using (var b = new SolidBrush(MouthDark)) g.FillPath(b, mouth);
            var s = g.Save();
            g.SetClip(mouth, CombineMode.Intersect);
            Ell(g, Tongue, hx + 9.5f, hy + 12f, 3.6f, 2.6f, 0);
            g.Restore(s);
            using var p = P(Outline, 1.4f);
            g.DrawPath(p, mouth);
        }

        if (glasses && !(st.Pose == Pose.Nap))
        {
            // petites lunettes rondes
            using (var lens = new SolidBrush(Color.FromArgb(70, 190, 225, 255)))
            {
                g.FillEllipse(lens, hx + 2.5f + lx - 3.9f, hy + 0.5f - 3.9f, 7.8f, 7.8f);
                g.FillEllipse(lens, hx + 11f + lx - 3.9f, hy + 0.5f - 3.9f, 7.8f, 7.8f);
            }
            using var fr = P(Color.FromArgb(40, 40, 46), 1.2f);
            g.DrawEllipse(fr, hx + 2.5f + lx - 3.9f, hy + 0.5f - 3.9f, 7.8f, 7.8f);
            g.DrawEllipse(fr, hx + 11f + lx - 3.9f, hy + 0.5f - 3.9f, 7.8f, 7.8f);
            g.DrawLine(fr, hx + 6.4f + lx, hy - 0.2f, hx + 7.1f + lx, hy - 0.2f);
            g.DrawLine(fr, hx - 1.4f + lx, hy - 0.4f, hx - 9.5f, hy - 1.5f);
        }

        if (mustache)
        {
            float wob = st.MouthO || st.Scared ? -0.8f : 0f;
            Ell(g, Hair, hx + 6.6f, hy + 6.4f + wob, 3.7f, 2.1f, 1.1f);
            Ell(g, Hair, hx + 11.8f, hy + 6.2f + wob, 3.4f, 2f, 1.1f);
            Ell(g, Hair, hx + 9.2f, hy + 5.9f + wob, 2.4f, 1.7f, 0);
        }
    }

    static void Sandwich(Graphics g, PointF c, float tilt)
    {
        At(g, c, tilt * 0.4f, 1, () =>
        {
            Fill(g, Color.FromArgb(232, 184, 104), RoundRect(-8f, -1.2f, 16f, 5f, 2.5f), 1.4f);
            Limb(g, Color.FromArgb(110, 196, 70), 1.3f, Pt(-7, -1.4f), Pt(-4.5f, -2.6f), Pt(-2, -1.2f), Pt(0.5f, -2.6f), Pt(3, -1.2f), Pt(5.5f, -2.6f), Pt(7.5f, -1.4f));
            using (var p = P(Color.FromArgb(240, 120, 130), 1.4f)) g.DrawLine(p, -6.5f, -0.6f, 6.5f, -0.6f);
            Fill(g, Color.FromArgb(240, 196, 118), RoundRect(-8.5f, -6.2f, 17f, 5f, 2.5f), 1.4f);
            using var s = P(Color.FromArgb(200, 150, 80), 0.8f);
            g.DrawLine(s, -4, -5.2f, -2.5f, -4.2f); g.DrawLine(s, 1, -5.2f, 2.5f, -4.2f);
        });
    }

    // ---------- pose assise (clope / café) ----------
    static PointF SitHand(CharState st)
    {
        const float oy = 2f;
        return Lerp(Pt(14.5f, -24f + oy), Pt(16f, -46.5f + oy), Ease(st.HandToMouth));
    }

    public static void SitCig(CharState st, out PointF hand, out PointF cigBase, out PointF tip)
    {
        float k = Ease(st.HandToMouth);
        hand = SitHand(st);
        var restBase = Pt(hand.X + 1.5f, hand.Y - 1.5f);
        var mouthBase = Pt(SitMouth.X + 1.5f, SitMouth.Y + 0.5f);
        cigBase = Lerp(restBase, mouthBase, k);
        var dir = Lerp(Pt(8f, -2.8f), Pt(8.5f, -1.2f), k);
        tip = Pt(cigBase.X + dir.X, cigBase.Y + dir.Y);
    }

    static void SitMug(CharState st, out PointF center, out float tilt)
    {
        float k = Ease(st.HandToMouth);
        var hand = SitHand(st);
        center = Lerp(Pt(hand.X + 1.5f, hand.Y - 4f), Pt(SitMouth.X + 6.5f, SitMouth.Y + 0.5f), k);
        tilt = -35f * k;
    }

    /// <summary>D'où sort la fumée / la vapeur (local).</summary>
    public static PointF SitPropTop(CharState st)
    {
        if (st.Prop == Prop.Cig) { SitCig(st, out _, out _, out var tip); return tip; }
        SitMug(st, out var c, out _);
        return Pt(c.X, c.Y - 6f);
    }

    static void Cigarette(Graphics g, PointF b, PointF tip, float glow)
    {
        Limb(g, Color.FromArgb(250, 250, 245), 1.9f, b, tip);
        var f = Lerp(b, tip, 0.3f);
        using (var p = P(Color.FromArgb(230, 140, 50), 1.9f)) g.DrawLine(p, b, f);
        Ell(g, Color.FromArgb((int)(70 * glow), 255, 120, 40), tip.X, tip.Y, 3.2f, 3.2f, 0);
        Ell(g, Color.FromArgb(255, (int)(110 + 120 * glow), (int)(40 + 60 * glow)), tip.X, tip.Y, 1.3f, 1.3f, 0);
    }

    // ---------- personnage complet ----------
    static PointF FS(float o) => Pt(8.5f, -42f + o);
    static PointF BS(float o) => Pt(-8.5f, -42f + o);

    public static void DrawWorker(Graphics g, CharState st)
    {
        if (st.Pose == Pose.Nap) { DrawNap(g, st); return; }
        if (st.Pose == Pose.Lounge) { DrawLounging(g, st); return; }

        float sw = st.Pose == Pose.Sit ? 38 : 30;
        float sh = Math.Clamp(1 + st.JumpY / 30f, 0.6f, 1f);
        using (var b = new SolidBrush(Color.FromArgb(55, 0, 0, 0))) g.FillEllipse(b, -sw / 2 * sh, -3.5f * sh, sw * sh, 7 * sh);

        var saved = g.Save();
        g.TranslateTransform(0, st.JumpY);

        switch (st.Pose)
        {
            case Pose.Walk:
            {
                float p = st.WalkPhase;
                float sp = Math.Clamp(st.WalkSpeed, 0.2f, 1.8f);
                float oy = WalkBob(st);
                float swing = MathF.Cos(p);              // ≈ position du pied arrière : bras opposés aux jambes
                // il se penche un peu en avant quand il marche vite (pas quand il porte une icône à bout de bras)
                var lean = g.Save();
                if (!st.ArmsUp) g.RotateTransform(Math.Clamp(sp, 0, 1.4f) * 3.2f);
                if (st.ArmsUp) Arm(g, BS(oy), Pt(-13f, CarryHandsY + oy), 2.5f);
                else if (st.Sack)
                {
                    // le sac de gravats sur l'épaule arrière, tenu par le bras arrière (la caisse reste au chantier)
                    At(g, Pt(-17, -58 + oy), -24, 1, () => { g.ScaleTransform(1.5f, 1.5f); DrawSackShape(g); });
                    Arm(g, BS(oy), Pt(-11f, -51f + oy), -3);
                }
                else
                {
                    var bh = Pt(-13.5f - swing * 1.4f * sp, -27f + oy);
                    At(g, Pt(bh.X, bh.Y - 1), -swing * 6f * sp, 1, () => Toolbox(g, 0, 0, 22, 12));
                    Arm(g, BS(oy), bh, -2);
                }
                for (int i = 0; i < 2; i++)
                {
                    float hipX = i == 0 ? -5f : 5f;
                    float fx = hipX + GaitFoot(p + i * MathF.PI, sp, out float lift);
                    Leg(g, Pt(hipX, -18 + oy), fx, -lift);
                }
                Torso(g, oy);
                if (st.ArmsUp) Arm(g, FS(oy), Pt(16f, CarryHandsY + oy), -2.5f);
                Head(g, oy + MathF.Sin(p * 2 - 0.6f) * 0.25f * sp, st, false);
                if (!st.ArmsUp) Arm(g, FS(oy), Pt(10.5f + swing * 4.5f * sp, -28f + oy), 2);
                g.Restore(lean);
                break;
            }
            case Pose.Hammer:
            {
                float ph = st.HammerPhase;
                float oy = ph >= 0.6f && ph < 0.72f ? 1f : 0f;
                Toolbox(g, -27, -16, 22, 12);
                Arm(g, BS(oy), Pt(-12f, -27.5f + oy), -2);
                Leg(g, Pt(-5, -18 + oy), -7, 0);
                Leg(g, Pt(5, -18 + oy), 7, 0);
                Torso(g, oy);
                float ang = HammerAngle(ph);
                float a = ang * MathF.PI / 180f;
                var f = FS(oy);
                var hand = Pt(f.X + MathF.Cos(a) * 12f, f.Y + MathF.Sin(a) * 12f);
                bool behind = ang < -35f;
                if (behind) { Hammer(g, hand, ang); Arm(g, f, hand, 2.5f); }
                Head(g, oy, st, false);
                if (!behind) { Hammer(g, hand, ang); Arm(g, f, hand, 2.5f); }
                break;
            }
            case Pose.Sit:
            {
                const float oy = 2f;
                Toolbox(g, 0, -18, 28, 14, handle: false);
                Arm(g, BS(oy), Pt(-14f, -17.5f), -2);
                Limb(g, Overall, 8.4f, Pt(-3, -18 + oy), Pt(8, -17 + oy), Pt(9.3f, -8.5f));
                DrawBoot(g, 9, 0);
                Limb(g, Overall, 8.4f, Pt(3, -18 + oy), Pt(13, -17 + oy), Pt(14.3f, -8.5f));
                DrawBoot(g, 14, 0);
                Torso(g, oy);
                var hand = SitHand(st);
                bool atMouth = st.HandToMouth > 0.85f;
                Head(g, oy, st, atMouth);
                if (st.Prop == Prop.Cig)
                {
                    SitCig(st, out _, out var cb, out var tip);
                    Cigarette(g, cb, tip, st.CigGlow);
                    Arm(g, FS(oy), hand, 2.5f);
                }
                else
                {
                    SitMug(st, out var mc, out var tilt);
                    if (st.Prop == Prop.Sandwich) Sandwich(g, mc, tilt); else Mug(g, mc, tilt);
                    Arm(g, FS(oy), hand, 2.5f);
                }
                break;
            }
            case Pose.Sweep:
            {
                float s = MathF.Sin(st.SweepPhase);
                var tip = Pt(BroomTip.X + s * 7f, BroomTip.Y);
                var top = Pt(-5f - s * 2.5f, -42f);
                Leg(g, Pt(-5, -18), -6, 0);
                Leg(g, Pt(5, -18), 6, 0);
                Torso(g, 0);
                Head(g, 0, st, false);
                Broom(g, top, tip);
                Arm(g, BS(0), Lerp(top, tip, 0.2f), -2.5f);
                Arm(g, FS(0), Lerp(top, tip, 0.48f), 2.5f);
                break;
            }
            case Pose.Wipe:
            {
                float oy = MathF.Sin(st.Time * 2.2f) * 0.3f;
                Toolbox(g, -27, -16, 22, 12);
                Arm(g, BS(oy), Pt(-12f, -27.5f + oy), -2);
                Leg(g, Pt(-5, -18 + oy), -6, 0);
                Leg(g, Pt(5, -18 + oy), 7, 0);
                Torso(g, oy);
                Head(g, oy, st, false);
                var hand = WipeHand(st);
                hand = Pt(hand.X, hand.Y + oy);
                if (st.Rope) RopeCoil(g, hand, st.WipePhase); else Rag(g, hand, st.WipePhase);
                Arm(g, FS(oy), hand, 3f);
                break;
            }
            case Pose.Stretch:
            {
                const float oy = -1.5f;
                Toolbox(g, -27, -16, 22, 12);
                Leg(g, Pt(-5, -18 + oy), -5, 0);
                Leg(g, Pt(5, -18 + oy), 5, 0);
                Torso(g, oy);
                Arm(g, BS(oy), Pt(-17f, -80f), 2.5f);
                Arm(g, FS(oy), Pt(19f, -80f), -2.5f);
                Head(g, oy, st, false);
                break;
            }
            case Pose.Kick:
            {
                // caisse posée derrière lui, jambe d'appui, l'autre jambe qui arme puis shoote
                float k = st.KickPhase;
                float oy = -MathF.Max(0, k) * 1.5f;
                Toolbox(g, -27, -16, 22, 12);
                Arm(g, BS(oy), Pt(-19f - 4 * k, -36f + oy - 6 * MathF.Max(0, k)), 2.5f);
                Leg(g, Pt(-5, -18 + oy), -4, 0);
                float fx = k < 0 ? 5 + k * 15 : 5 + k * 18;
                float fy = k < 0 ? k * 7 : -k * 13;
                Leg(g, Pt(5, -18 + oy), fx, fy);
                Torso(g, oy);
                Head(g, oy, st, k > 0.5f);
                Arm(g, FS(oy), Pt(16f - 10 * MathF.Max(0, k), -34f + oy - 8 * MathF.Max(0, k)), -2.5f);
                break;
            }
            case Pose.Push: DrawPushing(g, st); break;
            case Pose.Dance: DrawDancing(g, st); break;
            case Pose.Blast: DrawBlasting(g, st); break;
            case Pose.Juggle: DrawJuggling(g, st); break;
            case Pose.Bicycle: DrawBicycle(g, st); break;
            default: // Stand, Thumbs, Surprise
            {
                float oy = st.Pose == Pose.Stand ? MathF.Sin(st.Time * 2.2f) * 0.5f : 0f;
                if (st.ArmsUp) Arm(g, BS(oy), Pt(-13f, CarryHandsY + oy), 2.5f);
                else
                {
                    var bh = st.Pose == Pose.Surprise ? Pt(-16f, -33f) : Pt(-13.5f, -27f + oy);
                    Toolbox(g, bh.X, bh.Y - 1, 22, 12);
                    Arm(g, BS(oy), bh, -2);
                }
                Leg(g, Pt(-5, -18 + oy), -5, 0);
                Leg(g, Pt(5, -18 + oy), 5, 0);
                Torso(g, oy);
                if (st.ArmsUp) Arm(g, FS(oy), Pt(16f, CarryHandsY + oy), -2.5f);
                Head(g, oy, st, false);
                if (st.ArmsUp) { }
                else if (st.Pose == Pose.Thumbs)
                {
                    var hand = Pt(21f, -47f);
                    Arm(g, FS(oy), hand, -3.5f, glove: false);
                    Limb(g, Glove, 3.4f, Pt(hand.X - 0.5f, hand.Y - 3f), Pt(hand.X - 0.5f, hand.Y - 8.5f));
                    Ell(g, Glove, hand.X, hand.Y, 4.6f, 4.6f);
                }
                else if (st.Pose == Pose.Surprise)
                    Arm(g, FS(oy), Pt(21f, -50f), -3);
                else if (st.Pose == Pose.Throw)
                    Arm(g, FS(oy), Pt(26f, -54f), -2.5f);
                else
                    Arm(g, FS(oy), Pt(10.5f, -28f + oy), 2);
                break;
            }
        }
        g.Restore(saved);
    }

    /// <summary>Sieste : assis par terre, adossé à sa caisse, jambes allongées, la tête qui pique du nez.</summary>
    static void DrawNap(Graphics g, CharState st)
    {
        using (var b = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillEllipse(b, -32, -4, 62, 8);
        float breath = MathF.Sin(st.Time * 1.6f);
        Toolbox(g, -19, -22, 22, 18);
        var pel = Pt(-2f, -9f);
        const float lean = -15f;
        float ra = lean * MathF.PI / 180f, cs = MathF.Cos(ra), sn = MathF.Sin(ra);
        PointF T(float x, float y) => Pt(pel.X + x * cs - y * sn, pel.Y + x * sn + y * cs);

        Limb(g, Overall, 8.4f, Pt(-4, -8), Pt(7, -6), Pt(16, -5));
        At(g, Pt(16, -5), -90, 1, () => DrawBoot(g, -0.3f, 8.5f));
        At(g, pel, lean, 1, () => Torso(g, 18 + breath * 0.4f));
        Limb(g, Overall, 8.4f, Pt(0, -9), Pt(11, -8), Pt(21, -7));
        At(g, Pt(21, -7), -90, 1, () => DrawBoot(g, -0.3f, 8.5f));
        Arm(g, T(-8.5f, -24), Pt(3f, -19f + breath * 0.5f), -3);
        var head = T(1, -42 + breath * 0.3f);
        At(g, head, lean + 22f, 1, () => Head(g, 60, st, false));
        Arm(g, T(8.5f, -24), Pt(7f, -21f + breath * 0.5f), 3);

        if (st.Snot > 0.05f)
        {
            float r = 1f + st.Snot * 4.5f;
            var c = Pt(NapNose.X + r * 0.6f, NapNose.Y + r * 0.3f);
            Ell(g, Color.FromArgb(120, 170, 220, 255), c.X, c.Y, r, r, 0);
            using (var p = P(Color.FromArgb(160, 90, 150, 210), 0.8f)) g.DrawEllipse(p, c.X - r, c.Y - r, r * 2, r * 2);
            Ell(g, Color.FromArgb(200, 255, 255, 255), c.X - r * 0.35f, c.Y - r * 0.35f, r * 0.25f, r * 0.25f, 0);
        }
    }

    static readonly PointF NapNose = new(5f, -42f);

    /// <summary>
    /// Allongé sur le dos dans le hamac, une main derrière la tête, l'autre sur le ventre.
    /// Origine = centre du corps, tête vers -x.
    /// </summary>
    static void DrawLounging(Graphics g, CharState st)
    {
        float breath = MathF.Sin(st.Time * 1.6f);
        var s = g.Save();
        g.RotateTransform(-80f);
        g.TranslateTransform(0, 40f);
        Arm(g, BS(0), Pt(-13f, -71f), -4f);
        Leg(g, Pt(-5, -18), -3, 0);
        Leg(g, Pt(5, -18), 5, 0);
        Torso(g, breath * 0.4f);
        Head(g, 0, st, false);
        Arm(g, FS(0), Pt(12f, -29f + breath * 0.5f), 2.5f);
        if (st.Snot > 0.05f)
        {
            float r = 1f + st.Snot * 4.5f;
            var c = Pt(18f + r * 0.6f, -57f + r * 0.3f);
            Ell(g, Color.FromArgb(120, 170, 220, 255), c.X, c.Y, r, r, 0);
            using (var p = P(Color.FromArgb(160, 90, 150, 210), 0.8f)) g.DrawEllipse(p, c.X - r, c.Y - r, r * 2, r * 2);
            Ell(g, Color.FromArgb(200, 255, 255, 255), c.X - r * 0.35f, c.Y - r * 0.35f, r * 0.25f, r * 0.25f, 0);
        }
        g.Restore(s);
    }

    // ---------- ragdoll ----------
    /// <summary>Dessine le pantin articulé. Points en unités locales (écran / échelle).</summary>
    public static void DrawRagdoll(Graphics g, PointF[] p, int f, CharState st, float ground)
    {
        var pel = p[Ragdoll.Pelvis];
        float h = ground - pel.Y;
        float k = Math.Clamp(1 - h / 160f, 0.25f, 1f);
        using (var b = new SolidBrush(Color.FromArgb((int)(55 * k), 0, 0, 0))) g.FillEllipse(b, pel.X - 17 * k, ground - 3.5f * k, 34 * k, 7 * k);

        float ang = Deg(pel, p[Ragdoll.Neck]) + 90f;
        float ra = ang * MathF.PI / 180f, cs = MathF.Cos(ra), sn = MathF.Sin(ra);
        PointF TF(float lx, float ly) { float x = lx * f, y = ly + 18; return Pt(pel.X + x * cs - y * sn, pel.Y + x * sn + y * cs); }

        var hB = p[Ragdoll.HandB];
        At(g, hB, Deg(hB, p[Ragdoll.Box]) - 90f, 1, () => Toolbox(g, 0, 0, 22, 12));
        Arm3(g, TF(-8.5f, -42), p[Ragdoll.ElbB], hB);
        RagLeg(g, TF(-5, -18), p[Ragdoll.KneeB], p[Ragdoll.FootB], f);
        RagLeg(g, TF(5, -18), p[Ragdoll.KneeF], p[Ragdoll.FootF], f);
        At(g, pel, ang, f, () => Torso(g, 18));
        At(g, p[Ragdoll.Head], Deg(p[Ragdoll.Neck], p[Ragdoll.Head]) + 90f, f, () => Head(g, 60, st, false));
        Arm3(g, TF(8.5f, -42), p[Ragdoll.ElbF], p[Ragdoll.HandF]);
    }

    static void RagLeg(Graphics g, PointF hip, PointF knee, PointF foot, int f)
    {
        Limb(g, Overall, 8.4f, hip, knee, foot);
        At(g, foot, Deg(knee, foot) - 90f, f, () => DrawBoot(g, -0.3f, 8.5f));
    }

    // ---------- petites étoiles ----------
    public static void Star(Graphics g, float x, float y, float r, float rot, Color c)
    {
        var pts = new PointF[8];
        for (int i = 0; i < 8; i++)
        {
            float a = rot + i * MathF.PI / 4f;
            float rr = i % 2 == 0 ? r : r * 0.32f;
            pts[i] = Pt(x + MathF.Cos(a) * rr, y + MathF.Sin(a) * rr);
        }
        using var b = new SolidBrush(c);
        g.FillPolygon(b, pts);
    }
}
