namespace Ouvrier;

/// <summary>
/// Pantin articulé en intégration de Verlet : 12 points reliés par des bâtons.
/// Coordonnées en pixels écran.
/// </summary>
class Ragdoll
{
    public const int Head = 0, Neck = 1, Pelvis = 2, ElbB = 3, HandB = 4, ElbF = 5, HandF = 6,
                     KneeB = 7, FootB = 8, KneeF = 9, FootF = 10, Box = 11, N = 12;

    // Pose debout (repère local de Art, pieds à l'origine, regard vers +x)
    static readonly PointF[] Rest =
    {
        new(1, -60), new(0, -44), new(0, -18), new(-10, -35), new(-13.5f, -27), new(10, -35), new(10.5f, -28),
        new(-5, -10), new(-5, -2), new(5, -10), new(5, -2), new(-13.5f, -14),
    };
    static readonly float[] Radius = { 15, 6, 9, 4, 4, 4, 4, 5, 5, 5, 5, 8 };
    static readonly (int A, int B)[] Links =
    {
        (Head, Neck), (Neck, Pelvis), (Head, Pelvis),
        (Neck, ElbB), (ElbB, HandB), (Neck, ElbF), (ElbF, HandF),
        (Pelvis, KneeB), (KneeB, FootB), (Pelvis, KneeF), (KneeF, FootF),
        (HandB, Box),
    };

    public readonly PointF[] P = new PointF[N], O = new PointF[N];
    readonly float[] len;
    readonly float s;
    public readonly int Facing;

    public int Pin = -1;
    public PointF PinTarget;
    PointF pinPrev;
    public float Ground;
    public RectangleF Walls;
    /// <summary>Plus forte vitesse d'impact au sol pendant la dernière mise à jour (px / sous-pas).</summary>
    public float Impact;
    public PointF ImpactAt;
    /// <summary>Mode « survolté » : rebonds presque sans perte sur tous les bords (0 = normal).</summary>
    public float Bouncy;
    /// <summary>Plus fort choc contre un bord (murs, plafond, sol) pendant la dernière mise à jour, en mode survolté.</summary>
    public float WallImpact;
    public PointF WallAt;

    /// <summary>Vitesse moyenne du pantin (px / sous-pas).</summary>
    public PointF Velocity
    {
        get
        {
            float x = 0, y = 0;
            for (int i = 0; i < N; i++) { x += P[i].X - O[i].X; y += P[i].Y - O[i].Y; }
            return new PointF(x / N, y / N);
        }
    }

    /// <summary>Ajoute une vitesse (px / sous-pas) à tout le pantin.</summary>
    public void Push(float vx, float vy)
    {
        for (int i = 0; i < N; i++) O[i] = new PointF(O[i].X - vx, O[i].Y - vy);
    }

    /// <param name="angleDeg">Rotation de la pose de départ autour des pieds (0 = debout).</param>
    public Ragdoll(PointF feet, int facing, float scale, RectangleF walls, float ground, float angleDeg = 0)
    {
        s = scale; Facing = facing; Walls = walls; Ground = ground;
        float ra = angleDeg * MathF.PI / 180f, cs = MathF.Cos(ra), sn = MathF.Sin(ra);
        for (int i = 0; i < N; i++)
        {
            float x = Rest[i].X * facing * s, y = Rest[i].Y * s;
            P[i] = O[i] = new PointF(feet.X + x * cs - y * sn, feet.Y + x * sn + y * cs);
        }
        len = Links.Select(l => Dist(Rest[l.A], Rest[l.B]) * s).ToArray();
    }

    static float Dist(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return MathF.Sqrt(dx * dx + dy * dy); }

