using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace Ouvrier;

/// <summary>
/// L'assistant d'installation : le même exécutable, lancé sous le nom « …Setup.exe » (ou avec --setup).
/// Bienvenue et options → habiller l'équipe → installation, puis l'équipe arrive sur le bureau.
/// Tout se fait pour l'utilisateur courant (pas besoin des droits administrateur).
/// </summary>
partial class ChefForm
{
    readonly List<(NavItem Nav, Panel Page)> steps = new();
    int step;
    FlatButton back, next;
    Label status;
    StepDots dots;
    Hero endHero;
    bool installed, launchAtEnd = true;
    string installDir = Installer.CurrentDir ?? Installer.DefaultDir;
    bool optStart = Installer.CurrentDir == null || Installer.AutoStartOn, optStartMenu = Installer.CurrentDir == null || Installer.StartMenuOn, optDesktop = Installer.DesktopOn;

    public static void RunSetup(string snapDir = null, bool live = false)
    {
        using var app = new App(false, headless: true);
        using var f = new ChefForm(app, setup: true);
        if (snapDir == null) { Application.Run(f); return; }
        // une image par étape (vérification de la mise en page, rien n'est installé) ;
        // « live » : la vraie fenêtre à l'écran, capturée telle qu'elle s'affiche
        Directory.CreateDirectory(snapDir);
        f.snapshot = true;
        f.ShowInTaskbar = false;
        if (!live) { f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-5000, -5000); }
        f.Show();
        for (int i = 0; i < f.steps.Count; i++) { f.GoTo(i); SaveSnap(f, Path.Combine(snapDir, $"setup-{i + 1}.png"), live); }
        // l'écran de fin, tel qu'il apparaît une fois installé (rien n'est installé pour de vrai)
        f.installed = true; f.ShowDone(); f.GoTo(f.steps.Count - 1);
        SaveSnap(f, Path.Combine(snapDir, $"setup-{f.steps.Count + 1}-fin.png"), live);
        f.Close();
    }

    static void SaveSnap(Form f, string path, bool live)
    {
        for (int i = 0; i < 5; i++) { Application.DoEvents(); if (live) Thread.Sleep(60); }
        using var bmp = new Bitmap(f.Width, f.Height);
        if (live) { f.Activate(); Application.DoEvents(); Thread.Sleep(150); using var g = Graphics.FromImage(bmp); g.CopyFromScreen(f.Location, Point.Empty, f.Size); }
        else f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
        bmp.Save(path);
    }

    void BuildSetup()
    {
        Text = Installer.CurrentDir != null ? "Mettre à jour " + Brand.Name : "Installer " + Brand.Name;
        ClientSize = new Size(D(880), D(700));
        MaximizeBox = false;

        var side = new SidePanel { Dock = DockStyle.Left, Width = D(214), BackColor = Side, K = k };
        side.Controls.Add(new Label { Text = Brand.Name, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 13f), AutoSize = true, BackColor = Side, Location = new Point(D(20), D(34)) });
        side.Controls.Add(new Label { Text = (Installer.CurrentDir != null ? "Mise à jour" : "Installation") + "  v" + Installer.Version, ForeColor = Yellow, Font = new Font("Segoe UI", 10f), AutoSize = true, BackColor = Side, Location = new Point(D(21), D(60)) });
        side.Controls.Add(new Label
        {
            Text = "Tout reste sur ce PC. Seule la recherche de mises à jour contacte GitHub (et tu peux la couper).",
            ForeColor = Color.FromArgb(150, 157, 170), BackColor = Side, Font = fSmall, AutoSize = false, Bounds = new Rectangle(D(20), D(700 - 92), D(180), D(70)),
        });

        host = new Panel { Dock = DockStyle.Fill, BackColor = Paper };
        var bar = new Panel { Dock = DockStyle.Bottom, Height = D(68), BackColor = Paper };
        bar.Paint += (_, e) => { using var pen = new Pen(Line); e.Graphics.DrawLine(pen, 0, 0, bar.Width, 0); };
        dots = new StepDots { K = k, Size = new Size(D(80), D(20)), BackColor = Paper };
        status = new Label { Font = fBody, ForeColor = Muted, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Visible = false, BackColor = Paper };
        back = NewButton("Retour", () => GoTo(step - 1), D(110));
        next = NewButton("Suivant", Next, D(170));
        next.Primary = true;
        bar.Controls.AddRange(new Control[] { dots, status, back, next });
        // tout se place depuis la largeur réelle de la barre : rien ne se chevauche, quelle que soit l'échelle
        bar.Layout += (_, _) =>
        {
            int m = D(28), by = (bar.Height - D(36)) / 2;
            next.Bounds = new Rectangle(bar.ClientSize.Width - m - D(170), by, D(170), D(36));
            back.Bounds = new Rectangle(next.Left - D(10) - D(110), by, D(110), D(36));
            dots.Location = new Point(m, (bar.Height - dots.Height) / 2);
            int right = (back.Visible ? back.Left : next.Left) - D(16);
            status.Bounds = new Rectangle(m, by, Math.Max(0, right - m), D(36));
        };

        Controls.Add(host);
        Controls.Add(bar);
        Controls.Add(side);

        var pages = new (string Label, char Glyph, Panel Page)[]
        {
            ("Bienvenue", '', BuildWelcome()),
            ("L'équipe", '', BuildTeam("Habille-les et choisis leur caractère (modifiable plus tard).")),
            ("C'est parti", '', BuildFinish()),
        };
        int ny = D(108);
        foreach (var (label, glyph, page) in pages)
        {
            var nav = new NavItem { Text = label, Glyph = glyph, Bounds = new Rectangle(0, ny, D(214), D(46)), Font = fBold, K = k };
            int i = steps.Count;
            nav.Click += (_, _) => { if (!installed) GoTo(i); };
            side.Controls.Add(nav);
            page.Visible = false;
            host.Controls.Add(page);
            steps.Add((nav, page));
            ny += D(48);
        }
        dots.Count = steps.Count;
        FormClosing += (_, _) => { if (!snapshot) Look.SaveAll(); };
        GoTo(0);
    }

    void GoTo(int i)
    {
        step = Math.Clamp(i, 0, steps.Count - 1);
        for (int j = 0; j < steps.Count; j++) { steps[j].Nav.Selected = j == step; steps[j].Page.Visible = j == step; }
        back.Visible = step > 0 && !installed;
        bool last = step == steps.Count - 1;
        next.Text = installed ? "Terminer" : last ? (Installer.CurrentDir != null ? "Mettre à jour" : "Installer") : "Suivant";
        dots.Current = step;
        dots.Visible = !status.Visible;
        back.Parent?.PerformLayout();
        RefreshAll();
    }

    void Say(string text, Color c)
    {
        status.Text = text; status.ForeColor = c;
        status.Visible = true; dots.Visible = false;
        back.Parent.PerformLayout();
        Application.DoEvents();
    }

    void Next()
    {
        if (installed) { Finish(); return; }
        if (step < steps.Count - 1) { GoTo(step + 1); return; }
        next.Enabled = back.Enabled = false;
        Say("Installation en cours…", Muted);
        try
        {
            Look.SaveAll();
            app.Cfg.Save();
            Installer.Install(installDir, optStart, optStartMenu, optDesktop, s => Say(s, Muted));
            installed = true;
            ShowDone();
            next.Enabled = true;
            GoTo(step);
        }
        catch (Exception ex)
        {
            Say("Échec : " + ex.Message, Color.FromArgb(190, 40, 30));
            next.Enabled = back.Enabled = true;
        }
    }

    void ShowDone()
    {
        Say("C'est installé.", Color.FromArgb(40, 140, 70));
        endHero.Title = "C'est installé !";
        endHero.Sub = launchAtEnd ? "Clique sur Terminer : ils arrivent." : "Lance-les quand tu veux depuis le menu Démarrer.";
        endHero.Happy = true;
        endHero.Invalidate();
    }

    void Finish()
    {
        if (launchAtEnd && !snapshot) Installer.Launch(installDir);
        Close();
    }

    Panel BuildWelcome()
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Paper, AutoScroll = true };
        int y = D(24);
        var hero = new Hero
        {
            K = k, Bounds = new Rectangle(Left0, y, Inner, D(206)), BackColor = Paper,
            Title = Brand.Name, Sub = "Deux ouvriers débarquent sur ton bureau.", Teaser = "Ce qu'ils vont y fabriquer ? Surprise…",
            TitleFont = new Font("Segoe UI Semibold", 20f), SubFont = new Font("Segoe UI", 11f), TeaserFont = new Font("Segoe UI", 9.75f, FontStyle.Italic),
        };
        p.Controls.Add(hero);
        refreshers.Add(() => hero.Invalidate());
        y += D(206) + D(10);

        Section(p, "Installation", ref y);
        var change = NewButton("Changer…", () =>
        {
            using var dlg = new FolderBrowserDialog { Description = "Où installer " + Brand.Name + " ?", UseDescriptionForTitle = true, SelectedPath = Path.GetDirectoryName(installDir) };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            var d = dlg.SelectedPath;
            installDir = Path.GetFileName(d).Equals(Brand.Id, StringComparison.OrdinalIgnoreCase) ? d : Path.Combine(d, Brand.Id);
            RefreshAll();
        }, D(110));
        Row(p, ref y, "Dossier", installDir, change);
        var dirLabel = change.Parent.Controls.OfType<Label>().Last();
        refreshers.Add(() => dirLabel.Text = installDir);
        change.Enabled = Installer.CurrentDir == null;

        Row(p, ref y, "Démarrer avec Windows", "Ils arrivent tout seuls à chaque ouverture de session.", NewSwitch(optStart, on => optStart = on));
        Row(p, ref y, "Raccourci dans le menu Démarrer", "Pour les rappeler si tu les as renvoyés.", NewSwitch(optStartMenu, on => optStartMenu = on));
        Row(p, ref y, "Raccourci sur le bureau", "Une icône de plus sur le bureau.", NewSwitch(optDesktop, on => optDesktop = on));
        Row(p, ref y, "Mises à jour automatiques", "Les nouvelles versions s'installent toutes seules.", NewSwitch(app.Cfg.AutoUpdate, on => app.Cfg.AutoUpdate = on));
        return p;
    }

    Panel BuildFinish()
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Paper, AutoScroll = true };
        int y = D(24);
        endHero = new Hero
        {
            K = k, Bounds = new Rectangle(Left0, y, Inner, D(206)), BackColor = Paper,
            Title = "Prêts à embaucher ?", TitleFont = new Font("Segoe UI Semibold", 20f), SubFont = new Font("Segoe UI", 11f), TeaserFont = new Font("Segoe UI", 9.75f, FontStyle.Italic),
        };
        p.Controls.Add(endHero);
        y += D(206) + D(10);

        Section(p, "Récapitulatif", ref y);
        var card = new Card { Bounds = new Rectangle(Left0, y, Inner, D(118)), K = k };
        p.Controls.Add(card);
        var lines = new Label[3];
        for (int i = 0; i < 3; i++)
        {
            card.Controls.Add(new Label { Text = "", Font = new Font("Segoe MDL2 Assets", 10f), ForeColor = YellowDeep, BackColor = CardBg, AutoSize = true, Location = new Point(D(16), D(16 + i * 32)) });
            lines[i] = new Label { Font = fBody, ForeColor = Ink, BackColor = CardBg, AutoSize = false, AutoEllipsis = true, Bounds = new Rectangle(D(44), D(13 + i * 32), Inner - D(60), D(24)) };
            card.Controls.Add(lines[i]);
        }
        y += D(118) + D(10);
        Row(p, ref y, "Lancer l'équipe à la fin", "Ils arrivent dès que tu cliques sur Terminer.", NewSwitch(launchAtEnd, on => { launchAtEnd = on; if (installed) ShowDone(); }));

        refreshers.Add(() =>
        {
            bool two = app.Cfg.Crew >= 2;
            if (!installed) endHero.Sub = two ? $"{Look.Gege.Name} et {Look.Momo.Name} n'attendent que toi." : $"{Look.Gege.Name} n'attend que toi.";
            endHero.Solo = !two;
            endHero.Invalidate();
            lines[0].Text = "Sur le chantier : " + (two ? $"{Look.Gege.Name} et {Look.Momo.Name}" : $"{Look.Gege.Name} tout seul");
            lines[1].Text = "Dans " + installDir;
            var opts = new List<string>();
            if (optStart) opts.Add("démarre avec Windows");
            if (optStartMenu) opts.Add("menu Démarrer");
            if (optDesktop) opts.Add("raccourci sur le bureau");
            if (app.Cfg.AutoUpdate) opts.Add("mises à jour auto");
            lines[2].Text = opts.Count > 0 ? char.ToUpper(opts[0][0]) + string.Join(", ", opts)[1..] : "Aucune option";
        });
        return p;
    }

    /// <summary>Bandeau illustré : le bureau en fond, l'équipe au premier plan, un titre.</summary>
    class Hero : Painted
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string Title { get; set; }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string Sub { get; set; }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string Teaser { get; set; }
        public Font TitleFont, SubFont, TeaserFont;
        public bool Solo, Happy;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var path = Round(r, 12 * K);
            g.SetClip(path);
            using (var b = new LinearGradientBrush(r, Color.FromArgb(196, 224, 246), Color.FromArgb(236, 244, 250), 90f)) g.FillRectangle(b, r);
            // des « icônes » floues en fond : on devine un bureau
            var rnd = new Random(7);
            for (int i = 0; i < 9; i++)
            {
                float s = (34 + rnd.Next(10)) * K, x = Width * 0.42f + rnd.Next((int)(Width * 0.55f)), y2 = 18 * K + rnd.Next((int)(Height * 0.45f));
                using var ip = Round(new RectangleF(x, y2, s, s), 8 * K);
                using var ib = new SolidBrush(Color.FromArgb(46, 255, 255, 255));
                g.FillPath(ib, ip);
            }
            // sol + ruban de chantier
            float ground = Height - 30 * K;
            using (var b = new SolidBrush(Color.FromArgb(226, 214, 190))) g.FillRectangle(b, 0, ground, Width, Height - ground);
            float h = 9 * K;
            using (var yb = new SolidBrush(Yellow)) g.FillRectangle(yb, 0, ground, Width, h);
            using (var bb = new SolidBrush(Color.FromArgb(28, 28, 30)))
                for (float x = -h; x < Width + h; x += h * 2)
                    g.FillPolygon(bb, new[] { new PointF(x, ground + h), new PointF(x + h, ground), new PointF(x + h * 2, ground), new PointF(x + h, ground + h) });

            // l'équipe
            float sc = 1.42f * K, feet = ground + 3 * K;
            DrawGuy(g, Ouvrier.Look.Gege, Width - (Solo ? 150 : 210) * K, feet, sc, Happy ? new CharState { Pose = Pose.Thumbs, Wink = true } : new CharState { Pose = Pose.Stand, LookX = -0.6f });
            if (!Solo) DrawGuy(g, Ouvrier.Look.Momo, Width - 95 * K, feet, sc, Happy ? new CharState { Pose = Pose.Thumbs } : new CharState { Pose = Pose.Hammer, HammerPhase = 0.48f, LookX = -0.4f });
            g.ResetClip();
            using (var pen = new Pen(Line)) g.DrawPath(pen, path);

            // textes
            int tx = (int)(28 * K), tw = (int)(Width * 0.58f);
            int ty = (int)(38 * K);
            if (Title != null) { TextRenderer.DrawText(g, Title, TitleFont, new Rectangle(tx, ty, tw, (int)(44 * K)), Ink, TextFormatFlags.Left | TextFormatFlags.EndEllipsis); ty += (int)(48 * K); }
            if (Sub != null) { TextRenderer.DrawText(g, Sub, SubFont, new Rectangle(tx, ty, tw, (int)(46 * K)), Color.FromArgb(60, 66, 78), TextFormatFlags.Left | TextFormatFlags.WordBreak); ty += (int)(30 * K); }
            if (Teaser != null) TextRenderer.DrawText(g, Teaser, TeaserFont, new Rectangle(tx, ty, tw, (int)(24 * K)), Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        static void DrawGuy(Graphics g, Look look, float x, float feet, float sc, CharState st)
        {
            var s = g.Save();
            using (var b = new SolidBrush(Color.FromArgb(46, 0, 0, 0))) g.FillEllipse(b, x - 26 * sc / 1.42f, feet - 5 * sc / 1.42f, 52 * sc / 1.42f, 10 * sc / 1.42f);
            g.TranslateTransform(x, feet);
            g.ScaleTransform(sc, sc);
            Art.Use(look);
            try { Art.DrawWorker(g, st); }
            finally { Art.Use(Ouvrier.Look.Gege); g.Restore(s); }
        }
    }

    /// <summary>Petits points d'étape (le courant en jaune, allongé).</summary>
    class StepDots : Painted
    {
        int count, current;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public int Count { get => count; set { count = value; Invalidate(); } }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public int Current { get => current; set { current = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            float d = 8 * K, gap = 8 * K, x = 0, y = (Height - d) / 2;
            for (int i = 0; i < count; i++)
            {
                float w = i == current ? d * 3 : d;
                using var path = Round(new RectangleF(x, y, w, d), d / 2);
                using var b = new SolidBrush(i == current ? Yellow : i < current ? YellowDeep : Line);
                g.FillPath(b, path);
                x += w + gap;
            }
        }
    }
}

