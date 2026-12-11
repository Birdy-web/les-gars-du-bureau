using System.Drawing.Drawing2D;

namespace Ouvrier;

/// <summary>Dessin de la benne à gravats (posée à côté de la corbeille), de son camion porte-benne et du sac de gravats.</summary>
static partial class Art
{
    static readonly Color SkipOrange = Color.FromArgb(236, 120, 28);
    static readonly Color SkipOrangeDark = Color.FromArgb(178, 82, 16);
    static readonly Color SkipOrangeLight = Color.FromArgb(255, 170, 84);
    static readonly Color Rubble = Color.FromArgb(150, 146, 140);
    static readonly Color RubbleDark = Color.FromArgb(104, 100, 96);
    static readonly Color Plank = Color.FromArgb(196, 140, 78);
    static readonly Color SackBrown = Color.FromArgb(204, 176, 120);
    static readonly Color SackDark = Color.FromArgb(150, 124, 78);
    static readonly Color CabBlue = Color.FromArgb(52, 112, 196);
    static readonly Color CabBlueDark = Color.FromArgb(30, 74, 140);
    static readonly Color Chassis = Color.FromArgb(58, 60, 66);

    /// <summary>Largeur du haut de la benne (unités locales) ; elle est posée au sol, origine au milieu du bas.</summary>
    public const float SkipTop = 66, SkipBottom = 50, SkipH = 28;

    /// <summary>
    /// La benne : <paramref name="fill"/> 0..1 (et un peu plus quand elle déborde). Origine au sol, au milieu.
    /// <paramref name="sign"/> : le panneau « BENNE PLEINE ».
    /// </summary>
    public static void DrawSkip(Graphics g, float fill, int seed, bool sign)
    {
        float tw = SkipTop / 2, bw = SkipBottom / 2;
        // le tas de gravats, derrière les bords
        if (fill > 0.02f) DrawRubble(g, fill, seed, tw);
        using (var body = new GraphicsPath())
        {
            body.AddPolygon(new[] { Pt(-tw, -SkipH), Pt(tw, -SkipH), Pt(bw, 0), Pt(-bw, 0) });
            using (var b = new LinearGradientBrush(new RectangleF(-tw, -SkipH, SkipTop, SkipH), SkipOrangeLight, SkipOrange, 90f)) g.FillPath(b, body);
            // nervures
            using (var rib = P(SkipOrangeDark, 2.2f))
                for (int i = -2; i <= 2; i++)
                {
                    float xt = i * tw / 3f, xb = i * bw / 3f;
                    g.DrawLine(rib, xt, -SkipH + 4, xb, -2);
                }
            using (var p = P(Outline, OW)) g.DrawPath(p, body);
        }
        // rebord renforcé et anneaux de levage
        Fill(g, SkipOrangeDark, RoundRect(-tw - 2, -SkipH - 3, SkipTop + 4, 5, 2), OW);
        Ell(g, Chassis, -tw + 3, -SkipH - 5, 2.6f, 2.6f, 1.2f);
        Ell(g, Chassis, tw - 3, -SkipH - 5, 2.6f, 2.6f, 1.2f);
        // patins
        Fill(g, Chassis, RoundRect(-bw + 2, -2.5f, 9, 3.5f, 1), 1.2f);
        Fill(g, Chassis, RoundRect(bw - 11, -2.5f, 9, 3.5f, 1), 1.2f);
        // bandes de signalisation
        using (var w = new SolidBrush(Color.FromArgb(240, 240, 236)))
        using (var r = new SolidBrush(Color.FromArgb(214, 40, 40)))
        {
            for (int i = 0; i < 3; i++)
            {
                g.FillRectangle(i % 2 == 0 ? r : w, -bw + 3 + i * 3.4f, -SkipH + 8, 3.4f, 8);
                g.FillRectangle(i % 2 == 0 ? r : w, bw - 3 - (i + 1) * 3.4f, -SkipH + 8, 3.4f, 8);
            }
        }
        if (sign) DrawFullSign(g, tw);
    }

