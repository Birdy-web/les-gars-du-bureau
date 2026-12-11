using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Ouvrier;

/// <summary>
/// Le « bureau du chef de chantier » : une seule fenêtre pour donner des missions, habiller l'équipe,
/// régler l'appli et lire le rapport. Le clic droit ne fait plus qu'y mener.
/// </summary>
partial class ChefForm : Form
{
    public static readonly Color Ink = Color.FromArgb(32, 36, 44), Muted = Color.FromArgb(108, 114, 126), Paper = Color.FromArgb(246, 244, 239),
        CardBg = Color.White, Line = Color.FromArgb(224, 219, 208), Yellow = Color.FromArgb(255, 186, 10), YellowDeep = Color.FromArgb(232, 158, 0),
        Side = Color.FromArgb(36, 40, 48), SideHi = Color.FromArgb(52, 58, 69);

    static ChefForm open;

    public static void Display(App app, string tab)
    {
        if (open == null || open.IsDisposed) { open = new ChefForm(app); open.Show(); }
        else
        {
            if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal;
            open.Activate();
        }
        open.ShowTab(tab ?? "missions");
    }

    /// <summary>Une image par onglet (pour vérifier la mise en page sans cliquer).</summary>
    public static void Snapshot(App app, string dir)
    {
        Directory.CreateDirectory(dir);
        using var f = new ChefForm(app) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false, snapshot = true };
        f.Show();
        foreach (var key in new[] { "missions", "equipe", "reglages", "rapport" })
        {
            f.ShowTab(key);
            Save(f, Path.Combine(dir, $"chef-{key}.png"));
            if (key == "reglages")
            {
                f.tabs[key].Page.AutoScrollPosition = new Point(0, 9999);
                Save(f, Path.Combine(dir, "chef-reglages-bas.png"));
            }
        }
        // Momo avec des lunettes (pas enregistré)
        bool had = Look.Momo.Glasses;
        Look.Momo.Glasses = true;
        f.editing = Look.Momo;
        f.ShowTab("equipe");
        Save(f, Path.Combine(dir, "chef-equipe-momo.png"));
        Look.Momo.Glasses = had;
        f.Close();

