using System.Drawing.Drawing2D;

namespace Ouvrier;

/// <summary>Dessin du chariot télescopique (repère local : origine au sol sous l'avant du châssis, fourches vers +x).</summary>
static partial class Art
{
    static readonly Color TeleRed = Color.FromArgb(214, 38, 38);
    static readonly Color TeleRedDark = Color.FromArgb(158, 22, 22);
    static readonly Color TeleRedLight = Color.FromArgb(240, 96, 84);
    static readonly Color Graphite = Color.FromArgb(46, 48, 54);
    static readonly Color GraphiteLight = Color.FromArgb(86, 90, 100);
    static readonly Color Tyre = Color.FromArgb(32, 32, 34);
    static readonly Color Rim = Color.FromArgb(208, 210, 214);

    /// <summary>Le télescopique, conducteur compris (dessiné avec l'allure courante, voir <see cref="Use"/>).</summary>
    public static void DrawTelehandler(Graphics g, Telehandler v, CharState st)
    {
        var heel = v.HeelLocal;
        float tl = v.TineLen;

        // ombre
        using (var b = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillEllipse(b, -232, -5, 236 + tl * 0.3f, 10);

        // ---- flèche télescopique (derrière la cabine)
        var p0 = Pt(-182, -80);
        var bh = Pt(heel.X - 6, heel.Y - 24);
        float dx = bh.X - p0.X, dy = bh.Y - p0.Y, len = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
        var d = Pt(dx / len, dy / len);
        var n = Pt(-d.Y, d.X);
        float outer = MathF.Min(len, 172);
        var oEnd = Pt(p0.X + d.X * outer, p0.Y + d.Y * outer);
        // vérin de levage
        var c0 = Pt(-122, -44);
        var bp = Pt(p0.X + d.X * len * 0.42f + n.X * 9, p0.Y + d.Y * len * 0.42f + n.Y * 9);
        var cm = Lerp(c0, bp, 0.55f);
        Limb(g, Metal, 7.5f, c0, cm);
        Limb(g, MetalLight, 3.6f, cm, bp);
        // section intérieure, puis extérieure
        if (len > outer - 6) BoomBar(g, Pt(oEnd.X - d.X * 8, oEnd.Y - d.Y * 8), bh, n, 6.2f, 5.6f, GraphiteLight);
        BoomBar(g, Pt(p0.X - d.X * 6, p0.Y - d.Y * 6), oEnd, n, 9.5f, 7.8f, Graphite);
        using (var p = P(Color.FromArgb(120, 255, 255, 255), 1.2f))
            g.DrawLine(p, p0.X + n.X * -6 + d.X * 8, p0.Y + n.Y * -6 + d.Y * 8, oEnd.X + n.X * -5 - d.X * 4, oEnd.Y + n.Y * -5 - d.Y * 4);
        // nom sur la flèche (toujours lisible, même quand l'engin roule vers la gauche)
        // posé sur la partie visible de la flèche (devant la cabine)
        float lt = Math.Clamp((-52 - p0.X) / MathF.Max(1, d.X * outer), 0.5f, 0.8f);
        if (outer > 110 && p0.X + d.X * outer * lt > -66)
        {
            var mid = Pt(p0.X + d.X * outer * lt, p0.Y + d.Y * outer * lt);
            At(g, mid, MathF.Atan2(d.Y, d.X) * 180 / MathF.PI, 1, () =>
            {
                var s = g.Save();
                g.ScaleTransform(v.Facing, 1);
                using var f = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Pixel);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("FALCOM", f, Brushes.White, 0, 0.2f, sf);
                g.Restore(s);
            });
        }
        Ell(g, GraphiteLight, p0.X, p0.Y, 6, 6, 1.6f);
        Ell(g, Metal, p0.X, p0.Y, 2.4f, 2.4f, 0);

        // ---- tablier et fourches
        Fill(g, Graphite, RoundRect(heel.X - 6, heel.Y - 42, 6, 46, 1.5f), 1.6f);
        using (var p = P(GraphiteLight, 1.6f))
            for (int i = 0; i < 3; i++) g.DrawLine(p, heel.X - 6, heel.Y - 36 + i * 11, heel.X - 1, heel.Y - 36 + i * 11);
        Ell(g, GraphiteLight, bh.X, bh.Y, 4.5f, 4.5f, 1.4f);
        var tine = new GraphicsPath();
        tine.AddPolygon(new[] { Pt(heel.X - 3, heel.Y), Pt(heel.X + tl, heel.Y + 0.4f), Pt(heel.X + tl + 3, heel.Y + 2.6f), Pt(heel.X - 3, heel.Y + 4.5f) });
        Fill(g, Graphite, tine, 1.4f);

        // ---- châssis
        Poly(g, TeleRed, OW,
            Pt(-226, -28), Pt(-226, -70), Pt(-218, -84), Pt(-150, -84), Pt(-144, -54),
            Pt(-82, -54), Pt(-76, -62), Pt(-34, -62), Pt(-14, -50), Pt(-6, -36), Pt(-6, -26), Pt(-226, -26));
        using (var b = new SolidBrush(TeleRedLight)) g.FillRectangle(b, -218, -80, 60, 2.2f);
        Fill(g, Graphite, RoundRect(-220, -38, 210, 12, 3), 1.4f);
        // capot moteur : grille
        using (var p = P(TeleRedDark, 1.3f))
            for (int i = 0; i < 4; i++) g.DrawLine(p, -210 + i * 9, -76, -214 + i * 9, -58);
        // feux
        Fill(g, Color.FromArgb(255, 70, 60), RoundRect(-227, -66, 4, 9, 1.2f), 1);
        Fill(g, Color.FromArgb(255, 236, 140), RoundRect(-12, -52, 6, 5, 1.2f), 1);
        // pot d'échappement
        Limb(g, Graphite, 3.4f, Pt(-200, -84), Pt(-200, -97));
        // garde-boue
        using (var p = P(Outline, 7.5f + OW * 2)) { g.DrawArc(p, -197, -51, 54, 54, 190, 160); g.DrawArc(p, -77, -51, 54, 54, 190, 160); }
        using (var p = P(TeleRed, 7.5f)) { g.DrawArc(p, -197, -51, 54, 54, 190, 160); g.DrawArc(p, -77, -51, 54, 54, 190, 160); }

        // ---- roues
        Wheel(g, -170, -22, v.Wheel);
        Wheel(g, -50, -22, v.Wheel);

        // ---- cabine avec le conducteur
        var cab = RoundRect(-142, -124, 62, 90, 7);
        using (var b = new SolidBrush(Graphite)) g.FillPath(b, cab);
        using (var b = new SolidBrush(Color.FromArgb(178, 212, 232))) g.FillRectangle(b, -137, -118, 52, 52);
        {
            var s = g.Save();
            g.SetClip(new RectangleF(-140, -122, 58, 86));
            g.TranslateTransform(-113, -36);
            const float oy = 0;
            Torso(g, oy);
            Head(g, oy, st, false);
            Arm(g, FS(oy), Pt(22, -36), -2.5f);
            g.Restore(s);
        }
        Limb(g, Graphite, 2.6f, Pt(-91, -80), Pt(-86, -64)); // volant
        // vitre : reflet
        using (var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            g.FillPolygon(b, new[] { Pt(-130, -118), Pt(-118, -118), Pt(-137, -92), Pt(-137, -108) });
        using (var p = P(Graphite, 2.4f)) g.DrawLine(p, -111, -118, -111, -66);
        // bas de porte
        Fill(g, Graphite, RoundRect(-142, -66, 62, 32, 3), 0);
        using (var b = new SolidBrush(TeleRed)) g.FillRectangle(b, -138, -56, 54, 4);
        using (var p = P(Outline, OW)) g.DrawPath(p, cab);
        cab.Dispose();
        // rétroviseur
        Limb(g, Graphite, 1.6f, Pt(-80, -104), Pt(-73, -108));
        Fill(g, Graphite, RoundRect(-75, -116, 4, 10, 1), 1);
        // marchepied
        Limb(g, Graphite, 2, Pt(-132, -30), Pt(-120, -30));
        // gyrophare
        float flash = v.Moving ? 0.5f + 0.5f * MathF.Sin(v.Time * 14) : 0.15f;
        Fill(g, Graphite, RoundRect(-118, -128, 12, 4, 1), 1);
        Ell(g, Color.FromArgb(255, (int)(150 + 90 * flash), (int)(40 * flash)), -112, -130, 5, 4.5f, 1.4f);
        if (flash > 0.6f) Ell(g, Color.FromArgb((int)(110 * flash), 255, 190, 40), -112, -130, 11, 9, 0);
    }

    static void BoomBar(Graphics g, PointF a, PointF b, PointF n, float wa, float wb, Color c)
    {
        Poly(g, c, OW,
            Pt(a.X + n.X * wa, a.Y + n.Y * wa), Pt(b.X + n.X * wb, b.Y + n.Y * wb),
            Pt(b.X - n.X * wb, b.Y - n.Y * wb), Pt(a.X - n.X * wa, a.Y - n.Y * wa));
    }

    static void Wheel(Graphics g, float cx, float cy, float rot)
    {
        Ell(g, Tyre, cx, cy, 22, 22, OW);
        using (var p = P(Color.FromArgb(70, 70, 74), 3.2f))
            for (int i = 0; i < 12; i++)
            {
                float a = rot + i * MathF.PI / 6;
                g.DrawLine(p, cx + MathF.Cos(a) * 18.5f, cy + MathF.Sin(a) * 18.5f, cx + MathF.Cos(a) * 21f, cy + MathF.Sin(a) * 21f);
            }
        Ell(g, Rim, cx, cy, 12.5f, 12.5f, 1.4f);
        Ell(g, Color.FromArgb(170, 174, 180), cx, cy, 8.5f, 8.5f, 0);
        Ell(g, Graphite, cx, cy, 4.2f, 4.2f, 1);
        using var b = new SolidBrush(Graphite);
        for (int i = 0; i < 5; i++)
        {
            float a = rot + i * MathF.PI * 2 / 5;
            g.FillEllipse(b, cx + MathF.Cos(a) * 7f - 1.2f, cy + MathF.Sin(a) * 7f - 1.2f, 2.4f, 2.4f);
        }
    }
}