    public int Nearest(PointF p)
    {
        int best = Neck; float bd = float.MaxValue;
        for (int i = 0; i < N; i++)
        {
            if (i == Box) continue;
            float d = Dist(P[i], p) - Radius[i] * s * 0.5f;
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    public void Grab(int index, PointF at) { Pin = index; PinTarget = pinPrev = at; }

    public void Release(float ground)
    {
        Pin = -1;
        Ground = ground;
        float max = 26 * s;
        for (int i = 0; i < N; i++)
        {
            float vx = P[i].X - O[i].X, vy = P[i].Y - O[i].Y, v = MathF.Sqrt(vx * vx + vy * vy);
            if (v > max) O[i] = new PointF(P[i].X - vx / v * max, P[i].Y - vy / v * max);
        }
    }

    public RectangleF Bounds
    {
        get
        {
            float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
            for (int i = 0; i < N; i++)
            {
                float rad = Radius[i] * s;
                l = MathF.Min(l, P[i].X - rad); r = MathF.Max(r, P[i].X + rad);
                t = MathF.Min(t, P[i].Y - rad); b = MathF.Max(b, P[i].Y + rad);
            }
            return RectangleF.FromLTRB(l, t, r, b);
        }
    }

    public float MaxSpeed
    {
        get
        {
            float m = 0;
            for (int i = 0; i < N; i++) m = MathF.Max(m, Dist(P[i], O[i]));
            return m;
        }
    }

    public void Step(float dt)
    {
        int n = Math.Clamp((int)MathF.Ceiling(dt * 120f), 1, 8);
        float h = dt / n, grav = 1600f * s * h * h;
        Impact = 0; WallImpact = 0;
        for (int k = 0; k < n; k++)
        {
            for (int i = 0; i < N; i++)
            {
                if (i == Pin) continue;
                float vx = (P[i].X - O[i].X) * 0.995f, vy = (P[i].Y - O[i].Y) * 0.995f;
                O[i] = P[i];
                P[i] = new PointF(P[i].X + vx, P[i].Y + vy + grav);
            }
            if (Pin >= 0)
            {
                float t = (k + 1f) / n;
                O[Pin] = P[Pin];
                P[Pin] = new PointF(pinPrev.X + (PinTarget.X - pinPrev.X) * t, pinPrev.Y + (PinTarget.Y - pinPrev.Y) * t);
            }
            for (int it = 0; it < 8; it++)
            {
                for (int j = 0; j < Links.Length; j++)
                {
                    var (a, b) = Links[j];
                    float dx = P[b].X - P[a].X, dy = P[b].Y - P[a].Y;
                    float d = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
                    float diff = (d - len[j]) / d;
                    float wa = a == Pin ? 0 : 0.5f, wb = b == Pin ? 0 : 0.5f;
                    if (wa + wb == 0) continue;
                    float norm = 1f / (wa + wb);
                    wa *= norm; wb *= norm;
                    P[a] = new PointF(P[a].X + dx * diff * wa, P[a].Y + dy * diff * wa);
                    P[b] = new PointF(P[b].X - dx * diff * wb, P[b].Y - dy * diff * wb);
                }
                Collide();
            }
        }
        pinPrev = PinTarget;
    }

    void Hit(float v, float x, float y)
    {
        if (v > WallImpact) { WallImpact = v; WallAt = new PointF(x, y); }
    }

    void Collide()
    {
        for (int i = 0; i < N; i++)
        {
            if (i == Pin) continue;
            float r = Radius[i] * s;
            var p = P[i]; var o = O[i];
            float vx = p.X - o.X, vy = p.Y - o.Y;
            if (Bouncy > 0)
            {
                // survolté : il rebondit comme une balle de caoutchouc sur les quatre bords
                float e = Bouncy;
                if (p.Y > Ground - r && vy > 0) { Hit(vy, p.X, Ground); p.Y = Ground - r; o.Y = p.Y + vy * e; }
                if (p.Y < Walls.Top + r && vy < 0) { Hit(-vy, p.X, Walls.Top); p.Y = Walls.Top + r; o.Y = p.Y + vy * e; }
                if (p.X < Walls.Left + r && vx < 0) { Hit(-vx, Walls.Left, p.Y); p.X = Walls.Left + r; o.X = p.X + vx * e; }
                if (p.X > Walls.Right - r && vx > 0) { Hit(vx, Walls.Right, p.Y); p.X = Walls.Right - r; o.X = p.X + vx * e; }
                P[i] = p; O[i] = o;
                continue;
            }
            if (p.Y > Ground - r)
            {
                if (vy > Impact) { Impact = vy; ImpactAt = new PointF(p.X, Ground); }
                p.Y = Ground - r; o.Y = p.Y + vy * 0.3f; o.X = p.X - vx * 0.72f;
            }
            if (p.Y < Walls.Top + r) { p.Y = Walls.Top + r; o.Y = p.Y + vy * 0.4f; }
            if (p.X < Walls.Left + r) { p.X = Walls.Left + r; o.X = p.X + vx * 0.45f; }
            if (p.X > Walls.Right - r) { p.X = Walls.Right - r; o.X = p.X + vx * 0.45f; }
            P[i] = p; O[i] = o;
        }
    }
}
