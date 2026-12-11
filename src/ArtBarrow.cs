using System.Drawing.Drawing2D;

namespace Ouvrier;

/// <summary>Dessin de la brouette, de la radio de chantier, et des poses « pousse » et « danse ».</summary>
static partial class Art
{
    static readonly Color TrayGreen = Color.FromArgb(58, 156, 84);
    static readonly Color TrayGreenDark = Color.FromArgb(34, 108, 58);
    static readonly Color TrayGreenLight = Color.FromArgb(132, 206, 136);
    static readonly Color HandleWood = Color.FromArgb(176, 112, 56);
    static readonly Color HandleWoodDark = Color.FromArgb(128, 78, 36);
    static readonly Color RadioYellow = Color.FromArgb(255, 192, 0);
    static readonly Color RadioYellowDark = Color.FromArgb(214, 146, 0);
    static readonly Color Lcd = Color.FromArgb(150, 214, 120);

    // ------------------------------------------------------------------ ouvrier qui pousse
    /// <summary>Penché sur les bras de la brouette, les deux mains sur les poignées (<see cref="CharState.PushHand"/>).</summary>
    static void DrawPushing(Graphics g, CharState st)
    {
        float p = st.WalkPhase;
        float oy = -MathF.Abs(MathF.Sin(p)) * 1.2f;
        for (int i = 0; i < 2; i++)
        {
            float ph = p + i * MathF.PI;
            float hipX = i == 0 ? -5f : 5f;
            float fx = hipX - 2 + MathF.Sin(ph) * 5f;
            float lift = MathF.Max(0, -MathF.Cos(ph)) * 3f;
            Leg(g, Pt(hipX, -18 + oy), fx, -lift);
        }
        // le haut du corps se penche vers l'avant autour des hanches
        const float lean = 11f;
        var hip = Pt(0, -18 + oy);
        float a = -lean * MathF.PI / 180, c = MathF.Cos(a), s = MathF.Sin(a);
        PointF Unlean(PointF q) => Pt(hip.X + (q.X - hip.X) * c - (q.Y - hip.Y) * s, hip.Y + (q.X - hip.X) * s + (q.Y - hip.Y) * c);
        var hand = Unlean(st.PushHand);
        var saved = g.Save();
        g.TranslateTransform(hip.X, hip.Y);
        g.RotateTransform(lean);
        g.TranslateTransform(-hip.X, -hip.Y);
        Arm(g, BS(oy), Pt(hand.X - 2.5f, hand.Y + 1.2f), 2f);
        Torso(g, oy);
        Head(g, oy, st, true);
        Arm(g, FS(oy), hand, 2f);
        g.Restore(saved);
    }

    // ------------------------------------------------------------------ ouvrier qui danse
    /// <summary>Il danse sur la radio : sur le temps il rebondit, la caisse posée derrière lui.</summary>
    static void DrawDancing(Graphics g, CharState st)
    {
        float k = st.DancePhase;                 // 0..1 entre deux temps
        float bounce = MathF.Abs(MathF.Sin(k * MathF.PI));
        bool odd = (int)(st.Time * 2) % 2 == 0;  // pas alterné (indépendant du tempo pour rester lisible)
        float oy = -bounce * 3.2f - st.DanceBeat * 1.2f;
        Toolbox(g, -28, -16, 22, 12);
        if (st.DanceStyle == 0)
        {
            // bras en l'air, en alternance, et petits pas
            float up = odd ? 1 : 0;
            Arm(g, BS(oy), up > 0 ? Pt(-15f, -78f + oy) : Pt(-19f, -44f + oy), up > 0 ? 2.5f : -2f);
            Leg(g, Pt(-5, -18 + oy), -6 + (odd ? -2 : 1), odd ? -bounce * 4 : 0);
            Leg(g, Pt(5, -18 + oy), 6 + (odd ? 1 : 2), odd ? 0 : -bounce * 4);
            Torso(g, oy);
            Head(g, oy, st, false);
            Arm(g, FS(oy), up > 0 ? Pt(19f, -44f + oy) : Pt(16f, -80f + oy), up > 0 ? 2f : -2.5f);
        }
        else
        {
            // le twist : genoux pliés, bassin qui roule, coudes sortis
            float tw = MathF.Sin((st.Time * 2 + k) * MathF.PI);
            Leg(g, Pt(-5, -18 + oy), -8 + tw * 2.5f, 0);
            Leg(g, Pt(5, -18 + oy), 8 + tw * 2.5f, 0);
            var saved = g.Save();
            g.TranslateTransform(0, -18 + oy);
            g.RotateTransform(tw * 7f);
            g.TranslateTransform(0, 18 - oy);
            Arm(g, BS(oy), Pt(-13f - tw * 4, -34f + oy), -5f);
            Torso(g, oy);
            Head(g, oy, st, false);
            Arm(g, FS(oy), Pt(14f - tw * 4, -36f + oy), 5f);
            g.Restore(saved);
        }
    }

