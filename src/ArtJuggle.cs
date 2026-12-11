namespace Ouvrier;

/// <summary>Jongles et retourné acrobatique.</summary>
static partial class Art
{
    /// <summary>Où le ballon touche le pied levé (repère local, regard vers +x).</summary>
    public static readonly PointF JuggleFoot = new(15f, -19f);
    /// <summary>Où le ballon touche le haut de la casquette.</summary>
    public static readonly PointF JuggleHead = new(3f, -82f);
    /// <summary>Durée du retourné (s) et moment où le pied frappe (fraction).</summary>
    public const float BicycleDur = 0.9f, BicycleStrike = 0.55f;

    static float Clamp01(float x) => Math.Clamp(x, 0f, 1f);

    /// <summary>Un pied d'appui, l'autre qui se lève pour faire rebondir le ballon, les bras écartés pour l'équilibre.</summary>
    static void DrawJuggling(Graphics g, CharState st)
    {
        float k = Clamp01(st.JuggleK);
        float oy = -k;
        Toolbox(g, -27, -16, 22, 12);
        Arm(g, BS(oy), Pt(-22f, -37f + oy - 3 * k), 3f);
        Leg(g, Pt(-5, -18 + oy), -4, 0);
        Leg(g, Pt(5, -18 + oy), 5 + 9 * k, -12 * k);
        Torso(g, oy);
        Head(g, oy, st, false);
        Arm(g, FS(oy), Pt(21f, -37f + oy - 3 * k), -3f);
    }

    /// <summary>Rotation du corps (degrés, autour du bassin) et hauteur du bassin pendant le retourné.</summary>
    static void BicycleFrame(float t, out float rot, out float lift)
    {
        rot = t < 0.15f ? -12 * Ease(t / 0.15f)
            : t < 0.55f ? -12 - 123 * Ease((t - 0.15f) / 0.4f)
            : t < 0.8f ? -135 + 45 * Ease((t - 0.55f) / 0.25f)
            : -90;
        if (t < 0.15f) lift = 3 * Ease(t / 0.15f);
        else if (t < 0.55f) lift = 3 - 51 * MathF.Sin((t - 0.15f) / 0.4f * MathF.PI / 2);
        else if (t < 0.8f) { float u = (t - 0.55f) / 0.25f; lift = -48 + 60 * u * u; }
        else lift = 12;
    }

    /// <summary>Les deux pieds dans le repère du corps : ciseau, la jambe arrière monte, puis la jambe avant frappe.</summary>
    static void BicycleLegs(float t, out PointF back, out PointF front)
    {
        float a = Ease(Clamp01((t - 0.15f) / 0.25f)), b = Ease(Clamp01((t - 0.38f) / 0.17f)), c = Ease(Clamp01((t - 0.62f) / 0.2f));
        back = Lerp(Lerp(Lerp(Pt(-4, 0), Pt(10, -30), a), Pt(3, -4), b), Pt(6, -1), c);
        front = Lerp(Lerp(Pt(5, 0), Pt(16, -33), b), Pt(11, -2), c);
    }

    /// <summary>Le pied qui frappe, dans le repère local (pieds au sol à l'origine, regard vers +x).</summary>
    public static PointF BicycleFoot(float t)
    {
        BicycleFrame(t, out float rot, out float lift);
        BicycleLegs(t, out _, out var f);
        var v = Rot(Pt(f.X + 2, f.Y - 5 + 18), rot);
        return Pt(v.X, -18 + lift + v.Y);
    }

    /// <summary>Il saute en arrière, bascule la tête en bas, frappe par-dessus sa tête… et retombe sur le dos.</summary>
    static void DrawBicycle(Graphics g, CharState st)
    {
        float t = Clamp01(st.Bicycle);
        BicycleFrame(t, out float rot, out float lift);
        BicycleLegs(t, out var bf, out var ff);
        float land = Ease(Clamp01((t - 0.7f) / 0.2f));
        Toolbox(g, -27, -16, 22, 12);
        var s = g.Save();
        g.TranslateTransform(0, -18 + lift);
        g.RotateTransform(rot);
        g.TranslateTransform(0, 18);
        Arm(g, BS(0), Lerp(Pt(-22f, -56f), Pt(-20f, -36f), land), 3f);
        Leg(g, Pt(-5, -18), bf.X, bf.Y);
        Leg(g, Pt(5, -18), ff.X, ff.Y);
        Torso(g, 0);
        Head(g, 0, st, false);
        Arm(g, FS(0), Lerp(Pt(21f, -54f), Pt(18f, -30f), land), -3f);
        g.Restore(s);
    }
}