    static void DrawRubble(Graphics g, float fill, int seed, float tw)
    {
        float h = 4 + Math.Clamp(fill, 0, 1.25f) * 18;
        var rnd = new Random(seed);
        // la butte
        using (var mound = new GraphicsPath())
        {
            mound.AddBezier(-tw + 3, -SkipH, -tw * 0.5f, -SkipH - h * 1.1f, tw * 0.4f, -SkipH - h * 1.2f, tw - 3, -SkipH);
            mound.CloseFigure();
            using var b = new SolidBrush(Color.FromArgb(132, 126, 118));
            g.FillPath(b, mound);
            using var p = P(Outline, 1.2f);
            g.DrawPath(p, mound);
        }
        // morceaux : pierres, planches, un vieux sac
        int n = 4 + (int)(Math.Clamp(fill, 0, 1.25f) * 9);
        for (int i = 0; i < n; i++)
        {
            float x = (float)(rnd.NextDouble() * 2 - 1) * (tw - 8);
            float top = -SkipH - h * (1 - (x / tw) * (x / tw)) * 0.95f;
            float y = top + (float)rnd.NextDouble() * h * 0.55f + 1;
            switch (rnd.Next(4))
            {
                case 0:
                    At(g, Pt(x, y), rnd.Next(-40, 40), 1, () => Fill(g, Plank, RoundRect(-7, -1.6f, 14, 3.2f, 1), 1.1f));
                    break;
                case 1:
                    Ell(g, RubbleDark, x, y, 3.6f, 2.8f, 1.1f);
                    break;
                default:
                    Poly(g, Rubble, 1.1f, Pt(x - 4, y + 2), Pt(x - 2, y - 3), Pt(x + 3, y - 2.5f), Pt(x + 4.5f, y + 2));
                    break;
            }
        }
        if (fill > 0.35f) At(g, Pt(tw * 0.35f, -SkipH - h * 0.55f), -18, 1, () => DrawSackShape(g));
        // ça déborde : un bout de planche qui dépasse, un caillou tombé à côté
        if (fill >= 1)
        {
            At(g, Pt(-tw + 2, -SkipH - 2), -32, 1, () => Fill(g, Plank, RoundRect(-11, -1.7f, 18, 3.4f, 1), 1.1f));
            Poly(g, Rubble, 1.1f, Pt(tw + 4, 0), Pt(tw + 6, -4), Pt(tw + 10, -3.5f), Pt(tw + 11, 0));
        }
    }

