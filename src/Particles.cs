namespace Ouvrier;

enum PK { Spark, Smoke, Dust, Star, Z, Drop, Spider, Note }

class Particle
{
    public PK K;
    public float X, Y, VX, VY, Life, Max, Size, Grow, Rot, VR, Grav, Alpha = 1, Drag = 1;
    public Color C;
}

/// <summary>Particules en coordonnées écran (étincelles, fumée, poussière, étoiles).</summary>
class Particles
{
    public readonly List<Particle> L = new();
    static readonly Random R = new();

    public static float Rnd(float a, float b) => a + (float)R.NextDouble() * (b - a);

    public void Add(Particle p) { p.Max = p.Life; L.Add(p); }

    public void Update(float dt)
    {
        for (int i = L.Count - 1; i >= 0; i--)
        {
            var p = L[i];
            p.Life -= dt;
            if (p.Life <= 0) { L.RemoveAt(i); continue; }
            p.VY += p.Grav * dt;
            if (p.Drag < 1) { float d = MathF.Pow(p.Drag, dt); p.VX *= d; p.VY *= d; }
            p.X += p.VX * dt;
            p.Y += p.VY * dt;
            p.Size = MathF.Max(0.1f, p.Size + p.Grow * dt);
            p.Rot += p.VR * dt;
        }
    }

    public void Draw(Graphics g)
    {
        foreach (var p in L)
        {
            float t = p.Life / p.Max; // 1 -> 0
            switch (p.K)
            {
                case PK.Spark:
                    using (var pen = Art.P(Art.A(p.C, MathF.Min(1, t * 1.5f)), p.Size))
                        g.DrawLine(pen, p.X, p.Y, p.X - p.VX * 0.03f, p.Y - p.VY * 0.03f);
                    break;
                case PK.Smoke:
                case PK.Dust:
                {
                    float fadeIn = MathF.Min(1, (1 - t) * 6f);
                    var c = Art.A(p.C, p.Alpha * t * fadeIn);
                    using var b = new SolidBrush(c);
                    g.FillEllipse(b, p.X - p.Size, p.Y - p.Size, p.Size * 2, p.Size * 2);
                    break;
                }
                case PK.Star:
                {
                    float tw = 0.65f + 0.35f * MathF.Sin(p.Rot * 3f);
                    Art.Star(g, p.X, p.Y, p.Size * tw * MathF.Min(1, t * 2f), p.Rot, Art.A(p.C, MathF.Min(1, t * 2f)));
                    break;
                }
                case PK.Z:
                {
                    float a = MathF.Min(1, t * 2f) * MathF.Min(1, (1 - t) * 5f);
                    using var path = new System.Drawing.Drawing2D.GraphicsPath();
                    path.AddString("Z", ZFont, (int)FontStyle.Bold, p.Size, new PointF(p.X + MathF.Sin(p.Rot) * p.Size * 0.4f, p.Y), StringFormat.GenericDefault);
                    using (var op = Art.P(Art.A(Art.Outline, a), p.Size * 0.16f)) g.DrawPath(op, path);
                    using (var b = new SolidBrush(Art.A(Color.White, a))) g.FillPath(b, path);
                    break;
                }
                case PK.Drop:
                {
                    using var b = new SolidBrush(Art.A(p.C, MathF.Min(1, t * 2)));
                    g.FillEllipse(b, p.X - p.Size, p.Y - p.Size, p.Size * 2, p.Size * 2);
                    break;
                }
                case PK.Spider:
                    DamageLook.DrawSpider(g, p.X, p.Y, p.Size, p.Rot, MathF.Min(1, t * 3));
                    break;
                case PK.Note:
                {
                    float a = MathF.Min(1, t * 2.5f) * MathF.Min(1, (1 - t) * 6f);
                    Art.Note(g, p.X + MathF.Sin(p.Rot) * p.Size * 0.8f, p.Y, p.Size, MathF.Sin(p.Rot * 0.7f) * 14f, Art.A(p.C, a));
                    break;
                }
            }
        }
    }

    static readonly FontFamily ZFont = new("Segoe UI");

    /// <summary>Une note de musique qui monte en ondulant (radio de chantier).</summary>
    public void Note(float x, float y, float s, Color c)
    {
        Add(new Particle { K = PK.Note, X = x, Y = y, VX = Rnd(-10, 10) * s, VY = -Rnd(26, 38) * s, Life = Rnd(1.3f, 1.9f), Size = Rnd(5f, 6.5f) * s, VR = Rnd(2.5f, 4f), C = c });
    }

    public void Zzz(float x, float y, float s)
    {
        Add(new Particle { K = PK.Z, X = x, Y = y, VX = 9 * s, VY = -16 * s, Life = 2.4f, Size = 7 * s, Grow = 4 * s, VR = 2.2f });
    }

    public void Steam(float x, float y, float s)
    {
        Add(new Particle
        {
            K = PK.Smoke, X = x + Rnd(-1.5f, 1.5f) * s, Y = y, VX = Rnd(-3, 3) * s, VY = -Rnd(14, 22) * s, Life = Rnd(0.9f, 1.4f),
            Size = 1.6f * s, Grow = 3.5f * s, Alpha = 0.4f, C = Color.White,
        });
    }

    public void SweepDust(float x, float y, int dir, float s, int n = 2, Color? c = null)
    {
        for (int i = 0; i < n; i++)
            Add(new Particle
            {
                K = PK.Dust, X = x + Rnd(-4, 4) * s, Y = y - Rnd(0, 3) * s, VX = dir * Rnd(20, 60) * s, VY = -Rnd(8, 30) * s, Drag = 0.2f,
                Life = Rnd(0.5f, 0.9f), Size = Rnd(1.8f, 3.2f) * s, Grow = 6 * s, Alpha = 0.55f, C = c ?? Color.FromArgb(196, 176, 140),
            });
    }