        static void Save(Form f, string path)
        {
            for (int i = 0; i < 5; i++) Application.DoEvents();
            using var bmp = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(path);
        }
    }

    readonly App app;
    readonly float k;
    bool snapshot;
    readonly Font fBody, fBold, fSmall, fTitle, fSection;
    readonly Dictionary<string, (NavItem Nav, Panel Page)> tabs = new();
    Panel host;
    System.Windows.Forms.Timer refresh;
    readonly List<Action> refreshers = new();
    Label sideStatus;

    int D(float v) => (int)MathF.Round(v * k);

    ChefForm(App app, bool setup = false)
    {
        this.app = app;
        k = DeviceDpi / 96f;
        fBody = new Font("Segoe UI", 9.75f);
        fBold = new Font("Segoe UI Semibold", 9.75f);
        fSmall = new Font("Segoe UI", 8.75f);
        fTitle = new Font("Segoe UI Semibold", 17f);
        fSection = new Font("Segoe UI Semibold", 11f);

        Text = "Bureau du chef de chantier — " + Brand.Name;
        Icon = App.MakeTrayIcon();
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(D(880), D(600));
        BackColor = Paper;
        Font = fBody;
        if (setup) { BuildSetup(); return; }
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        // ---- barre latérale
        var side = new SidePanel { Dock = DockStyle.Left, Width = D(214), BackColor = Side, K = k };
        var brand1 = new Label { Text = "Bureau du chef", ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 13f), AutoSize = true, BackColor = Side, Location = new Point(D(20), D(34)) };
        var brand2 = new Label { Text = "de chantier", ForeColor = Yellow, Font = new Font("Segoe UI", 10f), AutoSize = true, BackColor = Side, Location = new Point(D(21), D(60)) };
        side.Controls.Add(brand1);
        side.Controls.Add(brand2);
        int ny = D(108);
        foreach (var (key, label, glyph) in new[] { ("missions", "Missions", ''), ("equipe", "L'équipe", ''), ("reglages", "Réglages", ''), ("rapport", "Rapport", '') })
        {
            var nav = new NavItem { Text = label, Glyph = glyph, Bounds = new Rectangle(0, ny, D(214), D(46)), Font = fBold, K = k };
            nav.Click += (_, _) => ShowTab(key);
            side.Controls.Add(nav);
            tabs[key] = (nav, null);
            ny += D(48);
        }
        sideStatus = new Label { ForeColor = Color.FromArgb(170, 176, 188), BackColor = Side, Font = fSmall, AutoSize = false, Bounds = new Rectangle(D(20), D(600 - 96), D(180), D(40)) };
        side.Controls.Add(sideStatus);
        var hideLink = new LinkLabel
        {
            Text = "Masquer l'équipe", LinkColor = Yellow, ActiveLinkColor = Color.White, VisitedLinkColor = Yellow, BackColor = Side, Font = fSmall,
            AutoSize = true, Location = new Point(D(20), D(600 - 48)), LinkBehavior = LinkBehavior.HoverUnderline,
        };
        hideLink.LinkClicked += (_, _) => { app.SetHidden(!app.HiddenByUser); RefreshAll(); };
        side.Controls.Add(hideLink);
        refreshers.Add(() =>
        {
            int n = app.Crew.Count(w => !w.Leaving);
            sideStatus.Text = app.HiddenByUser ? "L'équipe est masquée." : n >= 2 ? $"{n} ouvriers sur le chantier" : "1 ouvrier sur le chantier";
            hideLink.Text = app.HiddenByUser ? "Faire revenir l'équipe" : "Masquer l'équipe";
        });

        host = new Panel { Dock = DockStyle.Fill, BackColor = Paper };
        Controls.Add(host);
        Controls.Add(side);

        tabs["missions"] = (tabs["missions"].Nav, BuildMissions());
        tabs["equipe"] = (tabs["equipe"].Nav, BuildTeam());
        tabs["reglages"] = (tabs["reglages"].Nav, BuildSettings());
        tabs["rapport"] = (tabs["rapport"].Nav, BuildReport());
        foreach (var t in tabs.Values) { t.Page.Visible = false; host.Controls.Add(t.Page); }

        refresh = new System.Windows.Forms.Timer { Interval = 1000 };
        refresh.Tick += (_, _) => { if (Visible && WindowState != FormWindowState.Minimized) RefreshAll(); };
        refresh.Start();
        FormClosed += (_, _) => { refresh.Stop(); if (!snapshot) { Look.SaveAll(); app.Stats.Save(); } };
        RefreshAll();
    }

    void RefreshAll() { foreach (var r in refreshers) r(); }

    void ShowTab(string key)
    {
        if (!tabs.ContainsKey(key)) key = "missions";
        foreach (var (k2, t) in tabs)
        {
            t.Nav.Selected = k2 == key;
            t.Page.Visible = k2 == key;
        }
        RefreshAll();
    }

    // ------------------------------------------------------------------ petits outils de mise en page
    Panel NewPage(string title, string subtitle, out int y)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Paper, AutoScroll = true };
        p.Controls.Add(new Label { Text = title, Font = fTitle, ForeColor = Ink, AutoSize = true, Location = new Point(D(28), D(24)) });
        p.Controls.Add(new Label { Text = subtitle, Font = fBody, ForeColor = Muted, AutoSize = true, Location = new Point(D(30), D(62)) });
        y = D(100);
        return p;
    }

    const int PageW = 880 - 214;
    int Left0 => D(30);
    int Inner => D(PageW - 60) - SystemInformation.VerticalScrollBarWidth;

    Label Section(Panel p, string text, ref int y)
    {
        y += D(8);
        var l = new Label { Text = text.ToUpperInvariant(), Font = new Font("Segoe UI Semibold", 8.5f), ForeColor = YellowDeep, AutoSize = true, Location = new Point(Left0, y) };
        p.Controls.Add(l);
        y += D(24);
        return l;
    }

    Label Text2(Panel p, string text, int x, int y, Font f, Color c, int w = 0)
    {
        var l = new Label { Text = text, Font = f, ForeColor = c, BackColor = Color.Transparent, Location = new Point(x, y) };
        if (w > 0) { l.AutoSize = false; l.Size = new Size(w, TextRenderer.MeasureText(text, f, new Size(w, 999), TextFormatFlags.WordBreak).Height + 2); }
        else l.AutoSize = true;
        p.Controls.Add(l);
        return l;
    }

    /// <summary>Une ligne de réglage : titre, explication, et le contrôle à droite.</summary>
    void Row(Panel p, ref int y, string title, string help, Control ctl)
    {
        var card = new Card { Bounds = new Rectangle(Left0, y, Inner, D(62)), K = k };
        p.Controls.Add(card);
        card.Controls.Add(new Label { Text = title, Font = fBold, ForeColor = Ink, AutoSize = true, BackColor = CardBg, Location = new Point(D(16), D(11)) });
        card.Controls.Add(new Label { Text = help, Font = fSmall, ForeColor = Muted, AutoSize = false, BackColor = CardBg, Bounds = new Rectangle(D(16), D(33), Inner - ctl.Width - D(48), D(20)), AutoEllipsis = true });
        ctl.Location = new Point(Inner - ctl.Width - D(16), (D(62) - ctl.Height) / 2);
        ctl.BackColor = CardBg;
        card.Controls.Add(ctl);
        y += D(68);
    }

    Switch NewSwitch(bool on, Action<bool> changed)
    {
        var s = new Switch { On = on, Size = new Size(D(44), D(24)) };
        s.Toggled += changed;
        return s;
    }

    Segments NewSegments(string[] items, int sel, int width, Action<int> changed)
    {
        var s = new Segments { Items = items, Selected = sel, Size = new Size(width, D(30)), Font = fBody, K = k };
        s.Changed += changed;
        return s;
    }

    FlatButton NewButton(string text, Action click, int width = 0)
    {
        var b = new FlatButton { Text = text, Font = fBody, K = k };
        b.Size = new Size(width > 0 ? width : TextRenderer.MeasureText(text, fBody).Width + D(30), D(34));
        b.Click += (_, _) => click();
        return b;
    }

    // ------------------------------------------------------------------ Missions
    int who; // 0 = n'importe qui, 1 = Gégé, 2 = Momo

    Worker Who()
    {
        if (app.HiddenByUser) app.SetHidden(false);
        if (who == 1) return app.ByKey(Look.Gege.Key) ?? app.Pick();
        if (who == 2) return app.ByKey(Look.Momo.Key) ?? app.Pick();
        return app.Pick();
    }

    Panel BuildMissions()
    {
        var p = NewPage("Missions du chantier", "Donne un ordre : l'ouvrier lâche ce qu'il fait et y va.", out int y);
        Text2(p, "Qui s'y colle ?", Left0, y + D(6), fBold, Ink);
        var whoSeg = NewSegments(new[] { "N'importe qui", "", "" }, 0, D(360), i => who = i);
        whoSeg.Location = new Point(Left0 + D(120), y);
        p.Controls.Add(whoSeg);
        refreshers.Add(() =>
        {
            bool momo = app.ByKey(Look.Momo.Key) != null;
            whoSeg.Items = new[] { "N'importe qui", Look.Gege.Name, momo ? Look.Momo.Name : Look.Momo.Name + " (absent)" };
            whoSeg.Disabled = momo ? -1 : 2;
            if (!momo && who == 2) { who = 0; whoSeg.Selected = 0; }
        });
        y += D(46);

        int cols = 3, gap = D(10), tw = (Inner - gap * (cols - 1)) / cols, th = D(64);
        void Grid(string title, (string T, string S, Color C, Action A, Func<string> Off)[] items)
        {
            Section(p, title, ref y);
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                var tile = new Tile { Title = it.T, Sub = it.S, Accent = it.C, Bounds = new Rectangle(Left0 + (i % cols) * (tw + gap), y + (i / cols) * (th + gap), tw, th), K = k, TitleFont = fBold, SubFont = fSmall };
                tile.Click += (_, _) => { it.A(); RefreshAll(); };
                if (it.Off != null)
                    refreshers.Add(() => { string why = it.Off(); tile.Enabled = why == null; tile.Sub = why ?? it.S; tile.Invalidate(); });
                p.Controls.Add(tile);
            }
            y += ((items.Length + cols - 1) / cols) * (th + gap) + D(6);
        }

        Color work = Color.FromArgb(46, 110, 196), rest = Color.FromArgb(76, 176, 96), fun = Color.FromArgb(226, 60, 48);
        string FixedOff() => app.Cfg.Fixed ? "Désactivé : icônes fixes" : !IconMover.CanMove ? "Impossible : icônes alignées auto" : null;
        string TwoOff() => app.Crew.Count(w => !w.Leaving) < 2 ? "Il faut deux ouvriers" : null;
        Grid("Travaux", new (string, string, Color, Action, Func<string>)[]
        {
            ("Réparer une icône", "Il la retape au marteau", work, () => Who().RepairNow(), null),
            ("Réparer un dégât", "Poussière, toile, fuite…", work, () => Who().FixNow(), null),
            ("Coup de balai", "Un petit coup de propre", work, () => Who().SweepNow(), null),
            ("Déménager une icône", "Il la porte à une case libre", work, () => Who().CarryNow(), FixedOff),
            ("Pousser au balai", "Une icône, d'une case", work, () => Who().PushNow(), FixedOff),
            ("Télescopique", "Une colonne d'un coup", work, () => Who().TeleNow(), FixedOff),
            ("Brouette", "Vide un coin encombré", work, () => Who().BarrowNow(), FixedOff),
            ("Sac à la benne", "Les gravats à la benne", work, () => Who().SackNow(), () => !app.Cfg.Benne ? "Benne coupée (Réglages)" : app.Benne == null ? "Pas de corbeille sur le bureau" : null),
            ("Changer d'écran", "Direction l'autre écran", work, () => Who().TravelNow(), () => Screen.AllScreens.Length < 2 ? "Un seul écran branché" : null),
        });
        Grid("Pauses", new (string, string, Color, Action, Func<string>)[]
        {
            ("Pause clope", "Cinq minutes, pas plus", rest, () => Who().SmokeNow(), null),
            ("Pause générale", "Toute l'équipe s'arrête", rest, () => { if (app.HiddenByUser) app.SetHidden(false); app.TeamBreak(); }, null),
            ("Pause causette", "Les deux discutent", rest, () => { if (app.HiddenByUser) app.SetHidden(false); app.ChatNow(); }, TwoOff),
            ("Sieste", "Par terre, là où il est", rest, () => Who().NapNow(), null),
            ("Sieste dans le hamac", "Tendu entre deux icônes", rest, () => Who().HammockNow(), null),
        });
        Grid("Pour rire", new (string, string, Color, Action, Func<string>)[]
        {
            ("Provoquer une bagarre", "À coups d'icônes !", fun, () => { if (app.HiddenByUser) app.SetHidden(false); app.FightNow(); },
                () => TwoOff() ?? (app.Cfg.Fixed ? "Désactivé : icônes fixes" : !app.Cfg.Fights ? "Bagarres coupées (Réglages)" : null)),
            ("Nouvelle app (test)", "Un chantier s'ouvre sur une icône", fun, () => app.SimulateInstall(), null),
            ("Radio de chantier", "Posée sur la barre des tâches", fun, () => Who().RadioNow(), () => !app.Cfg.Radio ? "Radio coupée (Réglages)" : null),
            ("Match de foot", "Deux buts, un ballon-icône", fun, () => { if (app.HiddenByUser) app.SetHidden(false); app.FootNow(); },
                () => TwoOff() ?? FixedOff()),
            ("Jongles", "Des passes… ou un retourné !", fun, () => { if (app.HiddenByUser) app.SetHidden(false); app.JuggleNow(); },
                () => TwoOff() ?? FixedOff()),
        });

        Text2(p, "Provoquer un dégât :", Left0, y + D(8), fBold, Ink);
        int bx = Left0 + D(150);
        foreach (var (label, kind) in new[] { ("Poussière", WearKind.Dust), ("Toile", WearKind.Web), ("Fissure", WearKind.Crack), ("Fuite", WearKind.Leak), ("Tache", WearKind.Stain) })
        {
            var b = NewButton(label, () => { if (app.HiddenByUser) app.SetHidden(false); app.Wear.Spawn(kind); });
            b.Location = new Point(bx, y);
            p.Controls.Add(b);
            bx += b.Width + D(6);
        }
        y += D(50);
        p.Controls.Add(new Panel { Bounds = new Rectangle(0, y, 1, D(10)), BackColor = Paper });
        return p;
    }

    // ------------------------------------------------------------------ L'équipe
    Look editing = Look.Gege;

    Panel BuildTeam(string subtitle = null)
    {
        var p = NewPage("L'équipe", subtitle ?? "Habille tes ouvriers comme tu veux : tout change tout de suite sur le bureau.", out int y);

        Text2(p, "Sur le chantier :", Left0, y + D(6), fBold, Ink);
        var crewSeg = NewSegments(new[] { "", "" }, app.Cfg.Crew >= 2 ? 1 : 0, D(330), i => { app.SetCrew(i == 0 ? 1 : 2); RefreshAll(); });
        crewSeg.Location = new Point(Left0 + D(130), y);
        p.Controls.Add(crewSeg);
        y += D(48);

        // aperçu
        var preview = new WorkerPreview { Bounds = new Rectangle(Left0, y, D(210), D(372)), K = k, Look = editing, NameFont = fSection, HintFont = fSmall };
        p.Controls.Add(preview);

        int x = Left0 + D(226), w = Inner - D(226);
        var pick = NewSegments(new[] { "", "" }, 0, w, i => { editing = i == 0 ? Look.Gege : Look.Momo; RefreshAll(); });
        pick.Location = new Point(x, y);
        p.Controls.Add(pick);
        int ry = y + D(44);

        Text2(p, "Nom", x, ry + D(4), fBold, Ink);
        var name = new TextBox { Font = fBody, Bounds = new Rectangle(x + D(90), ry, D(200), D(28)), MaxLength = 16, BorderStyle = BorderStyle.FixedSingle };
        p.Controls.Add(name);
        bool loading = false;
        name.TextChanged += (_, _) =>
        {
            if (loading) return;
            string v = name.Text.Trim();
            if (v.Length == 0) return;
            editing.Name = v;
            preview.Invalidate();
            Look.SaveAll();
        };
        name.Leave += (_, _) => { if (name.Text.Trim().Length == 0) { loading = true; name.Text = editing.Name; loading = false; } RefreshAll(); };
        ry += D(40);

        Text2(p, "Couleurs", x, ry, fBold, Ink);
        ry += D(26);
        var swatches = new List<(string Part, Swatch S)>();
        int half = w / 2;
        for (int i = 0; i < Look.Parts.Length; i++)
        {
            var (part, label) = Look.Parts[i];
            int cx = x + (i % 2) * half, cy = ry + (i / 2) * D(36);
            Text2(p, label, cx, cy + D(5), fBody, Ink);
            var sw = new Swatch { Bounds = new Rectangle(cx + D(108), cy, D(60), D(28)), K = k };
            sw.Picked += c => { editing.Set(part, c); preview.Invalidate(); Look.SaveAll(); };
            p.Controls.Add(sw);
            swatches.Add((part, sw));
        }
        ry += (Look.Parts.Length + 1) / 2 * D(36) + D(6);

        Text2(p, "Moustache", x, ry + D(3), fBody, Ink);
        var must = NewSwitch(false, on => { editing.Mustache = on; preview.Invalidate(); Look.SaveAll(); });
        must.Location = new Point(x + D(108), ry); must.BackColor = Paper; p.Controls.Add(must);
        Text2(p, "Lunettes", x + half, ry + D(3), fBody, Ink);
        var glass = NewSwitch(false, on => { editing.Glasses = on; preview.Invalidate(); Look.SaveAll(); });
        glass.Location = new Point(x + half + D(108), ry); glass.BackColor = Paper; p.Controls.Add(glass);
        ry += D(40);

        Text2(p, "Caractère", x, ry, fBold, Ink);
        ry += D(26);
        var mood = NewSegments(Look.Moods.Select(m => m.Label).ToArray(), 0, w, i => { editing.Mood = Look.Moods[i].Mood; Look.SaveAll(); RefreshAll(); });
        mood.Font = fSmall;
        mood.Location = new Point(x, ry);
        p.Controls.Add(mood);
        ry += D(36);
        var moodHelp = Text2(p, "", x, ry, fSmall, Muted, w);
        moodHelp.Height = D(36);
        ry += D(40);

        var rnd = new Random();
        var bRand = NewButton("Tenue au hasard", () => { editing.Randomize(rnd); Look.SaveAll(); RefreshAll(); });
        bRand.Location = new Point(x, ry); p.Controls.Add(bRand);
        var bReset = NewButton("Tenue d'origine", () => { var keep = editing.Mood; editing.CopyFrom(Look.Default(editing.Key)); editing.Mood = keep; Look.SaveAll(); RefreshAll(); });
        bReset.Location = new Point(bRand.Right + D(8), ry); p.Controls.Add(bReset);

        refreshers.Add(() =>
        {
            crewSeg.Items = new[] { $"{Look.Gege.Name} tout seul", $"{Look.Gege.Name} et {Look.Momo.Name}" };
            crewSeg.Selected = app.Cfg.Crew >= 2 ? 1 : 0;
            pick.Items = new[] { Look.Gege.Name, Look.Momo.Name };
            pick.Selected = editing == Look.Gege ? 0 : 1;
            if (!name.Focused) { loading = true; name.Text = editing.Name; loading = false; }
            foreach (var (part, sw) in swatches) sw.Value = editing.Get(part);
            must.On = editing.Mustache;
            glass.On = editing.Glasses;
            int mi = Array.FindIndex(Look.Moods, m => m.Mood == editing.Mood);
            mood.Selected = Math.Max(0, mi);
            moodHelp.Text = Look.Moods[Math.Max(0, mi)].Help;
            preview.Look = editing;
            preview.Away = app.ByKey(editing.Key) == null;
            preview.Invalidate();
        });
        return p;
    }

    // ------------------------------------------------------------------ Réglages
    Panel BuildSettings()
    {
        var p = NewPage("Réglages", "Tout est enregistré tout de suite.", out int y);
        var c = app.Cfg;

        Section(p, "Les ouvriers", ref y);
        var sizes = new[] { 0.75f, 1f, 1.3f, 1.7f };
        var size = NewSegments(new[] { "Petit", "Normal", "Grand", "Très grand" }, Math.Max(0, Array.FindIndex(sizes, v => MathF.Abs(v - c.Size) < 0.01f)), D(300),
            i => { c.Size = sizes[i]; c.Save(); });
        Row(p, ref y, "Taille", "La taille des ouvriers sur le bureau.", size);
        var talk = NewSwitch(c.Talk, on => { c.Talk = on; c.Save(); });
        Row(p, ref y, "Bulles de dialogue", "Ils commentent ce qu'ils font.", talk);
        var top = NewSwitch(c.OnTop, app.SetOnTop);
        Row(p, ref y, "Toujours au premier plan", "Ils passent devant les fenêtres ouvertes.", top);
        var discreet = NewSwitch(c.Discreet, app.SetDiscreet);
        Row(p, ref y, "Discrets", "Ils se cachent pendant les jeux et les vidéos en plein écran.", discreet);
        var radio = NewSwitch(c.Radio, on => { app.SetRadio(on); RefreshAll(); });
        Row(p, ref y, "Radio de chantier", "Ils dansent quand ta musique passe (seul le niveau du son est lu).", radio);
        var benne = NewSwitch(c.Benne, on => { app.SetBenne(on); RefreshAll(); });
        Row(p, ref y, "Benne à gravats", "À côté de la corbeille ; un camion l'échange quand tu la vides.", benne);

        Section(p, "Les icônes", ref y);
        var mode = NewSegments(new[] { "Ils les déplacent", "Icônes fixes" }, c.Fixed ? 1 : 0, D(270), i => { app.SetFixed(i == 1); RefreshAll(); });
        Row(p, ref y, "Déplacement des icônes", "Fixes : juste de petits mouvements.", mode);
        var fights = NewSwitch(c.Fights, on => { app.SetFights(on); RefreshAll(); });
        Row(p, ref y, "Bagarres à coups d'icônes", "De temps en temps, ils se lancent des icônes.", fights);
        var tele = NewSwitch(c.Tele, on => { c.Tele = on; c.Save(); });
        Row(p, ref y, "Télescopique", "Ils vont le chercher d'eux-mêmes pour déplacer une colonne.", tele);

        var undo = NewButton("Remettre les icônes à leur place d'origine", () => { app.UndoIconMoves(); RefreshAll(); }, Inner);
        undo.Location = new Point(Left0, y); p.Controls.Add(undo);
        y += D(42);
        var snap = NewButton("Prendre une photo de la disposition", () => { app.SnapLayout(); RefreshAll(); }, (Inner - D(8)) / 2);
        snap.Location = new Point(Left0, y); p.Controls.Add(snap);
        var back = NewButton("Revenir à la photo", () => { app.RestorePhoto(); RefreshAll(); }, (Inner - D(8)) / 2);
        back.Location = new Point(snap.Right + D(8), y); p.Controls.Add(back);
        y += D(46);

        Section(p, "Le bureau", ref y);
        var wear = NewSegments(new[] { "Aucune", "Lente", "Normale", "Rapide" }, c.Wear, D(300), i => { c.Wear = i; c.Save(); });
        Row(p, ref y, "Usure", "Poussière, toiles, fuites… avec le temps.", wear);

        Section(p, "Windows", ref y);
        var auto = NewSwitch(App.AutoStart, on => App.AutoStart = on);
        Row(p, ref y, "Lancer au démarrage", "L'équipe arrive dès que tu allumes le PC.", auto);
        var upd = NewSwitch(c.AutoUpdate, on => { c.AutoUpdate = on; c.Save(); });
        Row(p, ref y, "Mises à jour automatiques", "Les nouvelles versions publiées s'installent toutes seules.", upd);
        var check = NewButton("Vérifier maintenant", async () => { await Updater.CheckNow(app); RefreshAll(); }, D(170));
        Row(p, ref y, "Version " + Installer.Version, Updater.Status, check);
        var updLabel = check.Parent.Controls.OfType<Label>().Last();
        p.Controls.Add(new Panel { Bounds = new Rectangle(0, y, 1, D(14)), BackColor = Paper });

        refreshers.Add(() =>
        {
            mode.Selected = c.Fixed ? 1 : 0;
            fights.On = c.Fights;
            fights.Enabled = !c.Fixed;
            int n = IconMover.MovedCount;
            undo.Enabled = n > 0;
            undo.Text = n > 0 ? $"Remettre les icônes à leur place d'origine ({n})" : "Toutes les icônes sont à leur place d'origine";
            back.Enabled = IconMover.HasLayout;
            back.Text = IconMover.HasLayout ? $"Revenir à la photo du {IconMover.LayoutDate:dd/MM à HH:mm}" : "Pas encore de photo";
            updLabel.Text = Updater.Status;
            check.Enabled = !Updater.Busy;
        });
        return p;
    }

    // ------------------------------------------------------------------ Rapport
    Panel BuildReport()
    {
        var p = NewPage("Rapport de chantier", "Ce que l'équipe a abattu comme travail.", out int y);
        var table = new ReportTable { Bounds = new Rectangle(Left0, y + D(46), Inner, D(300)), K = k, App = app, Body = fBody, Bold = fBold, Small = fSmall };
        var when = NewSegments(new[] { $"Aujourd'hui", "Depuis le début" }, 0, D(300), i => { table.Total = i == 1; table.Invalidate(); });
        when.Location = new Point(Left0, y);
        p.Controls.Add(when);
        p.Controls.Add(table);
        refreshers.Add(() => { table.Height = table.Needed(); table.Invalidate(); });
        return p;
    }

    // ================================================================== contrôles dessinés à la main
    static void Smooth(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    abstract class Painted : Control
    {
        public float K = 1;
        protected bool hover;
        protected Painted()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        /// <summary>Fond de ce qu'il y a derrière (les coins arrondis ne laissent pas de trou).</summary>
        protected void ClearBehind(Graphics g) => g.Clear(Parent?.BackColor ?? Paper);
    }

    /// <summary>Barre latérale avec la bande jaune et noire du chantier.</summary>
    class SidePanel : Panel
    {
        public float K = 1;
        public SidePanel() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            float h = 12 * K;
            g.SetClip(new RectangleF(0, 0, Width, h));
            using (var y = new SolidBrush(Yellow)) g.FillRectangle(y, 0, 0, Width, h);
            using (var b = new SolidBrush(Color.FromArgb(24, 24, 26)))
                for (float x = -h; x < Width + h; x += h * 2)
                    g.FillPolygon(b, new[] { new PointF(x, h), new PointF(x + h, 0), new PointF(x + h * 2, 0), new PointF(x + h, h) });
            g.ResetClip();
        }
    }

    class NavItem : Painted
    {
        public char Glyph;
        bool selected;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Selected { get => selected; set { selected = value; Invalidate(); } }
        public NavItem() { Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            g.Clear(selected ? SideHi : hover ? Color.FromArgb(44, 49, 58) : Side);
            if (selected) using (var b = new SolidBrush(Yellow)) g.FillRectangle(b, 0, 0, 4 * K, Height);
            var fg = selected ? Color.White : Color.FromArgb(196, 201, 210);
            using (var gf = new Font("Segoe MDL2 Assets", 12f))
                TextRenderer.DrawText(g, Glyph.ToString(), gf, new Rectangle((int)(22 * K), 0, (int)(24 * K), Height), selected ? Yellow : fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(58 * K), 0, Width, Height), fg, TextFormatFlags.VerticalCenter);
        }
    }

    class Card : Panel
    {
        public float K = 1;
        public Card() { DoubleBuffered = true; BackColor = CardBg; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Line);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    class Tile : Painted
    {
        public string Title, Sub;
        public Color Accent;
        public Font TitleFont, SubFont;
        public Tile() { Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var path = Round(r, 7 * K);
            bool on = Enabled && hover;
            using (var b = new SolidBrush(on ? Look.Mix(Color.White, Accent, 0.07f) : Enabled ? CardBg : Color.FromArgb(240, 238, 233))) g.FillPath(b, path);
            using (var pen = new Pen(on ? Accent : Line, on ? 1.6f : 1f)) g.DrawPath(pen, path);
            // pastille de couleur
            using (var b = new SolidBrush(Enabled ? Accent : Color.FromArgb(190, 190, 186)))
                g.FillEllipse(b, 14 * K, Height / 2f - 5 * K, 10 * K, 10 * K);
            int tx = (int)(36 * K);
            TextRenderer.DrawText(g, Title, TitleFont, new Rectangle(tx, (int)(12 * K), Width - tx - 6, (int)(22 * K)), Enabled ? Ink : Muted, TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Sub, SubFont, new Rectangle(tx, (int)(34 * K), Width - tx - 6, (int)(20 * K)), Enabled ? Muted : Color.FromArgb(176, 96, 40), TextFormatFlags.EndEllipsis);
        }
    }

    class FlatButton : Painted
    {
        /// <summary>Bouton principal (jaune).</summary>
        public bool Primary;
        public FlatButton() { Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            using var path = Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6 * K);
            using (var b = new SolidBrush(!Enabled ? Color.FromArgb(238, 236, 231) : Primary ? (hover ? YellowDeep : Yellow) : hover ? Color.FromArgb(255, 246, 214) : CardBg)) g.FillPath(b, path);
            using (var pen = new Pen(hover && Enabled ? YellowDeep : Line)) g.DrawPath(pen, path);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? Ink : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    }

    class Switch : Painted
    {
        bool on;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool On { get => on; set { if (on == value) return; on = value; Invalidate(); } }
        public event Action<bool> Toggled;
        public Switch() { Cursor = Cursors.Hand; }
        protected override void OnClick(EventArgs e) { On = !On; Toggled?.Invoke(On); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            g.Clear(BackColor);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            using var path = Round(r, r.Height / 2);
            var track = !Enabled ? Color.FromArgb(222, 220, 214) : on ? YellowDeep : Color.FromArgb(198, 196, 190);
            using (var b = new SolidBrush(track)) g.FillPath(b, path);
            float d = r.Height - 6;
            float x = on ? r.Right - d - 3 : r.X + 3;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, r.Y + 3, d, d);
        }
    }

    class Segments : Painted
    {
        string[] items = Array.Empty<string>();
        int sel, hot = -1;
        public int Disabled = -1;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string[] Items { get => items; set { items = value; Invalidate(); } }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public int Selected { get => sel; set { if (sel == value) return; sel = value; Invalidate(); } }
        public event Action<int> Changed;
        public Segments() { Cursor = Cursors.Hand; }
        int At(int x) => items.Length == 0 ? -1 : Math.Clamp(x * items.Length / Math.Max(1, Width), 0, items.Length - 1);
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = At(e.X);
            if (i >= 0 && i != sel && i != Disabled) { sel = i; Invalidate(); Changed?.Invoke(i); }
            base.OnMouseClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Round(r, 6 * K))
            {
                using (var b = new SolidBrush(CardBg)) g.FillPath(b, path);
                using (var pen = new Pen(Line)) g.DrawPath(pen, path);
            }
            int n = items.Length;
            if (n == 0) return;
            float w = r.Width / n;
            for (int i = 0; i < n; i++)
            {
                var cell = new RectangleF(r.X + i * w, r.Y, w, r.Height);
                if (i == sel)
                {
                    var inner = RectangleF.Inflate(cell, -3 * K, -3 * K);
                    using var path = Round(inner, 4.5f * K);
                    using var b = new SolidBrush(Enabled ? Ink : Muted);
                    g.FillPath(b, path);
                }
                else if (i == hot && i != Disabled && Enabled)
                {
                    var inner = RectangleF.Inflate(cell, -3 * K, -3 * K);
                    using var path = Round(inner, 4.5f * K);
                    using var b = new SolidBrush(Color.FromArgb(240, 237, 228));
                    g.FillPath(b, path);
                }
                else if (i > 0 && i - 1 != sel)
                    using (var pen = new Pen(Line)) g.DrawLine(pen, cell.X, cell.Y + 8 * K, cell.X, cell.Bottom - 8 * K);
                var fg = i == sel ? Color.White : i == Disabled || !Enabled ? Color.FromArgb(170, 170, 166) : Ink;
                TextRenderer.DrawText(g, items[i], Font, Rectangle.Round(cell), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    class Swatch : Painted
    {
        Color value = Color.Gray;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Value { get => value; set { if (this.value.ToArgb() == value.ToArgb()) return; this.value = value; Invalidate(); } }
        public event Action<Color> Picked;
        static int[] custom;
        public Swatch() { Cursor = Cursors.Hand; }
        protected override void OnClick(EventArgs e)
        {
            custom ??= new[]
            {
                Color.FromArgb(255, 186, 10), Color.FromArgb(247, 148, 29), Color.FromArgb(226, 36, 36), Color.FromArgb(232, 78, 52),
                Color.FromArgb(76, 176, 96), Color.FromArgb(46, 110, 196), Color.FromArgb(84, 92, 112), Color.FromArgb(40, 120, 214),
                Color.FromArgb(160, 80, 200), Color.FromArgb(240, 110, 170), Color.FromArgb(30, 30, 34), Color.FromArgb(245, 245, 240),
                Color.FromArgb(250, 206, 164), Color.FromArgb(214, 160, 118), Color.FromArgb(160, 108, 72), Color.FromArgb(116, 76, 50),
            }.Select(c => c.R | c.G << 8 | c.B << 16).ToArray();
            using var dlg = new ColorDialog { Color = value, FullOpen = true, AnyColor = true, CustomColors = custom };
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            {
                custom = dlg.CustomColors;
                Value = dlg.Color;
                Picked?.Invoke(dlg.Color);
            }
            base.OnClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            using var path = Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6 * K);
            using (var b = new SolidBrush(value)) g.FillPath(b, path);
            using (var pen = new Pen(hover ? Ink : Color.FromArgb(70, 0, 0, 0), hover ? 1.6f : 1f)) g.DrawPath(pen, path);
        }
    }

    /// <summary>L'ouvrier en grand, avec sa tenue ; un clic change de pose.</summary>
    class WorkerPreview : Painted
    {
        Look look;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Look Look { get => look; set { look = value; Invalidate(); } }
        public bool Away;
        public Font NameFont, HintFont;
        /// <summary>Taille de l'ouvrier (1 = grand aperçu) ; sans ligne d'aide sous le nom pour les petits aperçus.</summary>
        public float Zoom = 1f;
        public bool ShowHint = true;
        int pose;
        static readonly Func<CharState>[] Poses =
        {
            () => new CharState { Pose = Pose.Stand },
            () => new CharState { Pose = Pose.Thumbs, Wink = true },
            () => new CharState { Pose = Pose.Hammer, HammerPhase = 0.48f, LookX = 0.6f },
            () => new CharState { Pose = Pose.Sweep, SweepPhase = 0.8f },
            () => new CharState { Pose = Pose.Sit, Prop = Prop.Coffee, HandToMouth = 1, EyesClosed = true },
            () => new CharState { Pose = Pose.Kick, KickPhase = 1 },
        };
        public WorkerPreview() { Cursor = Cursors.Hand; }
        protected override void OnClick(EventArgs e) { pose = (pose + 1) % Poses.Length; Invalidate(); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Round(r, 10 * K))
            {
                using (var b = new LinearGradientBrush(r, Color.FromArgb(214, 232, 247), Color.FromArgb(252, 250, 244), 90f)) g.FillPath(b, path);
                using (var pen = new Pen(Line)) g.DrawPath(pen, path);
            }
            if (look == null) return;
            float groundY = Height - (ShowHint ? 74 : 40) * K;
            using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillEllipse(b, Width / 2f - 46 * K * Zoom, groundY - 6 * K * Zoom, 92 * K * Zoom, 12 * K * Zoom);
            var s = g.Save();
            g.TranslateTransform(Width / 2f + 6 * K * Zoom, groundY);
            float sc = 2.45f * K * Zoom;
            g.ScaleTransform(sc, sc);
            Art.Use(look);
            try { Art.DrawWorker(g, Poses[pose]()); }
            finally { Art.Use(Ouvrier.Look.Gege); }
            g.Restore(s);
            TextRenderer.DrawText(g, look.Name, NameFont, new Rectangle(0, (int)(groundY + 14 * K), Width, (int)(26 * K)), Ink, TextFormatFlags.HorizontalCenter);
            if (!ShowHint) return;
            string hint = Away ? "Pas sur le chantier en ce moment" : "Clique pour changer de pose";
            TextRenderer.DrawText(g, hint, HintFont, new Rectangle(0, (int)(groundY + 42 * K), Width, (int)(20 * K)), Away ? Color.FromArgb(176, 96, 40) : Muted, TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>Le tableau du rapport : une ligne par compteur, une colonne par ouvrier.</summary>
    class ReportTable : Painted
    {
        public App App;
        public bool Total;
        public Font Body, Bold, Small;
        static string[] Keys => new[] { Ouvrier.Look.Gege.Key, Ouvrier.Look.Momo.Key };
        IEnumerable<string> Rows() => Stats.Keys.Where(key => Keys.Any(w => App.Stats.Get(w, key, !Total) != 0));
        float RowH => 32 * K;
        public int Needed() => (int)(RowH * (Math.Max(1, Rows().Count()) + 1) + 4 * K);
        static string FrDate(DateTime d)
        {
            string[] days = { "dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi" };
            string[] months = { "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre" };
            return $"{days[(int)d.DayOfWeek]} {d.Day} {months[d.Month - 1]}";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Smooth(g);
            ClearBehind(g);
            var rows = Rows().ToList();
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Round(r, 8 * K))
            {
                using (var b = new SolidBrush(CardBg)) g.FillPath(b, path);
                using (var pen = new Pen(Line)) g.DrawPath(pen, path);
            }
            int colW = (int)(130 * K), x0 = (int)(18 * K), labelW = Width - colW * Keys.Length - x0 * 2;
            float y = 0;
            TextRenderer.DrawText(g, Total ? "Depuis le début" : "Aujourd'hui, " + FrDate(DateTime.Today), Small, new Rectangle(x0, 0, labelW, (int)RowH), Muted, TextFormatFlags.VerticalCenter);
            for (int c = 0; c < Keys.Length; c++)
                TextRenderer.DrawText(g, Ouvrier.Look.ByKey(Keys[c]).Name, Bold, new Rectangle(x0 + labelW + c * colW, 0, colW, (int)RowH), Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            y += RowH;
            if (rows.Count == 0)
            {
                TextRenderer.DrawText(g, "Rien à signaler pour l'instant.", Body, new Rectangle(x0, (int)y, Width - x0 * 2, (int)RowH), Muted, TextFormatFlags.VerticalCenter);
                return;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var rr = new RectangleF(1, y, Width - 3, RowH);
                if (i % 2 == 0) using (var b = new SolidBrush(Color.FromArgb(249, 247, 242))) g.FillRectangle(b, rr);
                string key = rows[i];
                string label = char.ToUpper(key[0]) + key[1..];
                TextRenderer.DrawText(g, label, Body, new Rectangle(x0, (int)y, labelW, (int)RowH), Ink, TextFormatFlags.VerticalCenter);
                for (int c = 0; c < Keys.Length; c++)
                {
                    double v = App.Stats.Get(Keys[c], key, !Total);
                    string txt = v.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", "\u202F");
                    TextRenderer.DrawText(g, v == 0 ? "–" : txt, Body, new Rectangle(x0 + labelW + c * colW, (int)y, colW, (int)RowH), v == 0 ? Muted : Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                }
                y += RowH;
            }
        }
    }
}
