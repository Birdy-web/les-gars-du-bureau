using System.Diagnostics;
using Microsoft.Win32;

namespace Ouvrier;

/// <summary>
/// L'assistant d'installation : le même exécutable, lancé sous le nom « …Setup.exe » (ou avec --setup).
/// Bienvenue et options → habiller Gégé et Momo → installation, puis l'équipe arrive sur le bureau.
/// Tout se fait pour l'utilisateur courant (pas besoin des droits administrateur).
/// </summary>
partial class ChefForm
{
    readonly List<(NavItem Nav, Panel Page)> steps = new();
    int step;
    FlatButton back, next;
    Label status;
    bool installed, launchAtEnd = true;
    string installDir = Installer.CurrentDir ?? Installer.DefaultDir;
    bool optStart = true, optStartMenu = true, optDesktop;

    public static void RunSetup(string snapDir = null)
    {
        using var app = new App(false, headless: true);
        using var f = new ChefForm(app, setup: true);
        if (snapDir == null) { Application.Run(f); return; }
        // une image par étape (vérification de la mise en page, rien n'est installé)
        Directory.CreateDirectory(snapDir);
        f.snapshot = true;
        f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-5000, -5000); f.ShowInTaskbar = false;
        f.Show();
        for (int i = 0; i < f.steps.Count; i++) { f.GoTo(i); SaveSnap(f, Path.Combine(snapDir, $"setup-{i + 1}.png")); }
        f.Close();
    }

    static void SaveSnap(Form f, string path)
    {
        for (int i = 0; i < 5; i++) Application.DoEvents();
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
        bmp.Save(path);
    }

    void BuildSetup()
    {
        Text = Installer.CurrentDir != null ? "Mettre à jour " + Brand.Name : "Installer " + Brand.Name;
        ClientSize = new Size(D(880), D(700));
        MaximizeBox = false;

        var side = new SidePanel { Dock = DockStyle.Left, Width = D(214), BackColor = Side, K = k };
        side.Controls.Add(new Label { Text = Brand.Name, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 13f), AutoSize = true, BackColor = Side, Location = new Point(D(20), D(34)) });
        side.Controls.Add(new Label { Text = "Installation  v" + Installer.Version, ForeColor = Yellow, Font = new Font("Segoe UI", 10f), AutoSize = true, BackColor = Side, Location = new Point(D(21), D(60)) });
        side.Controls.Add(new Label
        {
            Text = "Rien n'est envoyé nulle part : tout reste sur ce PC, dans ton dossier utilisateur.",
            ForeColor = Color.FromArgb(170, 176, 188), BackColor = Side, Font = fSmall, AutoSize = false, Bounds = new Rectangle(D(20), D(700 - 86), D(180), D(60)),
        });

        host = new Panel { Dock = DockStyle.Fill, BackColor = Paper };
        var bar = new Panel { Dock = DockStyle.Bottom, Height = D(66), BackColor = Paper };
        bar.Paint += (_, e) => { using var pen = new Pen(Line); e.Graphics.DrawLine(pen, 0, 0, bar.Width, 0); };
        status = new Label { Font = fSmall, ForeColor = Muted, AutoSize = false, Bounds = new Rectangle(D(28), D(14), D(360), D(40)), TextAlign = ContentAlignment.MiddleLeft };
        back = NewButton("Retour", () => GoTo(step - 1), D(110));
        next = NewButton("Suivant", Next, D(170));
        next.Primary = true;
        next.Location = new Point(D(880 - 214) - next.Width - D(28), D(16));
        back.Location = new Point(next.Left - back.Width - D(10), D(16));
        bar.Controls.AddRange(new Control[] { status, back, next });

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
        if (!installed) status.Text = $"Étape {step + 1} sur {steps.Count}";
        RefreshAll();
    }

    void Next()
    {
        if (installed) { Finish(); return; }
        if (step < steps.Count - 1) { GoTo(step + 1); return; }
        next.Enabled = back.Enabled = false;
        status.ForeColor = Muted;
        status.Text = "Installation en cours…";
        Application.DoEvents();
        try
        {
            Look.SaveAll();
            Installer.Install(installDir, optStart, optStartMenu, optDesktop, s => { status.Text = s; Application.DoEvents(); });
            installed = true;
            status.ForeColor = Color.FromArgb(40, 140, 70);
            status.Text = "C'est installé ! " + (launchAtEnd ? "Clique sur Terminer : l'équipe arrive." : "");
            RefreshAll();
            next.Enabled = true;
            GoTo(step);
        }
        catch (Exception ex)
        {
            status.ForeColor = Color.FromArgb(190, 40, 30);
            status.Text = "Échec : " + ex.Message;
            next.Enabled = back.Enabled = true;
        }
    }

    void Finish()
    {
        if (launchAtEnd) Installer.Launch(installDir);
        Close();
    }

    Panel BuildWelcome()
    {
        var p = NewPage("Bienvenue sur le chantier !", "Deux ouvriers vont s'installer sur ton bureau, entre le fond d'écran et tes fenêtres.", out int y);
        var card = new Card { Bounds = new Rectangle(Left0, y, Inner, D(150)), K = k };
        p.Controls.Add(card);
        var pv1 = new WorkerPreview { Bounds = new Rectangle(D(10), D(6), D(90), D(138)), K = k, Zoom = 0.42f, ShowHint = false, Look = Look.Gege, NameFont = fBold, HintFont = fSmall, BackColor = CardBg };
        var pv2 = new WorkerPreview { Bounds = new Rectangle(D(96), D(6), D(90), D(138)), K = k, Zoom = 0.42f, ShowHint = false, Look = Look.Momo, NameFont = fBold, HintFont = fSmall, BackColor = CardBg };
        card.Controls.Add(pv1); card.Controls.Add(pv2);
        var txt = new Label
        {
            Text = "Ils réparent tes icônes à coups de marteau, passent le balai, déménagent des raccourcis, font la sieste dans un hamac… "
                 + "et se chamaillent parfois.\n\nTes icônes déménagées sont notées : tu peux tout remettre en place à tout moment, "
                 + "et la désinstallation les remet aussi à leur place.",
            Font = fBody, ForeColor = Ink, BackColor = CardBg, AutoSize = false, Bounds = new Rectangle(D(200), D(14), Inner - D(216), D(124)),
        };
        card.Controls.Add(txt);
        y += D(166);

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

        Row(p, ref y, "Démarrer avec Windows", "L'équipe arrive toute seule à chaque ouverture de session.", NewSwitch(optStart, on => optStart = on));
        Row(p, ref y, "Raccourci dans le menu Démarrer", "Pour la relancer si tu l'as fermée.", NewSwitch(optStartMenu, on => optStartMenu = on));
        Row(p, ref y, "Raccourci sur le bureau", "Une icône de plus… que les ouvriers pourront déménager.", NewSwitch(optDesktop, on => optDesktop = on));
        return p;
    }

    Panel BuildFinish()
    {
        var p = NewPage("C'est parti", "Vérifie, puis lance l'installation.", out int y);
        var card = new Card { Bounds = new Rectangle(Left0, y, Inner, D(180)), K = k };
        p.Controls.Add(card);
        var pv1 = new WorkerPreview { Bounds = new Rectangle(D(10), D(8), D(110), D(166)), K = k, Zoom = 0.55f, ShowHint = false, Look = Look.Gege, NameFont = fBold, HintFont = fSmall, BackColor = CardBg };
        var pv2 = new WorkerPreview { Bounds = new Rectangle(D(120), D(8), D(110), D(166)), K = k, Zoom = 0.55f, ShowHint = false, Look = Look.Momo, NameFont = fBold, HintFont = fSmall, BackColor = CardBg };
        card.Controls.Add(pv1); card.Controls.Add(pv2);
        var sum = new Label { Font = fBody, ForeColor = Ink, BackColor = CardBg, AutoSize = false, Bounds = new Rectangle(D(246), D(16), Inner - D(262), D(150)) };
        card.Controls.Add(sum);
        refreshers.Add(() =>
        {
            pv1.Look = Look.Gege; pv2.Look = Look.Momo;
            pv2.Away = app.Cfg.Crew < 2;
            var crew = app.Cfg.Crew >= 2 ? $"{Look.Gege.Name} et {Look.Momo.Name}" : $"{Look.Gege.Name} tout seul ({Look.Momo.Name} reste au dépôt)";
            var opts = new List<string>();
            if (optStart) opts.Add("démarre avec Windows");
            if (optStartMenu) opts.Add("menu Démarrer");
            if (optDesktop) opts.Add("raccourci sur le bureau");
            sum.Text = $"Sur le chantier : {crew}.\n\nDossier : {installDir}\n\nOptions : {(opts.Count > 0 ? string.Join(", ", opts) : "aucune")}.";
            pv1.Invalidate(); pv2.Invalidate();
        });
        y += D(196);
        Row(p, ref y, "Lancer l'équipe à la fin", "Ils arrivent sur le bureau dès que tu cliques sur Terminer.", NewSwitch(launchAtEnd, on => launchAtEnd = on));
        Text2(p, "Après l'installation : clic droit sur la caisse à outils (près de l'horloge) pour donner des missions, "
               + "changer leur tenue, régler l'appli ou lire le rapport de chantier.", Left0, y + D(4), fSmall, Muted, Inner);
        return p;
    }
}

