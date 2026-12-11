namespace Ouvrier;

/// <summary>Le rayon d'énergie : pose de charge et de tir, boule, faisceau.</summary>
static partial class Art
{
    /// <summary>Inclinaison du corps vers l'avant pendant le tir (degrés).</summary>
    public const float BlastLean = 4f;

    static float BlastLeanOf(CharState st) => st.BlastFire > 0 ? BlastLean : -8f * st.BlastCharge;

    static PointF Rot(PointF p, float deg)
    {
        float a = deg * MathF.PI / 180f, c = MathF.Cos(a), s = MathF.Sin(a);
        return Pt(p.X * c - p.Y * s, p.X * s + p.Y * c);
    }

    static PointF BlastHandRaw(CharState st)
    {
        if (st.BlastFire <= 0) return Pt(-18f, -36f);
        float a = st.BlastAim * MathF.PI / 180f;
        return Pt(8.5f + MathF.Cos(a) * 21f, -42f + MathF.Sin(a) * 21f);
    }

    /// <summary>Où sont ses mains jointes (repère local, regard vers +x) : là où naît la boule et le rayon.</summary>
    public static PointF BlastHand(CharState st) => Rot(BlastHandRaw(st), BlastLeanOf(st));

    /// <summary>Direction du tir (repère local, unitaire).</summary>
    public static PointF BlastDir(CharState st)
    {
        float a = (st.BlastAim + BlastLeanOf(st)) * MathF.PI / 180f;
        return Pt(MathF.Cos(a), MathF.Sin(a));
    }

    /// <summary>Jambes écartées, les mains jointes ramenées sur la hanche (charge) puis lancées devant lui (tir).</summary>
    static void DrawBlasting(Graphics g, CharState st)
    {
        float c = st.BlastCharge;
        bool fire = st.BlastFire > 0;
        float oy = fire ? 0 : MathF.Sin(st.Time * 45f) * 0.5f * c; // il tremble en chargeant
        Toolbox(g, -30, -16, 22, 12);
        var lean = g.Save();
        g.RotateTransform(BlastLeanOf(st));
        var hand = BlastHandRaw(st);
        hand = Pt(hand.X, hand.Y + oy);
        Arm(g, BS(oy), Pt(hand.X - 2f, hand.Y + 1.5f), fire ? -2f : 3f);
        Leg(g, Pt(-5, -18 + oy), -12, 0);
        Leg(g, Pt(5, -18 + oy), 12, 0);
        Torso(g, oy);
        Head(g, oy, st, !fire && !st.MouthO);
        Arm(g, FS(oy), hand, fire ? -2f : -3f);
        if (!fire && c > 0.02f) EnergyBall(g, hand, 2.5f + 8.5f * c, st.Time);
        g.Restore(lean);
    }

    /// <summary>Boule d'énergie : halo bleu, cœur blanc, qui palpite.</summary>
    public static void EnergyBall(Graphics g, PointF c, float r, float time)
    {
        float p = 1 + 0.12f * MathF.Sin(time * 38f);
        r *= p;
        using (var b = new SolidBrush(Color.FromArgb(60, 90, 170, 255))) g.FillEllipse(b, c.X - r * 1.9f, c.Y - r * 1.9f, r * 3.8f, r * 3.8f);
        using (var b = new SolidBrush(Color.FromArgb(120, 120, 200, 255))) g.FillEllipse(b, c.X - r * 1.35f, c.Y - r * 1.35f, r * 2.7f, r * 2.7f);
        using (var b = new SolidBrush(Color.FromArgb(220, 175, 228, 255))) g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
        using (var b = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) g.FillEllipse(b, c.X - r * 0.55f, c.Y - r * 0.55f, r * 1.1f, r * 1.1f);
    }

    /// <summary>Le faisceau, en coordonnées écran : de <paramref name="o"/> sur <paramref name="len"/> px dans la direction <paramref name="d"/>.</summary>
    /// <param name="k">0..1 : épaisseur (le rayon s'allume puis s'éteint).</param>
    public static void DrawBeam(Graphics g, PointF o, PointF d, float len, float s, float time, float k)
    {
        if (k <= 0.01f || len <= 1) return;
        var saved = g.Save();
        g.TranslateTransform(o.X, o.Y);
        g.RotateTransform(MathF.Atan2(d.Y, d.X) * 180f / MathF.PI);
        float w = 12 * s * k * (1 + 0.07f * MathF.Sin(time * 70f));
        var layers = new (Color C, float F)[]
        {
            (Color.FromArgb(55, 80, 160, 255), 2.1f),
            (Color.FromArgb(110, 110, 190, 255), 1.5f),
            (Color.FromArgb(210, 165, 222, 255), 1.0f),
            (Color.FromArgb(255, 255, 255, 255), 0.48f),
        };
        foreach (var (col, f) in layers)
        {
            float hw = w * f;
            using var b = new SolidBrush(col);
            // le faisceau s'élargit un peu vers le bout
            g.FillPolygon(b, new[] { Pt(0, -hw * 0.75f), Pt(len, -hw), Pt(len, hw), Pt(0, hw * 0.75f) });
            float tip = hw * 1.45f;
            g.FillEllipse(b, len - tip, -tip, tip * 2, tip * 2);
            float root = MathF.Min(hw * 1.15f, 13 * s);
            g.FillEllipse(b, -root, -root, root * 2, root * 2);
        }
        // filets d'énergie qui filent le long du rayon
        using (var p = P(Color.FromArgb((int)(170 * k), 255, 255, 255), 1.4f * s))
            for (int i = 0; i < 4; i++)
            {
                float x0 = (time * 1400 * s + i * len / 4) % MathF.Max(1, len);
                float y0 = MathF.Sin(time * 9 + i * 2.1f) * w * 0.85f;
                g.DrawLine(p, x0, y0, MathF.Min(len, x0 + 60 * s), y0);
            }
        g.Restore(saved);
    }
}