    // ------------------------------------------------------------------ brouette
    /// <summary>
    /// La brouette (repère local : origine au sol sous l'axe de la roue, caisse et bras vers -x, roue vers +x).
    /// Elle bascule autour de l'axe de la roue (<see cref="Barrow.Tilt"/>).
    /// </summary>
    public static void DrawBarrow(Graphics g, Barrow v)
    {
        float xf = v.XF, xb = v.XB, ry = Barrow.RimY, by = Barrow.BedY, wr = Barrow.WheelR;
        var grip = v.Grip;

        // ombre (au sol, ne bascule pas)
        using (var b = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillEllipse(b, grip.X - 4, -4.5f, wr + 8 - grip.X, 9);

        var saved = g.Save();
        g.TranslateTransform(0, -wr);
        g.RotateTransform(v.Tilt);
        g.TranslateTransform(0, wr);

        // bras : celui du fond (plus sombre, un peu plus haut), puis le pied et la fourche
        var a0 = Pt(-4, -13);
        var g0 = Pt(grip.X - 7, grip.Y - 0.6f);
        Limb(g, HandleWoodDark, 3.4f, Pt(a0.X, a0.Y - 2.4f), Pt(g0.X, g0.Y - 2.4f));
        Limb(g, Graphite, 4.4f, Pt(grip.X + 7, grip.Y - 2.8f), Pt(g0.X, g0.Y - 2.4f));
        Limb(g, Graphite, 2.6f, Pt(xb + 15, by + 1), Pt(xb + 9, -1.5f));
        Limb(g, Graphite, 2.4f, Pt(xb + 3, -1.4f), Pt(xb + 14, -1.4f));
        Limb(g, Graphite, 2.6f, Pt(0, -wr), Pt(-13, by - 1));

        // caisse : bord avant évasé au-dessus de la roue, fond plat
        Poly(g, TrayGreen, OW, Pt(xb - 3, ry), Pt(xf + 7, ry), Pt(xf - 9, by), Pt(xb + 9, by));
        using (var b = new SolidBrush(TrayGreenDark))
            g.FillPolygon(b, new[] { Pt(xb + 9.5f, by - 0.9f), Pt(xf - 9.5f, by - 0.9f), Pt(xf - 7.5f, by - 4.5f), Pt(xb + 8f, by - 4.5f) });
        using (var b = new SolidBrush(Color.FromArgb(110, TrayGreenLight)))
            g.FillPolygon(b, new[] { Pt(xb + 1, ry + 3), Pt(xf + 2, ry + 3), Pt(xf + 0.5f, ry + 6.5f), Pt(xb + 2.5f, ry + 6.5f) });
        // rebord roulé
        Limb(g, MetalLight, 2.4f, Pt(xb - 4, ry), Pt(xf + 8, ry));
        // rivets et nom
        for (int i = 0; i < 3; i++) Ell(g, TrayGreenDark, xb + 8 + i * (xf - xb - 16) / 2, ry + 9, 1.1f, 1.1f, 0);
        float mid = (xf + xb) / 2;
        if (xf - xb > 40)
        {
            var s = g.Save();
            g.TranslateTransform(mid, (ry + by) / 2 + 2.5f);
            g.ScaleTransform(v.Facing, 1);
            using var f = new Font("Segoe UI", 8f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var tb = new SolidBrush(Color.FromArgb(225, 255, 255, 255));
            g.DrawString("FALCOM", f, tb, 0, 0, sf);
            g.Restore(s);
        }

        // bras du premier plan (par-dessus la caisse) et sa poignée
        Limb(g, HandleWood, 3.4f, a0, g0);
        Limb(g, Graphite, 4.4f, Pt(grip.X + 7, grip.Y - 0.4f), g0);
        g.Restore(saved);

        // roue (l'axe ne bouge pas quand elle bascule)
        BarrowWheel(g, 0, -wr, wr, v.Wheel);
    }

    static void BarrowWheel(Graphics g, float cx, float cy, float r, float rot)
    {
        Ell(g, Tyre, cx, cy, r, r, OW);
        using (var p = P(Color.FromArgb(78, 78, 82), 2f))
            for (int i = 0; i < 8; i++)
            {
                float a = rot + i * MathF.PI / 4;
                g.DrawLine(p, cx + MathF.Cos(a) * (r - 2.6f), cy + MathF.Sin(a) * (r - 2.6f), cx + MathF.Cos(a) * (r - 0.6f), cy + MathF.Sin(a) * (r - 0.6f));
            }
        Ell(g, BoxRed, cx, cy, r * 0.55f, r * 0.55f, 1.3f);
        using (var p = P(BoxDark, 1.1f))
            for (int i = 0; i < 3; i++)
            {
                float a = rot + i * MathF.PI * 2 / 3;
                g.DrawLine(p, cx, cy, cx + MathF.Cos(a) * r * 0.5f, cy + MathF.Sin(a) * r * 0.5f);
            }
        Ell(g, Metal, cx, cy, 1.9f, 1.9f, 1);
    }

    // ------------------------------------------------------------------ radio de chantier
    /// <summary>
    /// La radio de chantier (repère local : origine au milieu du bas, posée sur la barre des tâches).
    /// <paramref name="pump"/> (0..1) fait battre les haut-parleurs ; <paramref name="level"/> allume l'égaliseur.
    /// </summary>
    public static void DrawRadio(Graphics g, float time, float pump, float level, bool playing)
    {
        using (var b = new SolidBrush(Color.FromArgb(55, 0, 0, 0))) g.FillEllipse(b, -31, -3, 62, 6);
        var saved = g.Save();
        g.ScaleTransform(1 + pump * 0.035f, 1 - pump * 0.03f);

        // antenne télescopique
        Limb(g, Metal, 1.3f, Pt(17, -44), Pt(31, -74));
        Ell(g, Graphite, 31, -74, 1.9f, 1.9f, 1);
        // pieds
        Fill(g, Graphite, RoundRect(-23, -6, 11, 6, 1.6f), 1.2f);
        Fill(g, Graphite, RoundRect(12, -6, 11, 6, 1.6f), 1.2f);
        // corps jaune
        Fill(g, RadioYellow, RoundRect(-25, -46, 50, 42, 6));
        using (var b = new SolidBrush(RadioYellowDark)) g.FillRectangle(b, -23, -9, 46, 3);
        // façade
        Fill(g, Graphite, RoundRect(-21.5f, -41, 43, 31, 3.5f), 1.2f);
        // écran + égaliseur
        Fill(g, Lcd, RoundRect(-11, -39, 22, 7.5f, 1.6f), 1);
        using (var b = new SolidBrush(Color.FromArgb(40, 80, 40)))
            for (int i = 0; i < 6; i++)
            {
                float h = playing ? 1 + 4.6f * Math.Clamp(level * 1.6f * (0.55f + 0.45f * MathF.Abs(MathF.Sin(time * (5 + i * 1.7f) + i))), 0, 1) : 0.8f;
                g.FillRectangle(b, -9 + i * 3.4f, -32.5f - h, 2.2f, h);
            }
        // haut-parleurs
        foreach (float x in new[] { -11f, 11f })
        {
            float r = 8f + pump * 1.2f;
            Ell(g, GraphiteLight, x, -20.5f, r, r, 1.2f);
            Ell(g, Color.FromArgb(30, 30, 34), x, -20.5f, r * 0.68f, r * 0.68f, 0);
            Ell(g, Metal, x, -20.5f, 2f + pump * 0.6f, 2f + pump * 0.6f, 0);
        }
        // bouton et voyant
        Ell(g, Metal, 0, -12.5f, 2.2f, 2.2f, 1);
        Ell(g, playing ? Color.FromArgb(90, 230, 90) : Color.FromArgb(90, 110, 90), 18.5f, -12.5f, 1.4f, 1.4f, 0);
        // arceau de protection (et poignée)
        using (var po = P(Outline, 4.2f + OW * 2))
        using (var pc = P(Graphite, 4.2f))
        {
            var cage = new[] { Pt(-27.5f, -6), Pt(-27.5f, -45), Pt(-21, -52), Pt(21, -52), Pt(27.5f, -45), Pt(27.5f, -6) };
            g.DrawLines(po, cage);
            g.DrawLines(pc, cage);
        }
        using (var p = P(Color.FromArgb(90, 255, 255, 255), 1.1f)) g.DrawLine(p, -19, -51, 19, -51);
        g.Restore(saved);
    }

    /// <summary>Une note de musique (particule).</summary>
    public static void Note(Graphics g, float x, float y, float size, float rot, Color c)
    {
        var s = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(rot);
        float r = size * 0.42f;
        using (var po = P(A(Outline, c.A / 255f), size * 0.16f + 1.4f))
        using (var pc = P(c, size * 0.16f))
        {
            g.DrawLine(po, r * 0.9f, 0, r * 0.9f, -size * 1.3f);
            g.DrawLine(po, r * 0.9f, -size * 1.3f, r * 0.9f + size * 0.55f, -size * 0.85f);
            g.DrawLine(pc, r * 0.9f, 0, r * 0.9f, -size * 1.3f);
            g.DrawLine(pc, r * 0.9f, -size * 1.3f, r * 0.9f + size * 0.55f, -size * 0.85f);
        }
        using (var b = new SolidBrush(c)) g.FillEllipse(b, -r, -r * 0.75f, r * 2, r * 1.5f);
        using (var p = P(A(Outline, c.A / 255f), 1.1f)) g.DrawEllipse(p, -r, -r * 0.75f, r * 2, r * 1.5f);
        g.Restore(s);
    }
}
