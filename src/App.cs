using System.Diagnostics;
using System.Drawing.Imaging;
using Microsoft.Win32;

namespace Ouvrier;

class Settings
{
    public float Size = 1f;
    public bool OnTop;
    public bool ForceTop; // --top (non sauvegardé)
    public int Wear = 2;            // usure : 0 aucune, 1 lente, 2 normale, 3 rapide
    public bool Fixed;              // icônes fixes : seulement de petits mouvements, tout revient à sa place
    public bool Relocate => !Fixed; // sinon les icônes restent là où ils les posent / lancent
    public int Crew = 2;            // 1 = Gégé seul, 2 = Gégé et Momo
    public bool Fights = true;      // ils se battent parfois à coups d'icônes
    public bool Talk = true;        // bulles de dialogue
    public bool Discreet = true;    // se cachent pendant les jeux / vidéos en plein écran
    public bool Tele = true;        // ils vont parfois chercher le télescopique d'eux-mêmes
    public bool AutoUpdate = true;  // installe tout seul les nouvelles versions publiées sur GitHub
    public bool Radio = true;       // radio de chantier : ils dansent quand de la musique sort des haut-parleurs
    public bool Benne = true;       // benne à gravats à côté de la corbeille, vidée par un camion quand on vide la corbeille

    static string FilePath => Brand.DataFile("settings.ini");

    public static Settings Load()
    {
        var s = new Settings();
        try
        {
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var kv = line.Split('=', 2);
                if (kv.Length != 2) continue;
                if (kv[0] == "size" && float.TryParse(kv[1], System.Globalization.CultureInfo.InvariantCulture, out var f)) s.Size = Math.Clamp(f, 0.5f, 3f);
                if (kv[0] == "ontop") s.OnTop = kv[1] == "1";
                if (kv[0] == "wear" && int.TryParse(kv[1], out var w)) s.Wear = Math.Clamp(w, 0, 3);
                if (kv[0] == "relocate" && kv[1] == "0") s.Fixed = true; // ancien réglage
                if (kv[0] == "fixed") s.Fixed = kv[1] == "1";
                if (kv[0] == "crew" && int.TryParse(kv[1], out var c)) s.Crew = Math.Clamp(c, 1, 2);
                if (kv[0] == "fights") s.Fights = kv[1] == "1";
                if (kv[0] == "talk") s.Talk = kv[1] == "1";
                if (kv[0] == "discreet") s.Discreet = kv[1] == "1";
                if (kv[0] == "tele") s.Tele = kv[1] == "1";
                if (kv[0] == "autoupdate") s.AutoUpdate = kv[1] == "1";
                if (kv[0] == "radio") s.Radio = kv[1] == "1";
                if (kv[0] == "benne") s.Benne = kv[1] == "1";
            }
        }
        catch { }
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath,
                $"size={Size.ToString(System.Globalization.CultureInfo.InvariantCulture)}\nontop={(OnTop ? 1 : 0)}\nwear={Wear}\nfixed={(Fixed ? 1 : 0)}\n" +
                $"crew={Crew}\nfights={(Fights ? 1 : 0)}\ntalk={(Talk ? 1 : 0)}\ndiscreet={(Discreet ? 1 : 0)}\ntele={(Tele ? 1 : 0)}\nautoupdate={(AutoUpdate ? 1 : 0)}\nradio={(Radio ? 1 : 0)}\nbenne={(Benne ? 1 : 0)}\n");
        }
        catch { }
    }
}