/// <summary>Copie, raccourcis, démarrage automatique, entrée « Applications installées », mise à jour, désinstallation.</summary>
static class Installer
{
    const string ExeName = Brand.Id + ".exe", AppName = Brand.Name;
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Brand.Id;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = Brand.Id;

    public static string Version => typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Brand.Id);
    static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
    static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

    public static bool StartMenuOn => File.Exists(StartMenuLink);
    public static bool DesktopOn => File.Exists(DesktopLink);
    public static bool AutoStartOn
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunName) != null; }
    }

    /// <summary>Dossier de l'installation existante (null si pas installé).</summary>
    public static string CurrentDir
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
            var d = k?.GetValue("InstallLocation") as string;
            return d != null && File.Exists(Path.Combine(d, ExeName)) ? d : null;
        }
    }

    /// <summary>Vrai si l'exécutable en cours est celui de l'installation (pas une version de développement).</summary>
    public static bool RunningInstalled =>
        CurrentDir is string d && string.Equals(Path.GetFullPath(Path.Combine(d, ExeName)), Path.GetFullPath(Environment.ProcessPath ?? ""), StringComparison.OrdinalIgnoreCase);

    public static void Install(string dir, bool autostart, bool startMenu, bool desktop, Action<string> say)
    {
        say("On renvoie l'équipe en place…");
        StopRunning();
        Brand.FinishMigration();
        say("Copie des fichiers…");
        Directory.CreateDirectory(dir);
        string exe = Path.Combine(dir, ExeName), self = Environment.ProcessPath;
        if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase))
        {
            // l'ancien exécutable peut mettre un instant à se libérer
            for (int i = 0; ; i++)
            {
                try { File.Copy(self, exe, true); break; }
                catch (IOException) when (i < 40) { Thread.Sleep(250); }
            }
        }
        say("Raccourcis…");
        if (startMenu) MakeLink(StartMenuLink, exe); else TryDelete(StartMenuLink);
        if (desktop) MakeLink(DesktopLink, exe); else TryDelete(DesktopLink);
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (autostart) run.SetValue(RunName, "\"" + exe + "\"");
            else run.DeleteValue(RunName, false);
            run.DeleteValue(Brand.LegacyId, false); // démarrage automatique de l'ancienne version
        }
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", Brand.Name);
            k.SetValue("DisplayIcon", exe + ",0");
            k.SetValue("InstallLocation", dir);
            k.SetValue("UninstallString", $"\"{exe}\" --uninstall");
            k.SetValue("QuietUninstallString", $"\"{exe}\" --uninstall --quiet");
            k.SetValue("URLInfoAbout", Updater.RepoUrl);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        }
    }

    /// <summary>Mise à jour sans fenêtre (lancée par l'appli elle-même) : mêmes options qu'avant, puis on relance l'équipe.</summary>
    public static void SilentUpdate()
    {
        var dir = CurrentDir;
        if (dir == null) return;
        try
        {
            Install(dir, AutoStartOn, StartMenuOn, DesktopOn, _ => { });
            Updater.Log($"mis à jour en v{Version}");
        }
        catch (Exception ex) { Updater.Log("échec de la mise à jour : " + ex.Message); }
        Launch(dir);
    }

    public static void Launch(string dir)
    {
        var exe = Path.Combine(dir, ExeName);
        if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir });
    }

    /// <summary>Demande à l'équipe déjà lancée de quitter proprement (elle repose ses icônes), et attend qu'elle soit partie.</summary>
    public static void StopRunning()
    {
        // la version actuelle, et l'ancienne (« Ouvrier Falcom ») si elle tourne encore
        foreach (var id in new[] { Brand.Id, Brand.LegacyId })
        {
            string mutex = @"Local\" + id;
            if (!Mutex.TryOpenExisting(mutex, out var m)) continue;
            m.Dispose();
            if (!EventWaitHandle.TryOpenExisting(@"Local\" + id + ".Quit", out var ev)) continue;
            ev.Set();
            for (int i = 0; i < 100 && Mutex.TryOpenExisting(mutex, out var m2); i++) { m2.Dispose(); Thread.Sleep(100); }
            ev.Reset(); // sinon la prochaine équipe repartirait aussitôt
            ev.Dispose();
        }
    }

    public static void Uninstall(bool quiet)
    {
        if (!quiet && MessageBox.Show(
                "Désinstaller " + Brand.Name + " ?\n\nLes icônes qu'ils ont déménagées seront remises à leur place d'origine.",
                "Désinstaller " + Brand.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        StopRunning();
        try { IconMover.RecoverGrid(); IconMover.UndoMoves(); IconMover.Close(); } catch { }
        TryDelete(StartMenuLink);
        TryDelete(DesktopLink);
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) run?.DeleteValue(RunName, false);
        string dir = CurrentDir ?? Path.GetDirectoryName(Environment.ProcessPath);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        try { Directory.Delete(Brand.DataDir, true); } catch { }
        Updater.Cleanup();
        // l'exécutable ne peut pas s'effacer lui-même : cmd le fait juste après (et retire le dossier s'il est vide)
        string exe = Path.Combine(dir, ExeName);
        if (File.Exists(exe))
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 >nul & del /f /q \"{exe}\" & rmdir \"{dir}\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        if (!quiet) MessageBox.Show(Brand.Name + " : c'est désinstallé. À bientôt sur le chantier !", Brand.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    static void MakeLink(string path, string target)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell");
        dynamic sh = Activator.CreateInstance(t);
        try
        {
            dynamic l = sh.CreateShortcut(path);
            l.TargetPath = target;
            l.WorkingDirectory = Path.GetDirectoryName(target);
            l.Description = Brand.Name;
            l.IconLocation = target + ",0";
            l.Save();
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sh); }
    }

    static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
}