    /// <summary>Gouttelettes d'eau qui rebondissent (flaque, serpillière).</summary>
    public void Splash(float x, float y, float s)
    {
        for (int i = 0; i < 5; i++)
            Add(new Particle
            {
                K = PK.Drop, X = x + Rnd(-3, 3) * s, Y = y, VX = Rnd(-45, 45) * s, VY = -Rnd(25, 70) * s, Grav = 520 * s,
                Life = Rnd(0.25f, 0.4f), Size = Rnd(0.9f, 1.5f) * s, C = Color.FromArgb(120, 185, 245),
            });
    }

    /// <summary>Petites peluches qui s'échappent du chiffon.</summary>
    public void Fluff(float x, float y, float s, Color c)
    {
        Add(new Particle
        {
            K = PK.Dust, X = x + Rnd(-3, 3) * s, Y = y + Rnd(-3, 3) * s, VX = Rnd(-20, 20) * s, VY = Rnd(-6, 18) * s, Drag = 0.25f,
            Life = Rnd(0.5f, 0.9f), Size = Rnd(1.2f, 2.2f) * s, Grow = 3 * s, Alpha = 0.7f, C = c,
        });
    }

    /// <summary>L'araignée délogée détale.</summary>
    public void SpiderRun(float x, float y, int dir, float s)
    {
        Add(new Particle { K = PK.Spider, X = x, Y = y, VX = dir * 75 * s, Life = 2.2f, Size = 2.4f * s, VR = 28 });
    }

    // ----- effets prêts à l'emploi -----
    public void Sparks(float x, float y, int facing, float s)
    {
        for (int i = 0; i < 8; i++)
        {
            float a = Rnd(-170, -15) * MathF.PI / 180f;
            if (facing < 0) a = MathF.PI - a;
            float sp = Rnd(80, 230) * s;
            Add(new Particle
            {
                K = PK.Spark, X = x, Y = y, VX = MathF.Cos(a) * sp - facing * 30 * s, VY = MathF.Sin(a) * sp,
                Grav = 700 * s, Life = Rnd(0.2f, 0.45f), Size = 1.6f * s,
                C = R.Next(2) == 0 ? Color.FromArgb(255, 246, 140) : Color.FromArgb(255, 170, 40),
            });
        }
        Add(new Particle { K = PK.Star, X = x, Y = y, Life = 0.2f, Size = 7 * s, Rot = Rnd(0, 1), C = Color.White });
    }

    public void Twinkles(float x, float y, float radius, int n, float s)
    {
        for (int i = 0; i < n; i++)
            Add(new Particle
            {
                K = PK.Star, X = x + Rnd(-radius, radius), Y = y + Rnd(-radius, radius),
                VY = -Rnd(5, 25) * s, Life = Rnd(0.7f, 1.3f), Size = Rnd(3.5f, 7f) * s, Rot = Rnd(0, 6), VR = Rnd(2, 5),
                C = Color.FromArgb(255, 248, 170),
            });
    }

    public void Wisp(float x, float y, float s)
    {
        Add(new Particle
        {
            K = PK.Smoke, X = x, Y = y, VX = Rnd(-4, 4) * s, VY = -Rnd(16, 26) * s, Life = Rnd(1.3f, 1.9f),
            Size = 1.3f * s, Grow = 4f * s, Alpha = 0.28f, C = Color.FromArgb(225, 225, 230),
        });
    }

    public void Puff(float x, float y, int facing, float s)
    {
        for (int i = 0; i < 7; i++)
            Add(new Particle
            {
                K = PK.Smoke, X = x + facing * i * 1.5f * s, Y = y, VX = facing * Rnd(18, 45) * s, VY = -Rnd(8, 28) * s,
                Drag = 0.55f, Life = Rnd(1.6f, 2.5f), Size = Rnd(2.5f, 4f) * s, Grow = Rnd(7, 11) * s,
                Alpha = 0.55f, C = Color.FromArgb(232, 232, 236),
            });
    }

    public void Dust(float x, float y, float s)
    {
        Add(new Particle
        {
            K = PK.Dust, X = x + Rnd(-3, 3) * s, Y = y, VX = Rnd(-12, 12) * s, VY = -Rnd(5, 14) * s, Drag = 0.3f,
            Life = Rnd(0.4f, 0.6f), Size = 2.5f * s, Grow = 7 * s, Alpha = 0.45f, C = Color.FromArgb(205, 185, 150),
        });
    }

    public void Poof(RectangleF r, float s)
    {
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        for (int i = 0; i < 18; i++)
        {
            float a = Rnd(0, MathF.PI * 2), sp = Rnd(50, 140) * s;
            Add(new Particle
            {
                K = PK.Dust, X = cx + MathF.Cos(a) * r.Width * 0.3f, Y = cy + MathF.Sin(a) * r.Height * 0.3f,
                VX = MathF.Cos(a) * sp, VY = MathF.Sin(a) * sp - 20 * s, Drag = 0.08f,
                Life = Rnd(0.7f, 1.1f), Size = Rnd(6, 10) * s, Grow = 10 * s, Alpha = 0.9f, C = Color.FromArgb(240, 232, 214),
            });
        }
        Twinkles(cx, cy, r.Width * 0.6f, 9, s);
    }
}