/// <summary>Colle le tout : boucle d'animation, équipe, détection des nouvelles icônes, ordre Z, icône de la zone de notification.</summary>
class App : IDisposable
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = Brand.Id;

    public List<DesktopIcon> Icons { get; private set; } = new();
    Dictionary<string, DesktopIcon> byName = new();
    HashSet<string> known;
    readonly Dictionary<string, int> missing = new();
    IntPtr lastLv;

    public readonly List<Site> Sites = new();
    /// <summary>L'équipe (Gégé en premier).</summary>
    public readonly List<Worker> Crew = new();
    public Worker Worker => Crew[0];
    public readonly List<Scene> Scenes = new();
    public readonly WearManager Wear;
    /// <summary>Icônes lâchées, lancées ou shootées qui retombent toutes seules.</summary>
    public readonly LooseIcons Loose;
    public readonly Stats Stats = Stats.Load();
    /// <summary>Signal « quitte proprement » envoyé par <c>LesGarsDuBureau.exe --quit</c>.</summary>
    readonly EventWaitHandle quitSignal = new(false, EventResetMode.AutoReset, QuitEventName);
    public const string QuitEventName = @"Local\" + Brand.Id + ".Quit";
    public IconGrid Grid { get; private set; }
    /// <summary>La radio de chantier, une fois posée (null sinon).</summary>
    public RadioBox Radio { get; private set; }
    /// <summary>La benne à gravats à côté de la corbeille (null si pas de corbeille sur le bureau, ou coupée).</summary>
    public BenneBox Benne { get; private set; }
    /// <summary>Y'a de la musique ? (d'après le seul niveau du son de sortie)</summary>
    public readonly MusicEar Ear = new();
    float danceT;
    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer timer;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Settings cfg = Settings.Load();
    readonly Random rnd = new();
    float dpi = 1f, pollT, zT = 99, fsT, coverT = 99, powerT = 99;
    double lastT;
    bool hidden, autoHidden, wasTop;
    /// <summary>Tout ce qu'on dessine est caché sous des fenêtres : on ne calcule ni ne dessine plus rien.</summary>
    bool asleep;
    bool onBattery;
    /// <summary>Nos fenêtres entièrement recouvertes par une autre fenêtre (inutile de les redessiner).</summary>
    readonly HashSet<IntPtr> covered = new();
    /// <summary>64 images/s sur secteur, 30 sur batterie, 4 tours/s quand rien n'est visible.</summary>
    int Pace => Hidden || asleep ? 250 : onBattery ? 33 : 15;
    float demoT = -1;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

    public float Scale => cfg.Size * dpi;
    public Settings Cfg => cfg;
    bool Hidden => hidden || autoHidden;
    /// <summary>« Masquer l'équipe » est coché.</summary>
    public bool HiddenByUser => hidden;
    /// <summary>Pas de fenêtre ni d'animation : seulement pour dessiner le bureau du chef (--chef).</summary>
    readonly bool headless;

    public App(bool demo, bool forceTop = false, bool headless = false)
    {
        cfg.ForceTop = forceTop;
        this.headless = headless;
        if (headless) hidden = true;
        Look.LoadAll();
        if (!headless) { IconMover.RecoverGrid(); Updater.Cleanup(); }
        Wear = new WearManager(this);
        Loose = new LooseIcons(this);
        Poll();
        // filet de sécurité : au tout premier lancement, on photographie la disposition des icônes
        if (!IconMover.HasLayout && Icons.Count > 0 && IconMover.MovedCount == 0) IconMover.SaveLayout();
        var wa = Screen.PrimaryScreen.WorkingArea;
        AddWorker(Look.Gege, new PointF(wa.X + wa.Width * 0.5f, wa.Bottom - 30 * Scale));
        if (cfg.Crew >= 2) AddWorker(Look.Momo, new PointF(wa.X + wa.Width * 0.5f + 150 * Scale, wa.Bottom - 30 * Scale));
        Crew[0].Greet(0);
        if (Crew.Count > 1) Crew[1].Greet(1.6f);

        Application.ApplicationExit += (_, _) => SettleAll();
        if (headless) return;
        tray = BuildTray();
        if (demo) demoT = 2.5f;

        timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) => Frame();
        timer.Start();
    }

    // ------------------------------------------------------------------ équipe
    Worker AddWorker(Look look, PointF? pos)
    {
        var w = new Worker(this, look);
        var win = new LayeredWindow { Cursor = Cursors.Hand };
        win.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) { w.MousePending = true; w.DownPos = Cursor.Position; w.DownT = clock.Elapsed.TotalSeconds; }
            else if (e.Button == MouseButtons.Right) tray?.ContextMenuStrip.Show(Cursor.Position);
        };
        w.Win = win;
        if (pos is PointF p) w.Pos = p;
        Crew.Add(w);
        if (!Hidden) win.Show();
        zT = 99;
        return w;
    }

    /// <summary>Passe à 1 ou 2 ouvriers : Momo arrive par le bord de l'écran, ou s'en va.</summary>
    public void SetCrew(int n, bool save = true)
    {
        if (save) { cfg.Crew = n; cfg.Save(); }
        if (n >= 2)
        {
            var back = Crew.FirstOrDefault(w => w.Leaving);
            if (back != null) { back.Leaving = false; if (!back.IsRagdoll) back.Interrupt(); back.Say("Finalement, je reste !", 2f); return; }
            if (Crew.Count >= 2) return;
            var wa = Screen.FromPoint(Point.Round(Worker.Pos)).WorkingArea;
            var m = AddWorker(Look.Momo, null);
            m.Arrive(wa, fromRight: Worker.Pos.X < wa.X + wa.Width / 2f);
        }
        else
            foreach (var w in Crew.Skip(1)) Dismiss(w);
    }

    void Dismiss(Worker w)
    {
        if (w.Leaving) return;
        if (!w.IsRagdoll) w.Interrupt();
        w.Leaving = true;
    }

    void RemoveWorker(Worker w)
    {
        w.Interrupt();
        IconMover.RestoreOwned(w);
        Crew.Remove(w);
        w.Win.Hide();
        w.Win.Dispose();
    }

    /// <summary>Un ouvrier libre au hasard (pour les actions du menu).</summary>
    public Worker Pick() => Crew.Where(w => !w.Busy && !w.Leaving).OrderBy(_ => rnd.Next()).FirstOrDefault() ?? Worker;

    /// <summary>L'ouvrier le plus proche d'un point.</summary>
    public Worker Nearest(PointF p) => Crew.Where(w => !w.Leaving).OrderBy(w => Worker.Dist(w.Pos, p)).FirstOrDefault() ?? Worker;

    /// <summary>Une icône sur laquelle quelqu'un d'autre que <paramref name="except"/> travaille déjà.</summary>
    public bool IconBusy(string name, Worker except = null)
    {
        if (name == null) return false;
        if (Benne != null && RecycleBin.Is(name)) return true; // la corbeille ne bouge pas : sa benne est à côté
        if (IconMover.Live.Any(h => h.Name == name && (except == null || h.Owner != except))) return true;
        foreach (var w in Crew)
        {
            if (w == except) continue;
            if (w.TargetIcon == name || w.Claims(name)) return true;
            if (w.Ham != null && (w.Ham.A == name || w.Ham.B == name)) return true;
        }
        return Scenes.Any(s => !s.Over && s.Uses(name));
    }

    bool TeamReady(out Worker a, out Worker b)
    {
        a = Crew.FirstOrDefault(w => !w.Leaving);
        b = a?.Mate;
        return b != null && !a.IsRagdoll && !b.IsRagdoll && !a.Building && !b.Building;
    }

    void AbortScenes() { foreach (var s in Scenes.ToList()) s.Abort(); Scenes.Clear(); }

    /// <summary>
    /// En quittant : les icônes en l'air ou dans leurs bras sont posées tout de suite dans une case libre
    /// (ou remises chez elles en mode « icônes fixes ») ; les petits mouvements sont annulés.
    /// </summary>
    void SettleAll()
    {
        try
        {
            AbortScenes();
            foreach (var w in Crew) w.Interrupt();
            Loose.FinishAll();
            Radio?.StopHops();
        }
        catch { }
        IconMover.RestoreAll();
    }

    public void ChatNow()
    {
        if (!TeamReady(out var a, out var b)) { Worker.Say(Crew.Count < 2 ? "Je suis tout seul, moi…" : "Pas maintenant, on bosse !", 2.2f); return; }
        AbortScenes();
        a.Interrupt(); b.Interrupt();
        new Chat(this, a, b).Start();
    }

    public void FightNow()
    {
        if (!TeamReady(out var a, out var b)) { Worker.Say(Crew.Count < 2 ? "Me battre ? Contre qui ?" : "Pas maintenant, on bosse !", 2.2f); return; }
        AbortScenes();
        a.Interrupt(); b.Interrupt();
        if (!Duel.Possible(a, b))
        {
            a.Say(cfg.Fixed ? "Les icônes sont fixées : pas de bagarre." : IconMover.CanMove ? "Pas assez d'icônes pour se battre…" : "Les icônes sont collées (organisation auto)…", 2.4f);
            return;
        }
        new Duel(this, a, b).Start();
    }

    public void FootNow()
    {
        if (!TeamReady(out var a, out var b)) { Worker.Say(Crew.Count < 2 ? "Un foot tout seul ? Bof…" : "Pas maintenant, on bosse !", 2.2f); return; }
        AbortScenes();
        a.Interrupt(); b.Interrupt();
        if (Foot.Why(a, b) is string why) { a.Say(why, 2.4f); Trace("foot impossible : " + why); return; }
        new Foot(this, a, b).Start();
    }

    public void JuggleNow()
    {
        if (!TeamReady(out var a, out var b)) { Worker.Say(Crew.Count < 2 ? "Jongler tout seul, c'est moins drôle…" : "Pas maintenant, on bosse !", 2.2f); return; }
        AbortScenes();
        a.Interrupt(); b.Interrupt();
        if (Juggle.Why(a, b) is string why) { a.Say(why, 2.4f); Trace("jongles impossibles : " + why); return; }
        Juggle.Make(this, a, b)?.Start();
    }

    public void TeamBreak()
    {
        var lead = Pick();
        lead.SmokeNow();
        foreach (var o in Crew)
        {
            if (o == lead || o.Building || o.IsRagdoll || o.Leaving) continue;
            o.Interrupt();
            o.Enqueue(new IdleStep(0.8f), new ActionStep(w => w.PlanJoinBreak(lead)));
        }
    }

    // ------------------------------------------------------------------ boucle
    void Frame()
    {
        double now = clock.Elapsed.TotalSeconds;
        float real = (float)Math.Clamp(now - lastT, 0, 1); // temps réellement écoulé (la boucle peut tourner au ralenti)
        float dt = Math.Min(0.05f, real);                   // pas de simulation
        lastT = now;

        if (QuitAfter > 0 && now > QuitAfter || quitSignal.WaitOne(0)) { QuitAfter = 0; Quit(); return; }

        bool idle = Hidden || asleep;
        pollT += real;
        if (pollT >= (idle ? 4f : 1.5f)) { pollT = 0; var tp = Prof.Start(); Poll(); Prof.Stop("lecture des icônes", tp); }
        fsT += real;
        if (fsT >= 1f) { fsT = 0; CheckFullscreen(); }
        powerT += real;
        if (powerT >= 5f) { powerT = 0; onBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; }
        coverT += real;
        if (coverT >= 0.25f) { coverT = 0; var tc = Prof.Start(); CheckCovered(); Prof.Stop("fenêtres qui recouvrent", tc); }
        if (timer != null && timer.Interval != Pace) timer.Interval = Pace;
        Stats.Tick(real);
        Updater.Tick(this, real);
        if (Prof.Report() is string rep) Trace(rep);

        if (demoT > 0) { demoT -= dt; if (demoT <= 0) SimulateInstall(); }
        if (Test != null) RunTest(dt);

        if (Hidden || asleep) return;

        long tf = Prof.Start(), t0 = tf;
        HandleMouse(now);
        Prof.Stop("souris", t0); t0 = Prof.Start();
        foreach (var s in Scenes.ToList()) s.Tick(dt);
        Prof.Stop("scènes (bagarre, discussion)", t0);
        foreach (var w in Crew.ToList()) { t0 = Prof.Start(); w.Update(dt); Prof.Stop("logique " + w.Look.Key + " : " + w.StepName, t0); }
        t0 = Prof.Start();
        Loose.Tick(dt);
        Prof.Stop("icônes lâchées (physique)", t0); t0 = Prof.Start();
        Scenes.RemoveAll(s => s.Over);
        foreach (var s in Sites) s.Tick(dt);
        Wear.Tick(dt);
        Prof.Stop("chantiers + usure (logique)", t0); t0 = Prof.Start();
        TickRadio(dt, real);
        Benne?.Tick(dt);
        Prof.Stop("radio + benne", t0);

        foreach (var w in Crew) if (!covered.Contains(w.Win.Handle)) RenderWorker(w);
        t0 = Prof.Start();
        foreach (var s in Sites) if (!covered.Contains(s.Handle)) s.Render();
        Prof.Stop("dessin chantiers", t0); t0 = Prof.Start();
        foreach (var d in Wear.List) if (!covered.Contains(d.Handle)) d.Render();
        if (Radio != null && !Radio.Still && !covered.Contains(Radio.Handle)) Radio.Render();
        if (Benne != null && !Benne.Still && !covered.Contains(Benne.Handle)) Benne.Render();
        Prof.Stop("dessin dégâts + radio", t0);

        for (int i = Sites.Count - 1; i >= 0; i--)
        {
            if (!Sites[i].Finished) continue;
            Sites[i].Close();
            Sites[i].Dispose();
            Sites.RemoveAt(i);
        }
        for (int i = Crew.Count - 1; i >= 1; i--)
            if (Crew[i].Gone) RemoveWorker(Crew[i]);

        zT += dt;
        if (zT >= 0.25f) { zT = 0; t0 = Prof.Start(); ZOrder(); Prof.Stop("ordre des fenêtres", t0); }
        Prof.Frame(tf, () => string.Join(",", Crew.Select(w => w.Look.Key[..2] + ":" + w.StepName + "/" + w.St.Pose + (w.Talking ? "+bulle" : ""))) + (Loose.Count > 0 ? $",vol{Loose.Count}" : ""));
    }

    /// <summary>
    /// Quelles fenêtres sont entièrement cachées sous une fenêtre (agrandie, le plus souvent) ? Si c'est le cas de
    /// toutes, l'équipe s'endort : plus de calcul ni de dessin jusqu'à ce que le bureau réapparaisse.
    /// </summary>
    void CheckCovered()
    {
        bool was = asleep;
        covered.Clear();
        asleep = false;
        bool visibleForSure = Hidden || Test != null || cfg.OnTop || cfg.ForceTop || Native.IsDesktopForeground() || Crew.Any(w => w.MousePending || w.MouseGrabbing);
        if (!visibleForSure)
        {
            var opaque = Native.OpaqueWindows();
            int margin = (int)(40 * Scale);
            var cloaked = new Dictionary<IntPtr, bool>();
            bool Hid(Rectangle r)
            {
                if (r.Width <= 1 || r.Height <= 1) return true; // rien dessiné
                r.Inflate(margin, margin);
                foreach (var (h, o) in opaque)
                {
                    if (!o.Contains(r)) continue;
                    if (!cloaked.TryGetValue(h, out bool c)) cloaked[h] = c = Native.IsCloaked(h);
                    if (!c) return true;
                }
                return false;
            }
            static Rectangle Rect(IntPtr h) => Native.GetWindowRect(h, out var r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;
            foreach (var w in Crew) if (Hid(w.RenderBounds())) covered.Add(w.Win.Handle);
            foreach (var s in Sites) if (Hid(Rect(s.Handle))) covered.Add(s.Handle);
            foreach (var d in Wear.List) if (Hid(Rect(d.Handle))) covered.Add(d.Handle);
            if (Radio != null && Hid(Rect(Radio.Handle))) covered.Add(Radio.Handle);
            if (Benne != null && Hid(Rect(Benne.Handle))) covered.Add(Benne.Handle);
            asleep = Crew.Count > 0 && covered.Count == Crew.Count + Sites.Count + Wear.List.Count + (Radio != null ? 1 : 0) + (Benne != null ? 1 : 0);
        }
        if (asleep) Radio?.StopHops();
        if (asleep == was) return;
        Trace(asleep ? "asleep (desktop covered)" : "awake");
        if (!asleep) { lastT = clock.Elapsed.TotalSeconds; zT = 99; }
    }

    static void RenderWorker(Worker w)
    {
        long t0 = Prof.Start();
        var b = w.RenderBounds();
        var g = w.Win.Begin(b.Width, b.Height);
        g.TranslateTransform(-b.X, -b.Y);
        Prof.Stop("dessin : préparation surface", t0);
        w.Draw(g);
        t0 = Prof.Start();
        w.Win.End(g, b.X, b.Y);
        Prof.Stop("dessin : envoi à Windows (ULW)", t0);
    }

    /// <summary>Clic court = on le taquine ; clic maintenu ou glissé = on l'attrape (ragdoll) et on peut le lancer.</summary>
    void HandleMouse(double now)
    {
        var cur = Cursor.Position;
        int vk = SystemInformation.MouseButtonsSwapped ? 0x02 : 0x01;
        bool down = (GetAsyncKeyState(vk) & 0x8000) != 0;
        foreach (var w in Crew.ToList())
        {
            if (w.MousePending)
            {
                float dx = cur.X - w.DownPos.X, dy = cur.Y - w.DownPos.Y;
                if (!down) { w.MousePending = false; w.Poke(); }
                else if (w.Driving) { w.MousePending = false; w.Poke(); } // on ne sort pas le conducteur de sa cabine
                else if (dx * dx + dy * dy > 25 || now - w.DownT > 0.18) { w.MousePending = false; w.MouseGrabbing = true; w.BeginGrab(cur); }
            }
            if (w.MouseGrabbing)
            {
                if (down) w.DragTo(cur);
                else { w.MouseGrabbing = false; w.EndGrab(); }
            }
            w.Win.SetInteractive(w.MousePending || w.MouseGrabbing || w.HitBox().Contains(cur));
        }
    }

    /// <summary>
    /// Par défaut les ouvriers vivent "sur le bureau" : juste au-dessus du fond d'écran et des icônes,
    /// mais derrière toutes les fenêtres. Quand le bureau a le focus (clic dessus, Win+D) ils passent devant.
    /// </summary>
    void ZOrder()
    {
        bool top = cfg.OnTop || cfg.ForceTop || Native.IsDesktopForeground();
        const uint f = Native.SWP_ZORDER_ONLY;
        // ordre de haut en bas : ouvriers, chantiers, dégâts
        if (top)
        {
            foreach (var d in Wear.List) Native.SetWindowPos(d.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, f);
            foreach (var s in Sites) Native.SetWindowPos(s.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, f);
            if (Radio != null) Native.SetWindowPos(Radio.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, f);
            if (Benne != null) Native.SetWindowPos(Benne.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, f);
            foreach (var w in Crew) Native.SetWindowPos(w.Win.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, f);
        }
        else
        {
            if (wasTop)
            {
                foreach (var w in Crew) Native.SetWindowPos(w.Win.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, f);
                foreach (var s in Sites) Native.SetWindowPos(s.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, f);
                if (Radio != null) Native.SetWindowPos(Radio.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, f);
                if (Benne != null) Native.SetWindowPos(Benne.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, f);
                foreach (var d in Wear.List) Native.SetWindowPos(d.Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, f);
            }
            foreach (var w in Crew) Native.SetWindowPos(w.Win.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, f);
            if (Radio != null) Native.SetWindowPos(Radio.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, f);
            if (Benne != null) Native.SetWindowPos(Benne.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, f);
            foreach (var s in Sites) Native.SetWindowPos(s.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, f);
            foreach (var d in Wear.List) Native.SetWindowPos(d.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, f);
        }
        wasTop = top;
    }

    /// <summary>Jeu ou vidéo en plein écran : l'équipe se fait discrète (et se met en pause).</summary>
    void CheckFullscreen()
    {
        bool fs = cfg.Discreet && Native.FullscreenForeground();
        if (fs == autoHidden) return;
        autoHidden = fs;
        ApplyVisibility();
    }

    void ApplyVisibility()
    {
        bool show = !Hidden;
        foreach (var w in Crew) { if (show) w.Win.Show(); else w.Win.Hide(); }
        foreach (var s in Sites) { if (show) s.Show(); else s.Hide(); }
        if (Radio != null) { if (show) Radio.Show(); else { Radio.StopHops(); Radio.Hide(); } }
        if (Benne != null) { if (show) Benne.Show(); else Benne.Hide(); }
        Wear.SetVisible(show);
        if (show) { zT = 99; lastT = clock.Elapsed.TotalSeconds; }
    }

    public void SetHidden(bool h)
    {
        hidden = h;
        if (h) foreach (var w in Crew) w.Interrupt();
        ApplyVisibility();
    }

    // ------------------------------------------------------------------ icônes
    void Poll()
    {
        if (!DesktopIcons.TryRead(out var list, out var lv)) return;
        uint d = Native.GetDpiForWindow(lv);
        if (d > 0) dpi = d / 96f;

        var dict = new Dictionary<string, DesktopIcon>();
        foreach (var ic in list) dict.TryAdd(ic.Name, ic);

        bool reset = known == null || lv != lastLv;
        if (!reset && list.Count == 0 && known.Count > 2) return; // explorer en train de redémarrer
        Icons = list;
        byName = dict;
        Grid = IconGrid.Build(list);
        UpdateBenne();
        if (reset) { known = new HashSet<string>(dict.Keys); missing.Clear(); lastLv = lv; return; }

        var fresh = dict.Keys.Where(k => !known.Contains(k)).ToList();
        foreach (var k in fresh) known.Add(k);
        foreach (var k in known.ToList())
        {
            if (dict.ContainsKey(k)) { missing.Remove(k); continue; }
            missing[k] = missing.GetValueOrDefault(k) + 1;
            if (missing[k] >= 3) { known.Remove(k); missing.Remove(k); }
        }

        // Plus de 6 icônes d'un coup = rafraîchissement/synchro, pas une installation.
        if (fresh.Count > 0 && fresh.Count <= 6 && !Hidden)
            foreach (var k in fresh) StartSite(k);
    }

    public void StartSite(string name)
    {
        if (Sites.Any(s => s.Name == name && s.Active)) return;
        var s = new Site(this, name);
        s.Show();
        Sites.Add(s);
        var at = GlyphOf(name) is RectangleF g ? Worker.Center(g) : Worker.Pos;
        Crew.Where(w => !w.Busy && !w.Leaving).OrderBy(w => Worker.Dist(w.Pos, at)).FirstOrDefault()?.NotifyNewSite();
    }

    public Site NextWaitingSite() => Sites.FirstOrDefault(s => s.Active && !s.Claimed);

    /// <summary>Un chantier où un collègue travaille seul et qui n'est pas près de finir.</summary>
    public Site SiteToHelp(Worker w) =>
        Sites.FirstOrDefault(s => s.Active && s.Claimed && s.Helper == null && s.Progress < 0.6f && Crew.Any(c => c != w && c.Building));

    public DesktopIcon IconOf(string name) => name != null && byName.TryGetValue(name, out var ic) ? ic : null;

    public RectangleF? GlyphOf(string name) => name != null && byName.TryGetValue(name, out var ic) ? ic.Glyph : null;

    /// <summary>Position actuelle de l'icône, y compris pendant qu'on la déplace.</summary>
    public RectangleF? GlyphNow(string name)
    {
        if (name == null) return null;
        var h = IconMover.Live.FirstOrDefault(x => x.Name == name);
        return h != null ? h.Glyph : GlyphOf(name);
    }

    /// <summary>Une icône vient d'être posée ailleurs pour de bon : on met à jour sans attendre la prochaine lecture.</summary>
    public void Moved(string name, RectangleF glyph)
    {
        if (!byName.TryGetValue(name, out var ic)) return;
        int dx = (int)MathF.Round(glyph.X - ic.Glyph.X), dy = (int)MathF.Round(glyph.Y - ic.Glyph.Y);
        var n = ic with { Glyph = glyph, Box = new Rectangle(ic.Box.X + dx, ic.Box.Y + dy, ic.Box.Width, ic.Box.Height) };
        byName[name] = n;
        Icons = Icons.Select(i => i.Name == name ? n : i).ToList();
        Grid = IconGrid.Build(Icons);
        pollT = 1.2f;
    }

    public void ZOrderSoon() => zT = 99;

    // ------------------------------------------------------------------ benne à gravats
    /// <summary>
    /// Place (ou déplace) la benne dans une case libre à côté de la corbeille ; la retire s'il n'y a plus de corbeille
    /// sur le bureau, pas de case libre, ou si elle est coupée dans les Réglages. La case est réservée dans la grille.
    /// </summary>
    void UpdateBenne()
    {
        if (headless) return;
        var bin = cfg.Benne && Grid != null ? Icons.FirstOrDefault(i => RecycleBin.Is(i.Name)) : null;
        PointF? cell = null;
        if (bin != null)
        {
            var c = Worker.Center(bin.Glyph);
            var scr = Screen.FromPoint(Point.Round(c)).DeviceName;
            // la case déjà prise par la benne reste la bonne tant que la corbeille n'a pas bougé
            if (Benne != null && Near(Grid.Snap(c), Benne.Cell) && !Grid.Occupied(Benne.Cell, reserved: false)) cell = Benne.Cell;
            else
                // la case libre la plus proche (collée de préférence, sinon jusqu'à trois cases), sur la même rangée d'abord
                foreach (var (di, dj) in BenneCells)
                {
                    var n = Grid.Cell(c, di, dj);
                    if (Grid.Occupied(n) || !Grid.Fits(n, bin.Glyph.Width) || Screen.FromPoint(Point.Round(n)).DeviceName != scr) continue;
                    cell = n; break;
                }
        }
        if (cell is not PointF cc)
        {
            if (Benne != null && !Benne.TruckBusy) RemoveBenne();
            return;
        }
        IconGrid.Reserved = cc;
        float gh = bin.Glyph.Height;
        var ground = new PointF(cc.X, cc.Y + gh / 2 + 24 * Scale);
        if (Benne == null)
        {
            Benne = new BenneBox(this, cc, ground);
            if (!Hidden) Benne.Show();
            zT = 99;
            Trace($"benne posée en ({ground.X:0},{ground.Y:0}) à côté de « {bin.Name} »");
        }
        else if (Benne.Cell != cc) Benne.MoveTo(cc, ground);
    }

    static readonly (int, int)[] BenneCells =
        (from di in Enumerable.Range(-3, 7) from dj in Enumerable.Range(-2, 5)
         where di != 0 || dj != 0
         orderby Math.Abs(di) + Math.Abs(dj), Math.Abs(dj), -di
         select (di, dj)).ToArray();

    /// <summary>La case <paramref name="b"/> est assez près de la corbeille (en <paramref name="a"/>) pour garder la benne.</summary>
    bool Near(PointF a, PointF b) =>
        Grid != null && (a.X != b.X || a.Y != b.Y) && MathF.Abs(a.X - b.X) <= Grid.CX * 3 + 2 && MathF.Abs(a.Y - b.Y) <= Grid.CY * 2 + 2;

    void RemoveBenne()
    {
        if (Benne == null) return;
        foreach (var w in Crew) if (w.Activity == "benne") w.Interrupt();
        Benne.Hide();
        Benne.Dispose();
        Benne = null;
        IconGrid.Reserved = null;
    }

    public void SetBenne(bool on)
    {
        cfg.Benne = on; cfg.Save();
        if (!on) RemoveBenne(); else UpdateBenne();
    }

    /// <summary>Le gars libre le plus proche de <paramref name="at"/> fait une remarque.</summary>
    public void SayNear(PointF at, string[] lines)
    {
        var w = Crew.Where(c => c.Available && !c.Leaving).OrderBy(c => Worker.Dist(c.Pos, at)).FirstOrDefault();
        w?.Say(lines[rnd.Next(lines.Length)], 2.4f);
    }

    // ------------------------------------------------------------------ radio de chantier
    /// <summary>Pose la radio (sa propre fenêtre) ; faux si elle est déjà là ou coupée dans les Réglages.</summary>
    public bool PlaceRadio(PointF at)
    {
        if (Radio != null || !cfg.Radio || headless) return false;
        Radio = new RadioBox(this, at);
        if (!Hidden) Radio.Show();
        zT = 99;
        Trace($"radio posée en ({at.X:0},{at.Y:0})");
        return true;
    }

    void RemoveRadio()
    {
        if (Radio == null) return;
        foreach (var w in Crew) if (w.Dancing || w.Activity is "dance" or "radio") w.Interrupt();
        Radio.StopHops();
        Radio.Hide();
        Radio.Dispose();
        Radio = null;
        AudioMeter.Close();
        Ear.Playing = false;
    }

    public void SetRadio(bool on)
    {
        cfg.Radio = on; cfg.Save();
        if (!on) RemoveRadio();
    }

    /// <summary>
    /// Une fois la radio posée : lit le niveau du son de sortie, et quand de la musique passe, les gars libres
    /// viennent danser (et les icônes proches sautillent). Rien de tout ça quand l'équipe est cachée (plein écran…).
    /// </summary>
    void TickRadio(float dt, float real)
    {
        foreach (var w in Crew) if (w.Activity == "radio" && !cfg.Radio) w.Interrupt();
        if (!cfg.Radio) return;
        bool was = Ear.Playing;
        Ear.Tick(dt, Ear.Fake > 0 ? 0 : AudioMeter.Peak(real));
        if (Ear.Playing != was) Trace(Ear.Playing ? "radio: musique !" : "radio: plus de musique");
        bool started = Ear.Playing && !was;
        if (Radio == null)
        {
            // de la musique et pas encore de radio : le premier libre va la poser (puis danse)
            if (Ear.Playing && !Crew.Any(w => w.Activity == "radio")
                && Crew.Where(w => w.Available && !w.Busy && !w.Leaving).OrderBy(w => w.Activity is "idle" or "wander" ? 0 : 1).FirstOrDefault() is Worker p)
            {
                p.Interrupt();
                p.PlanRadio();
            }
            return;
        }
        Radio.Tick(dt, Ear, Crew.Any(w => w.Dancing));
        danceT -= dt;
        if (started)
        {
            // la musique démarre : ceux qui sont libres y vont tout de suite
            danceT = 5f;
            foreach (var w in Crew)
                if (w.Available && !w.Busy && !w.Leaving && !w.Dancing && w.SinceDance > 20 && w.Activity != "radio") { w.Interrupt(); w.PlanDance(); }
            return;
        }
        if (!Ear.Playing || danceT > 0) return;
        danceT = Test != null ? 2f : 5f;
        foreach (var w in Crew)
            if (w.CanDance && (Test != null || rnd.NextDouble() < 0.3)) { w.Interrupt(); w.PlanDance(); }
    }

    // ---- mode test (--test=rag|carry|sweep|nap|coffee|travel|hammock|tidy|fight|chat|lunch|team|dust|web|crack|leak|stain) ----
    public string Test;
    /// <summary>--quit=N : quitte proprement après N secondes (pour les tests).</summary>
    public double QuitAfter;
    /// <summary>--trace=fichier : journal des scènes (pour les tests).</summary>
    public string TracePath;
    public void Trace(string msg)
    {
        if (TracePath == null) return;
        try { File.AppendAllText(TracePath, $"{clock.Elapsed.TotalSeconds,7:0.00} {msg}\n"); } catch { }
    }
    float testT; int testStage; PointF testFrom;

    void RunTest(float dt)
    {
        testT += dt;
        if (Test == "rag")
        {
            if (testStage == 0 && testT > 1.5f)
            {
                testStage = 1;
                testFrom = Worker.ToWorld(new PointF(0, -60));
                Worker.BeginGrab(Point.Round(testFrom));
            }
            else if (testStage == 1 && testT < 3.2f)
            {
                float k = testT - 1.5f;
                Worker.DragTo(Point.Round(new PointF(testFrom.X + MathF.Sin(k * 5f) * 90 * Scale, testFrom.Y - k * 140 * Scale)));
            }
            else if (testStage == 1)
            {
                testStage = 2;
                Worker.DragTo(Point.Round(new PointF(testFrom.X + 260 * Scale, testFrom.Y - 300 * Scale)));
                Worker.Update(0.016f);
                Worker.EndGrab();
            }
            return;
        }
        if (Test == "secoue")
        {
            // on l'attrape, on le secoue fort ~2 s, on le lâche : super rebonds puis rayon
            if (testStage == 0 && testT > 1.5f)
            {
                testStage = 1;
                testFrom = Worker.ToWorld(new PointF(0, -60));
                Worker.BeginGrab(Point.Round(testFrom));
            }
            else if (testStage == 1 && testT < 4f)
            {
                float k = testT - 1.5f;
                Worker.DragTo(Point.Round(new PointF(testFrom.X + MathF.Sin(k * 26f) * 110 * Scale, testFrom.Y - 160 * Scale + MathF.Cos(k * 17f) * 40 * Scale)));
            }
            else if (testStage == 1)
            {
                testStage = 2;
                Trace($"lâché, survolté={Worker.Charged}");
                Worker.EndGrab();
            }
            return;
        }
        if (Test == "crew")
        {
            if (testStage == 0 && testT > 1.5f) { testStage = 1; SetCrew(1, false); Trace($"dismiss: crew={Crew.Count} leaving={Crew.Count(w => w.Leaving)}"); }
            if (testStage == 1 && Crew.Count == 1) { testStage = 2; Trace($"Momo gone at {testT:0.0}s"); }
            if (testStage == 2 && testT > 16f) { testStage = 3; SetCrew(2, false); Trace($"recalled: crew={Crew.Count} momo at {Crew[^1].Pos}"); }
            if (testStage == 3 && testT > 24f) { testStage = 4; Trace($"momo now at {Crew[^1].Pos} act={Crew[^1].Activity}"); }
            return;
        }
        if (testStage == 30)
        {
            if (testT > 3) { RecycleBin.FakeItems = 0; testStage = 31; Trace("camion test: corbeille « vidée »"); }
            return;
        }
        if (testStage == 20)
        {
            if (Radio != null) { testStage = 21; testT = 0; Ear.Fake = 22f; foreach (var w in Crew) w.SinceDance = 99; Trace("radio test: musique simulée 22 s"); }
            return;
        }
        if (testStage == 21)
        {
            if (testT > 6 && testStage == 21) { testStage = 22; Trace($"radio test: dansent={Crew.Count(w => w.Dancing)} sautillent={Radio?.Hopping}"); }
            return;
        }
        if (testStage == 10)
        {
            if (Worker.CarryingIcon && Worker.St.Pose == Pose.Walk)
            {
                testStage = 11; testT = 0;
                testFrom = Worker.ToWorld(new PointF(0, -60));
                Trace($"grab while carrying at {Worker.Pos}");
                Worker.NextKick = true;
                Worker.BeginGrab(Point.Round(testFrom));
            }
            return;
        }
        if (testStage == 11)
        {
            float k = testT;
            Worker.DragTo(Point.Round(new PointF(testFrom.X + k * 200 * Scale, testFrom.Y - k * 260 * Scale)));
            if (k > 0.5f) { testStage = 12; Worker.EndGrab(); Trace($"released, loose={Loose.Count}"); }
            return;
        }
        if (testStage == 0 && testT > 1.5f)
        {
            testStage = 1;
            var wa = Screen.PrimaryScreen.WorkingArea;
            if (Test is "fight" or "chat" or "team" or "foot" or "jongle")
            {
                if (Crew.Count < 2) AddWorker(Look.Momo, null);
                float cx = wa.X + wa.Width / 2f, y = wa.Bottom - 40 * Scale;
                Crew[0].Interrupt(); Crew[1].Interrupt();
                Crew[0].Pos = new PointF(cx - 200 * Scale, y);
                Crew[1].Pos = new PointF(cx + 200 * Scale, y);
                if (Test == "fight") FightNow();
                else if (Test == "chat") ChatNow();
                else if (Test == "foot") FootNow();
                else if (Test == "jongle") JuggleNow();
                else TeamBreak();
                return;
            }
            Worker.Pos = new PointF(wa.Left + 260 * Scale, wa.Top + 420 * Scale);
            switch (Test)
            {
                case "carry": Worker.CarryNow(); break;
                case "sweep": Worker.SweepNow(); break;
                case "nap": Worker.NapNow(); break;
                case "coffee": Worker.Interrupt(); Worker.PlanBreak(Prop.Coffee); break;
                case "lunch": Worker.Interrupt(); Worker.PlanLunch(); break;
                case "travel": Worker.TravelNow(); break;
                case "hammock": Worker.HammockNow(); break;
                case "tidy": Worker.TidyNow(); break;
                case "push": Worker.PushNow(); break;
                case "tele": Worker.TeleNow(); break;
                case "brouette": BarrowJob.ForceFall = true; Worker.BarrowNow(); break;
                case "benne": // une poussière à nettoyer, puis le sac de gravats à la benne
                {
                    if (Benne == null) { Trace("benne test: pas de benne (corbeille absente ?)"); break; }
                    var d = Wear.Spawn(WearKind.Dust);
                    Worker.Interrupt(); Worker.PlanFix(d); Worker.PlanSack();
                    break;
                }
                case "camion": // simule une corbeille vidée : le camion vient échanger la benne (aucun fichier touché)
                    if (Benne == null) { Trace("camion test: pas de benne (corbeille absente ?)"); break; }
                    RecycleBin.FakeItems = 30; testStage = 30; testT = 0;
                    break;
                case "brouette-seul": BarrowJob.ForceFall = true; Worker.BarrowNow(solo: true); break;
                case "musique": // 25 s de musique simulée, sans radio posée : l'un d'eux va la poser, puis ils dansent
                    RemoveRadio(); Ear.Fake = 25f; foreach (var w in Crew) w.SinceDance = 99;
                    break;
                case "radio": // pose la radio, puis 22 s de musique simulée (aucun son n'est lu) : ils dansent, les icônes sautillent
                    if (!cfg.Radio) { Worker.Say("La radio est coupée (Réglages).", 2.4f); break; }
                    RemoveRadio();
                    Worker.RadioNow();
                    testStage = 20;
                    break;
                case "kick": Worker.Interrupt(); Worker.PlanKick(); break;
                case "rayon": Worker.Interrupt(); Worker.PlanBlast(); break; // le rayon tout seul, sans secousse
                case "drop": // il porte une icône… et on l'attrape en route : elle tombe et reste où elle tombe
                    Worker.CarryNow();
                    testStage = 10;
                    break;
                default:
                    if (Enum.TryParse<WearKind>(Test, true, out var k)) { var d = Wear.Spawn(k); Worker.Interrupt(); Worker.PlanFix(d); }
                    break;
            }
        }
    }

    public void SimulateInstall()
    {
        if (Icons.Count == 0) return;
        var ic = Icons[rnd.Next(Icons.Count)];
        StartSite(ic.Name);
    }

    // ------------------------------------------------------------------ zone de notification
    NotifyIcon BuildTray()
    {
        var menu = new ContextMenuStrip();
        var title = new ToolStripMenuItem(Brand.Name) { Enabled = false, Font = new Font(SystemFonts.MenuFont, FontStyle.Bold) };
        menu.Items.Add(title);
        menu.Items.Add(new ToolStripSeparator());
        var chef = new ToolStripMenuItem("Missions du chantier…", null, (_, _) => OpenChef("missions")) { Font = new Font(SystemFonts.MenuFont, FontStyle.Bold) };
        menu.Items.Add(chef);
        menu.Items.Add("Personnaliser l'équipe…", null, (_, _) => OpenChef("equipe"));
        menu.Items.Add("Réglages…", null, (_, _) => OpenChef("reglages"));
        menu.Items.Add("Rapport de chantier…", null, (_, _) => OpenChef("rapport"));
        menu.Items.Add(new ToolStripSeparator());
        var hide = new ToolStripMenuItem("Masquer l'équipe");
        hide.Click += (_, _) => SetHidden(!hidden);
        menu.Items.Add(hide);
        menu.Items.Add("Quitter", null, (_, _) => Quit());
        menu.Opening += (_, _) => hide.Checked = hidden;

        var ni = new NotifyIcon { Icon = MakeTrayIcon(), Text = Brand.Name, ContextMenuStrip = menu, Visible = true };
        ni.DoubleClick += (_, _) => OpenChef("missions");
        return ni;
    }

    // ------------------------------------------------------------------ actions du bureau du chef
    public void OpenChef(string tab) => ChefForm.Display(this, tab);

    /// <summary>Petite bulle de la zone de notification.</summary>
    public void Tip(string title, string text) => tray?.ShowBalloonTip(5000, title, text, ToolTipIcon.Info);

    public void Quit()
    {
        if (tray != null) tray.Visible = false;
        Application.Exit();
    }

    /// <summary>L'ouvrier dont c'est la tenue (null s'il n'est pas sur le chantier).</summary>
    public Worker ByKey(string key) => Crew.FirstOrDefault(w => w.Look.Key == key && !w.Leaving);

    public void SetFixed(bool on)
    {
        if (cfg.Fixed == on) return;
        cfg.Fixed = on; cfg.Save();
        if (!on) return;
        // plus le droit de déplacer : on arrête ce qui déplace des icônes (elles reviennent chez elles)
        foreach (var s in Scenes.Where(s => s is Duel or Foot or Juggle).ToList()) s.Abort();
        foreach (var w in Crew) if (w.MovesIcons) w.Interrupt();
        Loose.SendHome();
        Pick().Say("Compris, on ne touche plus aux icônes.", 2.4f);
    }

    public void SetFights(bool on)
    {
        cfg.Fights = on; cfg.Save();
        if (!on) foreach (var s in Scenes.OfType<Duel>().ToList()) s.Abort();
    }

    public void SetOnTop(bool on) { cfg.OnTop = on; cfg.Save(); zT = 99; }
    public void SetDiscreet(bool on) { cfg.Discreet = on; cfg.Save(); fsT = 99; }

    public void UndoIconMoves()
    {
        AbortScenes();
        foreach (var w in Crew) w.Interrupt();
        int n = IconMover.UndoMoves();
        pollT = 99;
        Worker.Say(n > 0 ? "Bon… je remets tout comme avant." : "Tout est déjà à sa place.", 2.4f);
    }

    public void SnapLayout()
    {
        int n = IconMover.SaveLayout();
        Worker.Say(n > 0 ? $"Clic ! {n} icônes notées." : "Pas d'icônes à photographier…", 2.2f);
    }

    public void RestorePhoto()
    {
        AbortScenes();
        foreach (var w in Crew) w.Interrupt();
        int n = IconMover.RestoreLayout();
        pollT = 99;
        Worker.Say(n > 0 ? "Et voilà, comme sur la photo !" : "Rien à changer.", 2.4f);
    }

    public static bool AutoStart
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(RunName) != null;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
            else k.DeleteValue(RunName, false);
        }
    }

    public static Icon MakeTrayIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.ScaleTransform(1.12f, 1.12f);
            Art.Toolbox(g, 14.3f, 6f, 24f, 15f);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        timer?.Stop();
        SettleAll();
        quitSignal.Dispose();
        IconMover.Close();
        Stats.Save();
        if (tray != null) { tray.Visible = false; tray.Dispose(); }
        foreach (var s in Sites) s.Dispose();
        Wear.Dispose();
        Radio?.Dispose();
        Benne?.Dispose();
        AudioMeter.Close();
        foreach (var w in Crew) w.Win.Dispose();
    }
}