    static void DrawFullSign(Graphics g, float tw)
    {
        float x = tw + 18;
        Limb(g, Color.FromArgb(150, 104, 60), 2.4f, Pt(x, 0), Pt(x, -40));
        At(g, Pt(x, -46), -4, 1, () =>
        {
            Fill(g, Color.FromArgb(255, 226, 60), RoundRect(-21, -9, 42, 18, 2.5f), OW);
            using var f = new Font("Segoe UI", 5.6f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var tb = new SolidBrush(Color.FromArgb(40, 34, 30));
            g.DrawString("BENNE", f, tb, 0, -3.6f, sf);
            g.DrawString("PLEINE", f, tb, 0, 3.4f, sf);
        });
    }

    /// <summary>Sac de gravats (centré sur l'origine, ~14 de large).</summary>
    public static void DrawSackShape(Graphics g)
    {
        using (var path = new GraphicsPath())
        {
            path.AddBezier(-7, 5, -9, -1, -6, -6, -2, -6);
            path.AddLine(-2, -6, 2, -6);
            path.AddBezier(2, -6, 6, -6, 9, -1, 7, 5);
            path.AddBezier(7, 5, 3, 7.5f, -3, 7.5f, -7, 5);
            path.CloseFigure();
            using var b = new SolidBrush(SackBrown);
            g.FillPath(b, path);
            using var p = P(Outline, 1.3f);
            g.DrawPath(p, path);
        }
        // le nœud et un peu de poussière qui dépasse
        Ell(g, SackDark, 0, -7.5f, 2.6f, 1.6f, 1.1f);
        using var d = P(SackDark, 0.9f);
        g.DrawLine(d, -4, 1, -1, 2.4f);
        g.DrawLine(d, 1.5f, -1, 4, 0.6f);
    }

    /// <summary>
    /// Camion porte-benne, tourné vers +x (cabine devant). Origine au sol sous l'arrière du châssis.
    /// <paramref name="lift"/> 0..1 : la benne passe du sol (derrière le camion) au plateau ; <paramref name="skip"/> faux = pas de benne accrochée.
    /// </summary>
    public static void DrawTruck(Graphics g, float time, float wheel, float lift, bool skip, float fill, int seed, bool beacon)
    {
        // roues
        foreach (float wx in new[] { 20f, 94f })
        {
            Ell(g, Color.FromArgb(34, 34, 38), wx, -10, 10, 10, OW);
            Ell(g, Color.FromArgb(150, 152, 160), wx, -10, 4.5f, 4.5f, 1.1f);
            using var sp = P(Color.FromArgb(90, 92, 100), 1.3f);
            for (int i = 0; i < 3; i++)
            {
                float a = wheel + i * MathF.PI * 2 / 3;
                g.DrawLine(sp, wx, -10, wx + MathF.Cos(a) * 4.2f, -10 + MathF.Sin(a) * 4.2f);
            }
        }
        // châssis et plateau
        Fill(g, Chassis, RoundRect(-2, -24, 90, 8, 2), OW);
        Fill(g, Color.FromArgb(90, 92, 98), RoundRect(2, -28, 76, 5, 1.5f), 1.2f);
        // cabine
        using (var cab = new GraphicsPath())
        {
            cab.AddPolygon(new[] { Pt(82, -18), Pt(82, -56), Pt(102, -56), Pt(114, -40), Pt(116, -22), Pt(116, -18) });
            using var b = new LinearGradientBrush(new RectangleF(82, -56, 34, 38), Color.FromArgb(92, 152, 226), CabBlue, 90f);
            g.FillPath(b, cab);
            using var p = P(Outline, OW);
            g.DrawPath(p, cab);
        }
        Poly(g, Color.FromArgb(190, 226, 246), 1.2f, Pt(98, -52), Pt(103, -52), Pt(112, -40), Pt(98, -40));
        Fill(g, CabBlueDark, RoundRect(84, -38, 12, 2.4f, 1), 0);
        Ell(g, Color.FromArgb(255, 236, 160), 114, -25, 2, 2.6f, 1);
        Fill(g, Chassis, RoundRect(108, -20, 10, 4, 1.2f), 1.1f);
        // gyrophare
        float on = beacon ? 0.5f + 0.5f * MathF.Sin(time * 14) : 0;
        if (on > 0.05f) Ell(g, Color.FromArgb((int)(90 * on), 255, 170, 30), 92, -60, 7, 5, 0);
        Ell(g, Color.FromArgb(255, (int)(150 + 80 * on), 30), 92, -58.5f, 3, 2.6f, 1.1f);
        // bras de levage : pivot à l'arrière du plateau
        var pivot = Pt(6, -27);
        var c = SkipCenter(lift);
        float rot = SkipTilt(lift);
        var hook = Pt(c.X + MathF.Sin(rot * MathF.PI / 180) * (SkipH + 16), c.Y - (SkipH + 16) * MathF.Cos(rot * MathF.PI / 180));
        if (skip)
        {
            var s = g.Save();
            g.TranslateTransform(c.X, c.Y);
            g.RotateTransform(rot);
            DrawSkip(g, fill, seed, false);
            g.Restore(s);
            // chaînes
            using var ch = P(Color.FromArgb(70, 70, 76), 1.1f);
            float a = rot * MathF.PI / 180, ca = MathF.Cos(a), sa = MathF.Sin(a);
            foreach (float lx in new[] { -SkipTop / 2 + 3, SkipTop / 2 - 3 })
            {
                float ly = -SkipH - 5;
                g.DrawLine(ch, hook.X, hook.Y, c.X + lx * ca - ly * sa, c.Y + lx * sa + ly * ca);
            }
        }
        Limb(g, Color.FromArgb(244, 196, 40), 4.2f, pivot, Lerp(pivot, hook, 0.55f), hook);
        Ell(g, Chassis, pivot.X, pivot.Y, 3, 3, 1.1f);
        Ell(g, Chassis, hook.X, hook.Y, 2.2f, 2.2f, 1);
    }

    /// <summary>Où est la benne (milieu du bas, repère du camion) pendant la levée : du sol derrière le camion au plateau.</summary>
    public static PointF SkipCenter(float lift)
    {
        var pivot = Pt(6, -27);
        var p0 = Pt(-40, 0); var p1 = Pt(42, -28);
        float a0 = MathF.Atan2(p0.Y - pivot.Y, p0.X - pivot.X), a1 = MathF.Atan2(p1.Y - pivot.Y, p1.X - pivot.X) + MathF.PI * 2;
        float r0 = Dist(p0, pivot), r1 = Dist(p1, pivot);
        float k = Ease(lift), a = a0 + (a1 - a0) * k, r = r0 + (r1 - r0) * k;
        // au-dessus du pivot, la benne passe un peu plus haut (elle se balance au bout des chaînes)
        return Pt(pivot.X + MathF.Cos(a) * r, pivot.Y + MathF.Sin(a) * r);
    }

    static float SkipTilt(float lift) => MathF.Sin(Math.Clamp(lift, 0, 1) * MathF.PI) * -14f;
    static float Dist(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
