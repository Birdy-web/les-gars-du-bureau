using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Ouvrier;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Brand.MigrateData();
        // en cas de plantage : on remet les icônes en place et on note l'erreur
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Crash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.ExceptionObject as Exception);

        if (args.Contains("--update")) { Installer.SilentUpdate(); return; }
        if (args.Contains("--uninstall")) { Installer.Uninstall(args.Contains("--quiet")); return; }
        if (args.Length >= 2 && args[0] == "--setup-snap") { ChefForm.RunSetup(args[1], args.Contains("live")); return; }
        if (args.Length >= 2 && args[0] == "--make-icon") { MakeIco(args[1]); return; }
        // le même exécutable sert d'installateur quand il s'appelle « …Setup.exe »
        if (args.Contains("--setup") || Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").Contains("setup", StringComparison.OrdinalIgnoreCase))
        { ChefForm.RunSetup(); return; }
        if (args.Length >= 2 && args[0] == "--preview") { Preview(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--icons") { DumpIcons(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--movetest") { MoveTest(args[1]); return; }
        if (args.Length >= 1 && args[0] == "--undo") { IconMover.UndoMoves(); IconMover.Close(); return; }
        if (args.Length >= 2 && args[0] == "--chef") { using var a = new App(false, headless: true); ChefForm.Snapshot(a, args[1]); return; }
        if (args.Length >= 1 && args[0] == "--save-layout") { IconMover.SaveLayout(); IconMover.Close(); return; }
        if (args.Length >= 1 && args[0] == "--restore-layout") { IconMover.RestoreLayout(); IconMover.Close(); return; }
        if (args.Length >= 2 && args[0] == "--restore-dump") { RestoreDump(args[1]); IconMover.Close(); return; }

        if (args.Length >= 1 && args[0] == "--quit")
        {
            // demande à l'ouvrier déjà lancé de quitter proprement
            if (EventWaitHandle.TryOpenExisting(App.QuitEventName, out var ev)) { ev.Set(); ev.Dispose(); }
            return;
        }

        using var mutex = new Mutex(true, @"Local\" + Brand.Id, out bool first);
        if (!first) return;

        using var app = new App(demo: args.Contains("--demo"), forceTop: args.Contains("--top"));
        app.Test = args.FirstOrDefault(a => a.StartsWith("--test="))?[7..];
        app.TracePath = args.FirstOrDefault(a => a.StartsWith("--trace="))?[8..];
        Prof.On = app.TracePath != null;
        if (float.TryParse(args.FirstOrDefault(a => a.StartsWith("--quit="))?[7..], System.Globalization.CultureInfo.InvariantCulture, out var q)) app.QuitAfter = q;
        Application.Run();
    }

    /// <summary>Icône de l'exécutable (caisse à outils) en plusieurs tailles, images PNG dans un .ico.</summary>
    static void MakeIco(string path)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var pngs = sizes.Select(sz =>
        {
            using var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(1.12f * sz / 32f, 1.12f * sz / 32f);
                Art.Toolbox(g, 14.3f, 6f, 24f, 15f);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }).ToList();
        using var w = new BinaryWriter(File.Create(path));
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(pngs[i].Length); w.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var p in pngs) w.Write(p);
    }

    static void Crash(Exception ex)
    {
        try { IconMover.RestoreAll(); } catch { }
        try
        {
            var dir = Brand.DataDir;
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), $"{DateTime.Now:s}\n{ex}\n\n");
        }
        catch { }
        Environment.Exit(1);
    }


    static void MoveTest(string path)
    {
        var lines = new List<string>();
        DesktopIcons.TryRead(out var list, out _);
        lines.Add("canMove=" + IconMover.CanMove);
        var ic = list.FirstOrDefault();
        var h = IconHandle.Grab(ic);
        lines.Add("grab=" + (h != null) + " name=" + ic?.Name);
        if (h != null)
        {
            int idx = IconMover.Find(ic.Name, ic.Index);
            IconMover.TryGetPos(idx, out var p0); lines.Add("orig=" + p0);
            h.Offset(37, 13); Thread.Sleep(400);
            IconMover.TryGetPos(idx, out var p1); lines.Add("after +37,+13 => " + p1);
            DesktopIcons.TryRead(out var l2, out _); lines.Add("glyph now " + l2.First(x => x.Name == ic.Name).Glyph);
            h.Restore(); Thread.Sleep(300);
            IconMover.TryGetPos(idx, out var p2); lines.Add("restored => " + p2);
        }
        File.WriteAllLines(path, lines);
    }
    /// <summary>Remet les icônes aux places d'un fichier produit par --icons (outil de test).</summary>
    static void RestoreDump(string path)
    {
        if (!DesktopIcons.TryRead(out var list, out _)) return;
        var now = list.ToDictionary(i => i.Name, i => i, StringComparer.Ordinal);
        var moves = new List<(int I, Point P)>();
        foreach (var line in File.ReadAllLines(path).Skip(1))
        {
            var parts = line.Split(" | ");
            if (parts.Length < 3 || !now.TryGetValue(parts[0], out var ic)) continue;
            var m = System.Text.RegularExpressions.Regex.Match(parts[2], @"X=([-\d.]+),Y=([-\d.]+)");
            if (!m.Success) continue;
            float gx = float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            float gy = float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            int dx = (int)MathF.Round(gx - ic.Glyph.X), dy = (int)MathF.Round(gy - ic.Glyph.Y);
            if (dx == 0 && dy == 0) continue;
            int i = IconMover.Find(ic.Name, ic.Index);
            if (i >= 0 && IconMover.TryGetPos(i, out var p)) moves.Add((i, new Point(p.X + dx, p.Y + dy)));
        }
        IconMover.Acquire();
        foreach (var (i, p) in moves) IconMover.SetPos(i, p);
        IconMover.Release();
    }

    static void DumpIcons(string path)
    {
        bool ok = DesktopIcons.TryRead(out var list, out var lv);
        var lines = new List<string> { $"ok={ok} lv=0x{lv.ToInt64():X} dpi={Native.GetDpiForWindow(lv)} count={list.Count}" };
        foreach (var i in list) lines.Add($"{i.Name} | box={i.Box} | glyph={i.Glyph}");
        File.WriteAllLines(path, lines);
    }

    /// <summary>Planche de toutes les poses (pour vérifier le dessin sans lancer l'appli).</summary>
    static void Preview(string path)
    {
        const float sc = 3f;
        var poses = new List<(string, CharState)>
        {
            ("Debout", new CharState { Pose = Pose.Stand }),
            ("Marche 1", new CharState { Pose = Pose.Walk, WalkPhase = 0.6f }),
            ("Marche 2", new CharState { Pose = Pose.Walk, WalkPhase = 2.2f }),
            ("Marteau haut", new CharState { Pose = Pose.Hammer, HammerPhase = 0.48f, LookX = 0.6f }),
            ("Marteau frappe", new CharState { Pose = Pose.Hammer, HammerPhase = 0.65f, LookX = 0.6f }),
            ("Clope repos", new CharState { Pose = Pose.Sit, HandToMouth = 0, CigGlow = 0.4f }),
            ("Clope bouche", new CharState { Pose = Pose.Sit, HandToMouth = 1, CigGlow = 1f, EyesClosed = true }),
            ("Pouce", new CharState { Pose = Pose.Thumbs, Wink = true }),
            ("Surprise", new CharState { Pose = Pose.Surprise, MouthO = true }),
            ("Sieste", new CharState { Pose = Pose.Nap, EyesClosed = true, Snot = 0.8f }),
            ("Balai", new CharState { Pose = Pose.Sweep, SweepPhase = 0.8f }),
            ("Etirement", new CharState { Pose = Pose.Stretch, EyesClosed = true, MouthO = true }),
            ("Porte icone", new CharState { Pose = Pose.Walk, WalkPhase = 0.9f, ArmsUp = true }),
            ("Cafe", new CharState { Pose = Pose.Sit, Prop = Prop.Coffee, HandToMouth = 1, EyesClosed = true }),
            ("Tournis", new CharState { Pose = Pose.Stand, Dizzy = true }),
            ("Ragdoll", new CharState { Pose = Pose.Stand, Scared = true }),
            ("Chiffon", new CharState { Pose = Pose.Wipe, WipePhase = 0.8f, LookX = 0.5f }),
            ("Noeud", new CharState { Pose = Pose.Wipe, WipePhase = 2.4f, Rope = true, LookX = 0.5f }),
            ("Momo", new CharState { Pose = Pose.Stand }),
            ("Momo lance", new CharState { Pose = Pose.Throw }),
            ("Momo sandwich", new CharState { Pose = Pose.Sit, Prop = Prop.Sandwich, HandToMouth = 0.7f }),
            ("Momo surpris", new CharState { Pose = Pose.Surprise, MouthO = true }),
            ("Arme le pied", new CharState { Pose = Pose.Kick, KickPhase = -1 }),
            ("Shoote", new CharState { Pose = Pose.Kick, KickPhase = 1 }),
            ("Pousse", new CharState { Pose = Pose.Push, WalkPhase = 0.7f }),
            ("Danse 1", new CharState { Pose = Pose.Dance, DancePhase = 0.5f, DanceBeat = 0.6f, DanceStyle = 0 }),
            ("Momo danse", new CharState { Pose = Pose.Dance, DancePhase = 0.3f, Time = 0.6f, DanceStyle = 1 }),
        };
        var damages = new[] { WearKind.Dust, WearKind.Web, WearKind.Crack, WearKind.Leak, WearKind.Stain };
        int cw = (int)(100 * sc), ch = (int)(110 * sc);
        int cols = 5, rows = (poses.Count + 1 + damages.Length + cols - 1) / cols + 7; // + jongles, rayon, hamac, télescopique, brouette et radio, benne et camion, cycle de marche
        using var bmp = new Bitmap(cw * cols, ch * rows, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(70, 110, 150));
        using var f = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel);
        for (int i = 0; i < poses.Count; i++)
        {
            var (name, st) = poses[i];
            float x = (i % cols) * cw, y = (i / cols) * ch;
            g.DrawString(name, f, Brushes.White, x + 6, y + 4);
            var s = g.Save();
            g.TranslateTransform(x + cw / 2f - 10, y + ch - 20);
            g.ScaleTransform(sc, sc);
            Art.Use(name.StartsWith("Momo") ? Look.Momo : Look.Gege);
            if (name.StartsWith("Marteau") || st.Pose == Pose.Wipe)
            {
                // fausse icône pour caler le point d'impact
                float icon = 44;
                var r = new RectangleF(Art.HitPoint.X - 6, Art.HitPoint.Y - icon / 2, icon, icon);
                using var b = new SolidBrush(Color.FromArgb(120, 255, 255, 255));
                g.FillRectangle(b, r);
            }
            if (name == "Ragdoll")
            {
                var rd = new Ragdoll(new PointF(0, 0), 1, 1, new RectangleF(-5000, -5000, 10000, 10000), 9999);
                rd.Grab(Ragdoll.Neck, new PointF(0, -44));
                for (int k = 0; k < 40; k++) { rd.PinTarget = new PointF(k * 0.9f, -60 - k * 0.6f); rd.Step(1 / 60f); }
                Art.DrawRagdoll(g, rd.P, 1, st, 0);
                g.Restore(s);
                continue;
            }
            if (st.ArmsUp)
            {
                using var b = new SolidBrush(Color.FromArgb(160, 255, 255, 255));
                g.FillRectangle(b, -21.5f, Art.CarryHandsY - 2 - 43, 43, 43);
            }
            Art.DrawWorker(g, st);
            g.Restore(s);
            if (st.Pose == Pose.Sit)
            {
                Art.SitCig(st, out _, out _, out var tip);
                using var p = new Pen(Color.Lime, 1);
                g.DrawEllipse(p, x + cw / 2f - 10 + tip.X * sc - 3, y + ch - 20 + tip.Y * sc - 3, 6, 6);
            }
        }
        Art.Use(Look.Gege);
        // chantier
        {
            int i = poses.Count;
            float x = (i % cols) * cw, y = (i / cols) * ch;
            var G = new RectangleF(x + cw / 2f - 66, y + 120, 132, 132);
            using (var b = new SolidBrush(Color.FromArgb(230, 90, 60))) g.FillRectangle(b, G);
            Site.DrawSite(g, G, 0.45f, 1f, 2.75f, 0.3f, "45 %", true);
        }
        // dégâts (usure)
        for (int k = 0; k < damages.Length; k++)
        {
            int i = poses.Count + 1 + k;
            float x = (i % cols) * cw, y = (i / cols) * ch;
            g.DrawString(damages[k].ToString(), f, Brushes.White, x + 6, y + 4);
            var G = new RectangleF(x + cw / 2f - 60, y + 50, 120, 120);
            if (damages[k] != WearKind.Stain) FakeIcon(g, G, k);
            var look = new DamageLook(damages[k], 11 + k * 7) { Severity = 0.9f, Time = 1.2f, Puddle = 0.7f };
            if (damages[k] == WearKind.Leak)
            {
                look.Drips.Add(new Drip { Grow = 0.7f });
                look.Drips.Add(new Drip { Falling = true, Y = 55 });
                look.Ripples.Add(0.25f);
            }
            look.Paint(g, G, new PointF(x + cw / 2f, y + ch * 0.55f), sc);
        }
        // jongles : pied au repos, pied qui touche, coup de tête, puis le retourné acrobatique
        {
            float y = (rows - 7) * ch;
            g.DrawString("Jongles", f, Brushes.White, 6, y + 4);
            const float bs = 2.2f, ball = 40;
            float gy = y + ch - 24;
            var sts = new (CharState St, PointF? Ball)[]
            {
                (new CharState { Pose = Pose.Juggle, JuggleK = 0, LookX = -0.3f }, new PointF(Art.JuggleFoot.X, -150)),
                (new CharState { Pose = Pose.Juggle, JuggleK = 1, LookX = -0.3f }, Art.JuggleFoot),
                (new CharState { Pose = Pose.Juggle, JuggleK = 0, LookX = -0.3f, JumpY = -3 }, Art.JuggleHead),
                (new CharState { Pose = Pose.Bicycle, Bicycle = 0.15f }, null),
                (new CharState { Pose = Pose.Bicycle, Bicycle = 0.38f }, null),
                (new CharState { Pose = Pose.Bicycle, Bicycle = Art.BicycleStrike }, Art.BicycleFoot(Art.BicycleStrike)),
                (new CharState { Pose = Pose.Bicycle, Bicycle = 0.72f }, null),
                (new CharState { Pose = Pose.Bicycle, Bicycle = 1f, Dizzy = true }, null),
            };
            for (int k = 0; k < sts.Length; k++)
            {
                float x0 = 90 + k * 180;
                if (sts[k].Ball is PointF b)
                {
                    var c = new PointF(x0 + b.X * bs, gy + b.Y * bs - ball / 2);
                    FakeIcon(g, new RectangleF(c.X - ball / 2, c.Y - ball / 2, ball, ball), k);
                }
                var s = g.Save(); g.TranslateTransform(x0, gy); g.ScaleTransform(bs, bs);
                Art.DrawWorker(g, sts[k].St); g.Restore(s);
            }
        }
        // rayon : survolté (sourcils), charge à moitié, charge pleine, tir avec le faisceau
        {
            float y = (rows - 6) * ch;
            g.DrawString("Rayon", f, Brushes.White, 6, y + 4);
            const float bs = 2.4f;
            float gy = y + ch - 24;
            var sts = new[]
            {
                new CharState { Pose = Pose.Stand, Angry = true, MouthO = true },
                new CharState { Pose = Pose.Blast, BlastCharge = 0.5f, Angry = true, Time = 0.3f },
                new CharState { Pose = Pose.Blast, BlastCharge = 1f, Angry = true, MouthO = true, Time = 0.5f },
                new CharState { Pose = Pose.Blast, BlastCharge = 1f, BlastFire = 1, BlastAim = -20 - Art.BlastLean, Angry = true, MouthO = true, Time = 0.7f },
            };
            float[] xs = { 90, 260, 450, 680 };
            for (int k = 0; k < sts.Length; k++)
            {
                var s = g.Save(); g.TranslateTransform(xs[k], gy); g.ScaleTransform(bs, bs);
                Art.DrawWorker(g, sts[k]); g.Restore(s);
            }
            var last = sts[^1];
            var hand = Art.BlastHand(last); var d = Art.BlastDir(last);
            var o = new PointF(xs[^1] + (hand.X + d.X * 5) * bs, gy + (hand.Y + d.Y * 5) * bs);
            for (int k = 0; k < 3; k++) FakeIcon(g, new RectangleF(1050 + k * 150, gy - 230 - k * 40, 70, 70), k);
            Art.DrawBeam(g, o, d, 700, bs, 0.7f, 1);
            { var s2 = g.Save(); g.TranslateTransform(xs[^1], gy); g.ScaleTransform(bs, bs); Art.DrawWorker(g, last); g.Restore(s2); }
        }
        // hamac (tendu, avec l'ouvrier dedans) et hamac qui pend
        {
            float y = (rows - 5) * ch;
            g.DrawString("Hamac", f, Brushes.White, 6, y + 4);
            var GA = new RectangleF(60, y + 90, 132, 132);
            var GB = new RectangleF(GA.Right + 104 * sc, GA.Y, 132, 132);
            FakeIcon(g, GA, 0); FakeIcon(g, GB, 2);
            var h = new Hammock("a", "b") { Stage = HamStage.Full, Occupied = true, Load = 1 };
            PointF a = Hammock.AnchorA(GA), b = Hammock.AnchorB(GB);
            var ground = new PointF((GA.Right + GB.Left) / 2, GA.Top + GA.Height / 2 - Art.HitPoint.Y * sc);
            h.DrawBack(g, a, b, sc, ground, 1);
            var c = h.BodyCenter(a, b, sc);
            var s = g.Save();
            g.TranslateTransform(c.X, c.Y);
            g.ScaleTransform(sc, sc);
            Art.DrawWorker(g, new CharState { Pose = Pose.Lounge, EyesClosed = true, Snot = 0.7f });
            g.Restore(s);
            h.DrawFront(g, a, b, sc);

            var GC = new RectangleF(GB.Right + 220, GA.Y, 132, 132);
            FakeIcon(g, GC, 3);
            new Hammock("c", "d") { Stage = HamStage.Drape }.DrawBack(g, Hammock.AnchorA(GC), default, sc, null, 1);
        }
        // télescopique : à vide, chargé fourches levées, et dans l'autre sens
        {
            float y = (rows - 4) * ch;
            g.DrawString("Télescopique", f, Brushes.White, 6, y + 4);
            const float ts = 1.45f;
            var setups = new[] { (X: 380f, F: 1, Lift: 0f, Load: 0), (X: 870f, F: 1, Lift: 70f, Load: 3), (X: 1060f, F: -1, Lift: 16f, Load: 2) };
            foreach (var (tx, tf, lift, load) in setups)
            {
                var v = new Telehandler { S = ts, Facing = tf, Pos = new PointF(tx, y + ch - 24), Lift = lift, TineLen = 48 / ts + 10, Wheel = 0.4f, Time = 0.1f, Moving = true };
                Art.Use(tf > 0 ? Look.Gege : Look.Momo);
                v.Draw(g, new CharState { Pose = Pose.Stand });
                var b = v.LoadBottom();
                for (int k = 0; k < load; k++) FakeIcon(g, new RectangleF(b.X - 24, b.Y - 48 - k * 53, 48, 48), k);
            }
            Art.Use(Look.Gege);
        }
        // brouette : poussée avec trois icônes, à vide, basculée ; radio de chantier
        {
            float y = (rows - 3) * ch;
            g.DrawString("Brouette et radio", f, Brushes.White, 6, y + 4);
            const float bs = 2f;
            var setups = new[] { (X: 300f, F: 1, Tilt: 0f, Load: 3), (X: 500f, F: -1, Tilt: 0f, Load: 0), (X: 1150f, F: 1, Tilt: 38f, Load: 2) };
            foreach (var (bx, bf, tilt, load) in setups)
            {
                var v = Barrow.For(bs, 48, 48);
                v.Facing = bf; v.Pos = new PointF(bx, y + ch - 24); v.Tilt = tilt; v.Wheel = 0.5f;
                for (int k = 0; k < load; k++) { var c = v.Slot(k); FakeIcon(g, new RectangleF(c.X - 24, c.Y - 24, 48, 48), k); }
                v.Draw(g);
                Art.Use(bf > 0 ? Look.Gege : Look.Momo);
                var d = v.DriverSpot;
                var gp = v.ToScreen(v.Grip);
                var st = new CharState { Pose = Pose.Push, WalkPhase = 0.7f, PushHand = new PointF((gp.X - d.X) * bf / bs, (gp.Y - d.Y) / bs) };
                var s = g.Save();
                g.TranslateTransform(d.X, d.Y);
                g.ScaleTransform(bs * bf, bs);
                Art.DrawWorker(g, st);
                g.Restore(s);
            }
            Art.Use(Look.Gege);
            {
                var s = g.Save();
                g.TranslateTransform(1390, y + ch - 24);
                g.ScaleTransform(2.4f, 2.4f);
                Art.DrawRadio(g, 1.3f, 0.7f, 0.6f, true);
                g.Restore(s);
                for (int k = 0; k < 3; k++) Art.Note(g, 1360 + k * 34, y + ch - 190 - k * 22, 13, k * 10 - 10, Color.FromArgb(255, 214, 40));
            }
        }
        // benne : vide, à moitié, pleine (panneau) ; camion porte-benne : arrivée, benne à mi-levée, chargée
        {
            float y = (rows - 2) * ch;
            g.DrawString("Benne et camion", f, Brushes.White, 6, y + 4);
            const float ks = 2f;
            float gy = y + ch - 24;
            var fills = new[] { (X: 110f, F: 0f), (X: 290f, F: 0.6f), (X: 480f, F: 1.1f) };
            foreach (var (bx, fl) in fills)
            {
                var s = g.Save(); g.TranslateTransform(bx, gy); g.ScaleTransform(ks, ks);
                Art.DrawSkip(g, fl, 5, fl >= 1); g.Restore(s);
            }
            var trucks = new[] { (X: 860f, L: 0f, Sk: true), (X: 1150f, L: 0.55f, Sk: true), (X: 1440f, L: 1f, Sk: true) };
            foreach (var (tx, l, sk) in trucks)
            {
                var s = g.Save(); g.TranslateTransform(tx, gy); g.ScaleTransform(-ks * 0.85f, ks * 0.85f);
                Art.DrawTruck(g, 0.3f, 0.4f, l, sk, 0.9f, 5, true); g.Restore(s);
            }
        }
        // cycle de marche (8 images) et marche avec le sac de gravats
        {
            float y = (rows - 1) * ch;
            g.DrawString("Marche (cycle) + sac", f, Brushes.White, 6, y + 4);
            const float ws = 2.4f;
            for (int k = 0; k < 9; k++)
            {
                var st = new CharState { Pose = Pose.Walk, WalkPhase = k * MathF.PI / 4, WalkSpeed = 1, Sack = k == 8 };
                var s = g.Save(); g.TranslateTransform(80 + k * 160, y + ch - 24); g.ScaleTransform(ws, ws);
                Art.DrawWorker(g, st); g.Restore(s);
                using var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 1);
                g.DrawLine(pen, 40 + k * 160, y + ch - 24, 120 + k * 160, y + ch - 24);
            }
        }
        bmp.Save(path, ImageFormat.Png);
    }

    static void FakeIcon(Graphics g, RectangleF r, int k)
    {
        var cols = new[] { Color.FromArgb(255, 205, 90), Color.FromArgb(90, 170, 240), Color.FromArgb(120, 210, 120), Color.FromArgb(240, 120, 90), Color.FromArgb(200, 140, 230) };
        using var path = Art.RoundRect(r.X + 6, r.Y + 6, r.Width - 12, r.Height - 12, 14);
        using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(r, ControlPaint.Light(cols[k % cols.Length]), cols[k % cols.Length], 90f)) g.FillPath(b, path);
        using (var p = new Pen(Color.FromArgb(120, 0, 0, 0), 2)) g.DrawPath(p, path);
    }
}