/// <summary>Copie, raccourcis, démarrage automatique, entrée « Applications installées », désinstallation.</summary>
static class Installer
{
    const string ExeName = Brand.Id + ".exe", AppName = Brand.Name;
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Brand.Id;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = Brand.Id;

    public static string Version => typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Brand.Id);
    static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
    static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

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

    public static void Install(string dir, bool autostart, bool startMenu, bool desktop, Action<string> say)
    {
        say("On arrête l'équipe en place…");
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
                catch (IOException) when (i < 20) { Thread.Sleep(250); }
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
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        }
    }

    public static void Launch(string dir)
    {
        var exe = Path.Combine(dir, ExeName);
        if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir });
    }

    /// <summary>Demande à l'ouvrier déjà lancé de quitter proprement (il repose ses icônes), et attend qu'il soit parti.</summary>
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
            for (int i = 0; i < 60 && Mutex.TryOpenExisting(mutex, out var m2); i++) { m2.Dispose(); Thread.Sleep(100); }
            ev.Reset(); // sinon la prochaine équipe repartirait aussitôt
            ev.Dispose();
        }
    }

    public static void Uninstall(bool quiet)
    {
        if (!quiet && MessageBox.Show(
                "Désinstaller " + Brand.Name + " ?\n\nLes icônes que les ouvriers ont déménagées seront remises à leur place d'origine.",
                "Désinstaller " + Brand.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        StopRunning();
        try { IconMover.RecoverGrid(); IconMover.UndoMoves(); IconMover.Close(); } catch { }
        TryDelete(StartMenuLink);
        TryDelete(DesktopLink);
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) run?.DeleteValue(RunName, false);
        string dir = CurrentDir ?? Path.GetDirectoryName(Environment.ProcessPath);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        try { Directory.Delete(Brand.DataDir, true); } catch { }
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
            l.Description = "Deux ouvriers de chantier sur ton bureau";
            l.IconLocation = target + ",0";
            l.Save();
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sh); }
    }

    static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
}
