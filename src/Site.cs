using System.Drawing.Drawing2D;

namespace Ouvrier;

/// <summary>
/// Chantier posé sur une nouvelle icône : un plan bleu cache l'icône, un échafaudage l'entoure,
/// et l'icône se révèle de bas en haut au fil des coups de marteau.
/// </summary>
class Site : LayeredWindow, IWork
{
    readonly App app;
    public new readonly string Name;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float Progress { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float BuildTime { get; set; } = 14f;
    public bool Claimed;
    /// <summary>Le collègue venu donner un coup de main (de l'autre côté).</summary>
    public Worker Helper;

    int state; // 0 = en chantier, 1 = terminé, 2 = annulé
    float endT, time, missingT, shake;
    RectangleF last; bool hasRect;
    readonly Particles fx = new();
    readonly Random rnd = new();
    static Font font; static float fontS;

    public Site(App app, string name) { this.app = app; Name = name; }

    public bool Active => state == 0;
    public bool Finished => state != 0 && endT > 1.3f;

    public void Complete()
    {
        if (state != 0) return;
        state = 1; Progress = 1;
        if (hasRect) fx.Poof(last, app.Scale);
    }

    public void Cancel() { if (state == 0) state = 2; }
    public void Bump() { shake = 0.12f; }

    public void Tick(float dt)
    {
        time += dt;
        if (state != 0) endT += dt;
        shake = MathF.Max(0, shake - dt);
        if (app.GlyphOf(Name) is RectangleF r) { last = r; hasRect = true; missingT = 0; }
        else { missingT += dt; if (missingT > 4f) Cancel(); }
        fx.Update(dt);
    }

    public void Render()
    {
        if (!hasRect) return;
        float S = app.Scale;
        var G = last;
        float pad = 40 * S, top = 52 * S;
        int wx = (int)MathF.Floor(G.X - pad), wy = (int)MathF.Floor(G.Y - top);
        int w = (int)MathF.Ceiling(G.Width + pad * 2), h = (int)MathF.Ceiling(G.Height + top + pad);
        var g = Begin(w, h);
        g.TranslateTransform(-wx, -wy);

        float alpha = state == 0 ? 1 : MathF.Max(0, 1 - endT / 0.4f);
        if (alpha > 0)
        {
            var s = g.Save();
            if (shake > 0) g.TranslateTransform(((float)rnd.NextDouble() - 0.5f) * 2.2f * S, ((float)rnd.NextDouble() - 0.5f) * 1.6f * S);
            if (state != 0)
            {
                float sc = 1 + endT * 0.6f, cx = G.X + G.Width / 2, cy = G.Y + G.Height / 2;
                g.TranslateTransform(cx, cy); g.ScaleTransform(sc, sc); g.TranslateTransform(-cx, -cy);
            }
            string label = Progress <= 0.001f ? "En attente…" : $"{(int)(Progress * 100)} %";
            DrawSite(g, G, Progress, alpha, S, time, label, state == 0);
            g.Restore(s);
        }
        fx.Draw(g);
        End(g, wx, wy);
    }

    public static void DrawSite(Graphics g, RectangleF G, float progress, float a, float S, float time, string label, bool showCover)
    {
        // ---- plan bleu qui cache l'icône (se rétracte vers le haut) ----
        float coverH = G.Height * (1 - progress);
        if (showCover && coverH > 0.5f)
        {
            var s = g.Save();
            g.SetClip(new RectangleF(G.X - 2, G.Y - 2, G.Width + 4, coverH + 2));
            using (var path = Art.RoundRect(G.X, G.Y, G.Width, G.Height, 6 * S))
            using (var b = new SolidBrush(Art.A(Color.FromArgb(34, 96, 170), a)))
                g.FillPath(b, path);
            using (var gp = new Pen(Art.A(Color.FromArgb(80, 255, 255, 255), a), 1f))
            {
                for (float x = G.X + 6 * S; x < G.Right; x += 6 * S) g.DrawLine(gp, x, G.Y, x, G.Bottom);
                for (float y = G.Y + 6 * S; y < G.Bottom; y += 6 * S) g.DrawLine(gp, G.X, y, G.Right, y);
            }
            using (var dp = new Pen(Art.A(Color.White, a * 0.9f), 1.4f * S) { DashStyle = DashStyle.Dash })
            using (var ip = Art.RoundRect(G.X + 8 * S, G.Y + 8 * S, G.Width - 16 * S, G.Height - 16 * S, 5 * S))
            {
                g.DrawPath(dp, ip);
                g.DrawLine(dp, G.X + 8 * S, G.Y + 8 * S, G.Right - 8 * S, G.Bottom - 8 * S);
            }
            using (var op = new Pen(Art.A(Color.FromArgb(20, 50, 100), a), 1.5f * S))
            using (var path = Art.RoundRect(G.X, G.Y, G.Width, G.Height, 6 * S))
                g.DrawPath(op, path);
            g.Restore(s);

            if (progress > 0.001f)
            {
                float ey = G.Y + coverH;
                using var lp = new Pen(Art.A(Color.FromArgb(255, 220, 40), a), 2.2f * S);
                g.DrawLine(lp, G.X, ey, G.Right, ey);
                float sx = G.X + (MathF.Sin(time * 7f) * 0.5f + 0.5f) * G.Width;
                Art.Star(g, sx, ey, 4.5f * S, time * 4, Art.A(Color.White, a));
            }
        }

        // ---- échafaudage ----
        var wood = Art.A(Color.FromArgb(176, 112, 52), a);
        var woodDark = Art.A(Color.FromArgb(120, 72, 30), a);
        using (var ol = Art.P(Art.A(Art.Outline, a), 1.3f * S))
        using (var wb = new SolidBrush(wood))
        {
            void Plank(RectangleF r)
            {
                using var p = Art.RoundRect(r.X, r.Y, r.Width, r.Height, 1.2f * S);
                g.FillPath(wb, p); g.DrawPath(ol, p);
            }
            float pw = 4 * S;
            Plank(new RectangleF(G.X - 7 * S, G.Y - 10 * S, pw, G.Height + 18 * S));
            Plank(new RectangleF(G.Right + 3 * S, G.Y - 10 * S, pw, G.Height + 18 * S));
            using (var br = new Pen(woodDark, 1.6f * S))
            {
                g.DrawLine(br, G.X - 5 * S, G.Y - 4 * S, G.X - 13 * S, G.Bottom + 8 * S);
                g.DrawLine(br, G.Right + 5 * S, G.Y - 4 * S, G.Right + 13 * S, G.Bottom + 8 * S);
            }
            Plank(new RectangleF(G.X - 11 * S, G.Y - 11 * S, G.Width + 22 * S, 4.2f * S));
        }

        // ---- ruban de chantier ----
        var tape = new RectangleF(G.X - 12 * S, G.Bottom + 3 * S, G.Width + 24 * S, 5.5f * S);
        {
            var s = g.Save();
            using (var yb = new SolidBrush(Art.A(Color.FromArgb(255, 205, 0), a))) g.FillRectangle(yb, tape);
            g.SetClip(tape);
            using (var kb = new SolidBrush(Art.A(Color.FromArgb(30, 30, 30), a)))
                for (float x = tape.X - tape.Height; x < tape.Right; x += 7 * S)
                    g.FillPolygon(kb, new[] { new PointF(x, tape.Bottom), new PointF(x + 3.5f * S, tape.Bottom), new PointF(x + 3.5f * S + tape.Height, tape.Top), new PointF(x + tape.Height, tape.Top) });
            g.Restore(s);
            using var ol = new Pen(Art.A(Art.Outline, a), 1.1f * S);
            g.DrawRectangle(ol, tape.X, tape.Y, tape.Width, tape.Height);
        }

        // ---- barre de progression ----
        var bar = new RectangleF(G.X - 8 * S, G.Y - 24 * S, G.Width + 16 * S, 8 * S);
        using (var bg = Art.RoundRect(bar.X, bar.Y, bar.Width, bar.Height, 4 * S))
        {
            using (var b = new SolidBrush(Art.A(Color.FromArgb(210, 30, 30, 34), a))) g.FillPath(b, bg);
            if (progress > 0.001f)
            {
                var s = g.Save();
                g.SetClip(new RectangleF(bar.X, bar.Y, bar.Width * progress, bar.Height));
                using (var fb = new LinearGradientBrush(bar, Art.A(Color.FromArgb(150, 236, 80), a), Art.A(Color.FromArgb(70, 170, 40), a), LinearGradientMode.Vertical))
                    g.FillPath(fb, bg);
                g.Restore(s);
            }
            using var op = new Pen(Art.A(Art.Outline, a), 1.4f * S);
            g.DrawPath(op, bg);
        }

        // ---- libellé ----
        if (font == null || fontS != S) { font?.Dispose(); font = new Font("Segoe UI", 10f * S, FontStyle.Bold, GraphicsUnit.Pixel); fontS = S; }
        float pulse = progress <= 0.001f ? 0.6f + 0.4f * MathF.Sin(time * 5f) : 1f;
        using (var tp = new GraphicsPath())
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far })
        {
            tp.AddString(label, font.FontFamily, (int)font.Style, font.Size, new RectangleF(bar.X - 40 * S, bar.Y - 20 * S, bar.Width + 80 * S, 19 * S), sf);
            using (var op = new Pen(Art.A(Art.Outline, a * pulse), 3f * S) { LineJoin = LineJoin.Round }) g.DrawPath(op, tp);
            using (var tb = new SolidBrush(Art.A(Color.White, a * pulse))) g.FillPath(tb, tp);
        }
    }
}
