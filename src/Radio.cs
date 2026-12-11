using System.Runtime.InteropServices;

namespace Ouvrier;

/// <summary>
/// Niveau du son qui sort des haut-parleurs : <c>IAudioMeterInformation</c> du périphérique de rendu par défaut
/// (le petit vumètre du mélangeur de volume). On lit seulement ce niveau crête : rien n'est enregistré,
/// aucun micro n'est ouvert, aucun son n'est capturé ni analysé.
/// </summary>
static class AudioMeter
{
    /// <summary>Un vumètre par sortie active (haut-parleurs, casque, écran…) : la musique ne passe pas toujours par celle par défaut.</summary>
    static readonly List<IAudioMeterInformation> meters = new();
    static float retryT;

    /// <summary>Niveau crête actuel (0..1, le plus fort de toutes les sorties), 0 s'il n'y a pas de sortie audio.</summary>
    public static float Peak(float dt)
    {
        retryT -= dt;
        // on rouvre de temps en temps pour suivre un changement de sortie (casque branché…)
        if (retryT <= 0) { retryT = meters.Count == 0 ? 5 : 10; Open(); }
        float max = 0;
        try
        {
            foreach (var m in meters)
                if (m.GetPeakValue(out float p) == 0) max = MathF.Max(max, p);
        }
        catch { Close(); return 0; }
        return Math.Clamp(max, 0, 1);
    }

    static void Open()
    {
        Close();
        object en = null;
        IMMDeviceCollection col = null;
        try
        {
            en = new MMDeviceEnumeratorCom();
            if (((IMMDeviceEnumerator)en).EnumAudioEndpoints(0 /* eRender */, 1 /* DEVICE_STATE_ACTIVE */, out col) != 0 || col == null) return;
            col.GetCount(out int n);
            for (int i = 0; i < n && i < 8; i++)
            {
                if (col.Item(i, out var dev) != 0 || dev == null) continue;
                try
                {
                    var iid = typeof(IAudioMeterInformation).GUID;
                    if (dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var o) == 0 && o is IAudioMeterInformation m) meters.Add(m);
                }
                finally { Marshal.ReleaseComObject(dev); }
            }
        }
        catch { Close(); }
        finally
        {
            if (col != null) Marshal.ReleaseComObject(col);
            if (en != null) Marshal.ReleaseComObject(en);
        }
    }

    public static void Close()
    {
        foreach (var m in meters) try { Marshal.ReleaseComObject(m); } catch { }
        meters.Clear();
        retryT = 0;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int Item(int i, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
}

/// <summary>
/// « Y'a de la musique ? » à partir du seul niveau de sortie : du son presque sans interruption pendant quelques
/// secondes = de la musique (un bip de notification ne suffit pas). Le tempo vient des pointes de niveau.
/// </summary>
class MusicEar
{
    public float Level;
    public bool Playing;
    /// <summary>1 sur le temps, retombe vite à 0.</summary>
    public float Beat;
    /// <summary>Vrai pendant l'image où tombe un temps.</summary>
    public bool Hit;
    /// <summary>Position entre deux temps (0..1).</summary>
    public float Phase;
    /// <summary>Tests (--test=radio) : secondes de « musique » simulée (aucun son n'est lu).</summary>
    public float Fake;
    float on, off, avg, since, period = 0.5f, fakeT;

    public void Tick(float dt, float peak)
    {
        if (Fake > 0)
        {
            Fake -= dt;
            fakeT += dt;
            float k = fakeT * 2.1f % 1f;
            peak = 0.18f + (k < 0.12f ? 0.6f : 0.1f * MathF.Sin(fakeT * 13));
        }
        Level = peak;
        if (peak > 0.01f) { on += dt; off = 0; }
        else { off += dt; if (off > 1.5f) on = 0; }
        bool was = Playing;
        if (!Playing && on > 2.5f) Playing = true;
        if (Playing && off > 3.5f) Playing = false;
        if (Playing && !was) { since = 0; Phase = 0; }

        // tempo : une pointe nette au-dessus du niveau moyen = un temps ; sinon on garde le rythme tout seul
        avg += (peak - avg) * MathF.Min(1, dt * 3);
        since += dt;
        Hit = false;
        if (peak > avg * 1.35f && peak > 0.03f && since > 0.28f)
        {
            if (since < 1.2f) period += (since - period) * 0.3f;
            Hit = true;
        }
        else if (since > period * 1.5f) Hit = true;
        if (Hit) { since = 0; Beat = 1; }
        Beat = MathF.Max(0, Beat - dt * 5);
        Phase = Math.Clamp(since / MathF.Max(0.25f, period), 0, 1);
        if (!Playing) { Hit = false; Beat = 0; }
    }
}

/// <summary>
/// La radio de chantier posée sur la barre des tâches (sa propre fenêtre transparente). Quand de la musique passe
/// et qu'ils dansent, les icônes proches sautillent en rythme : petits décalages, puis retour exact à leur place.
/// </summary>
class RadioBox : LayeredWindow
{
    readonly App app;
    /// <summary>Milieu du bas de la radio (écran), sur le bord de la barre des tâches.</summary>
    public PointF Pos { get; }
    readonly Particles fx = new();
    float time, noteT, pump, grabCd, pop = 1;
    class Hop { public IconHandle H; public float T = 9; }
    readonly List<Hop> hops = new();
    static readonly Color[] NoteCols = { Color.FromArgb(255, 214, 40), Color.FromArgb(255, 255, 255), Color.FromArgb(120, 210, 255), Color.FromArgb(255, 140, 110) };
    static readonly Random R = new();

    public RadioBox(App app, PointF pos) { this.app = app; Pos = pos; }

    /// <summary>Icônes en train de sautiller (tenues par la radio).</summary>
    public int Hopping => hops.Count;

    public void Tick(float dt, MusicEar ear, bool dancing)
    {
        float S = app.Scale;
        time += dt;
        pop = MathF.Max(0, pop - dt * 3);
        fx.Update(dt);
        pump = ear.Playing ? MathF.Max(ear.Beat, pump - dt * 6) : MathF.Max(0, pump - dt * 6);
        if (ear.Playing)
        {
            noteT -= dt;
            if (noteT <= 0)
            {
                noteT = Particles.Rnd(0.3f, 0.65f);
                fx.Note(Pos.X + Particles.Rnd(-18, 18) * S, Pos.Y - 50 * S, S, NoteCols[R.Next(NoteCols.Length)]);
            }
        }
        if (dancing && ear.Playing) HopIcons(dt, ear);
        else if (hops.Count > 0) StopHops();
    }

    void HopIcons(float dt, MusicEar ear)
    {
        float S = app.Scale;
        grabCd -= dt;
        if (hops.Count == 0 && grabCd <= 0 && app.Grid is IconGrid grid)
        {
            grabCd = 3;
            // les icônes proches de la radio (sur son écran), au plus cinq
            float range = 3.6f * MathF.Max(grid.CX, grid.CY);
            var scr = Screen.FromPoint(Point.Round(Pos)).DeviceName;
            foreach (var ic in app.Icons.Where(i => !app.IconBusy(i.Name) && Screen.FromPoint(Point.Round(Worker.Center(i.Glyph))).DeviceName == scr)
                                        .Select(i => (I: i, D: Worker.Dist(Worker.Center(i.Glyph), Pos)))
                                        .Where(x => x.D < range).OrderBy(x => x.D).Take(5).Select(x => x.I))
            {
                var h = IconHandle.Grab(ic);
                if (h == null) continue;
                h.Owner = this;
                h.Light = true;
                hops.Add(new Hop { H = h });
            }
            if (hops.Count > 0) app.Trace($"radio: {hops.Count} icônes sautillent ({string.Join(", ", hops.Select(x => x.H.Name))})");
        }
        float amp = (3.5f + 3f * Math.Clamp(ear.Level * 2, 0, 1)) * S;
        for (int k = 0; k < hops.Count; k++)
        {
            var hp = hops[k];
            if (ear.Hit) hp.T = -k * 0.045f;
            hp.T += dt;
            float y = hp.T >= 0 && hp.T < 0.22f ? -MathF.Sin(hp.T / 0.22f * MathF.PI) * amp : 0;
            hp.H.Offset(0, y);
        }
    }

    /// <summary>Toutes les icônes qui sautillaient reviennent exactement à leur place.</summary>
    public void StopHops()
    {
        if (hops.Count == 0) return;
        int n = hops.Count, exact = 0;
        foreach (var hp in hops)
        {
            hp.H.Restore();
            if (app.TracePath != null)
            {
                int i = IconMover.Find(hp.H.Name, -1);
                if (i >= 0 && IconMover.TryGetPos(i, out var p) && p == hp.H.OrigPos) exact++;
            }
        }
        hops.Clear();
        grabCd = 1.5f;
        if (app.TracePath != null) app.Trace($"radio: sautillements finis, {exact}/{n} icônes exactement à leur place");
    }

    public RectangleF Rect
    {
        get
        {
            float S = app.Scale;
            return new RectangleF(Pos.X - 60 * S, Pos.Y - 150 * S, 120 * S, 156 * S);
        }
    }

    bool drawn;
    /// <summary>Rien ne bouge (pas de musique, pas de notes) : inutile de redessiner.</summary>
    public bool Still => drawn && !app.Ear.Playing && pump <= 0 && pop <= 0 && fx.L.Count == 0;

    public void Render()
    {
        drawn = true;
        float S = app.Scale;
        var r = Rect;
        int wx = (int)MathF.Floor(r.X), wy = (int)MathF.Floor(r.Y);
        var g = Begin((int)MathF.Ceiling(r.Width), (int)MathF.Ceiling(r.Height));
        g.TranslateTransform(-wx, -wy);
        var s = g.Save();
        g.TranslateTransform(Pos.X, Pos.Y);
        float sc = S * (1 + MathF.Sin((1 - pop) * MathF.PI) * 0.15f * pop);
        g.ScaleTransform(sc, sc);
        Art.DrawRadio(g, time, pump, app.Ear.Level, app.Ear.Playing);
        g.Restore(s);
        fx.Draw(g);
        End(g, wx, wy);
    }
}

partial class Worker
{
    public float SinceDance = 60f;
    /// <summary>De quel côté de la radio il danse (pour que les deux ne se marchent pas dessus).</summary>
    int danceSide;
    public bool Dancing => cur is DanceStep;

    static readonly string[] RadioStart = { "Un peu de musique sur le chantier !", "Je pose la radio, ça motive.", "Allez, la radio !" };
    static readonly string[] DanceStart = { "Oh, j'adore celle-là !", "Monte le son !", "Ça, c'est de la musique !", "Allez, on se détend !" };
    static readonly string[] DanceEnd = { "Bon… au boulot.", "Allez, on y retourne.", "Elle était bien, celle-là." };

    /// <summary>Peut aller danser maintenant (libre, pas dansé depuis un moment, radio sur son écran).</summary>
    public bool CanDance => Available && !Leaving && SinceDance > (App.Test != null ? 40 : 90) && App.Radio is RadioBox r
                            && Screen.FromPoint(Point.Round(r.Pos)).DeviceName == Screen.FromPoint(Point.Round(Pos)).DeviceName;

    /// <summary>Où poser la radio : sur le bord de la barre des tâches, à côté des icônes les plus basses.</summary>
    PointF RadioSpot()
    {
        var wa = Screen.FromPoint(Point.Round(Pos)).WorkingArea;
        var low = App.Icons.Where(i => wa.Contains(Point.Round(Center(i.Glyph)))).OrderByDescending(i => i.Glyph.Bottom).FirstOrDefault();
        float cx = App.Grid?.CX ?? 80 * S;
        float x = low != null ? Center(low.Glyph).X + cx * 0.95f : wa.Left + wa.Width * 0.3f;
        return new PointF(Math.Clamp(x, wa.Left + 90 * S, wa.Right - 90 * S), wa.Bottom - 1);
    }

    /// <summary>Il pose la radio sur la barre des tâches.</summary>
    public void PlanRadio()
    {
        if (App.Radio != null || !App.Cfg.Radio) { PlanWander(); return; }
        Activity = "radio";
        var spot = RadioSpot();
        int side = spot.X >= Pos.X ? 1 : -1;
        var stand = new PointF(spot.X - side * 42 * S, spot.Y - 3 * S);
        Say(Pick(RadioStart), 2.4f);
        Enqueue(new WalkStep(() => stand, 85),
                new ActionStep(w => { w.Facing = side; }),
                new SurpriseStep(0.35f),
                new ActionStep(w =>
                {
                    if (!w.App.PlaceRadio(spot)) return;
                    w.Fx.Dust(spot.X - 14 * w.S, spot.Y, w.S);
                    w.Fx.Dust(spot.X + 14 * w.S, spot.Y, w.S);
                    w.Say(w.App.Ear.Playing ? "Oh, y'a déjà du son !" : "Et voilà. Mets-nous un peu de musique !", 2.6f);
                }),
                new ThumbsStep(1.2f),
                new IdleStep(0.5f),
                new ActionStep(w => { if (w.App.Ear.Playing && w.App.Radio != null) w.PlanDance(); }));
    }

    /// <summary>Il va danser à côté de la radio tant que la musique passe (pas trop longtemps : il y a du boulot).</summary>
    public void PlanDance()
    {
        if (App.Radio is not RadioBox r) { PlanWander(); return; }
        Activity = "dance";
        int side = Pos.X < r.Pos.X ? -1 : 1;
        var mate = Mate;
        if (mate != null && (mate.Dancing || mate.Activity == "dance") && mate.danceSide == side) side = -side;
        danceSide = side;
        var wa = Screen.FromPoint(Point.Round(r.Pos)).WorkingArea;
        var spot = new PointF(Math.Clamp(r.Pos.X + side * Rf(56, 74) * S, wa.Left + 30 * S, wa.Right - 30 * S), r.Pos.Y - 3 * S);
        if (R.NextDouble() < 0.7) Say(Pick(DanceStart), 2f);
        Stat("danses");
        Enqueue(new WalkStep(() => spot, 100),
                new DanceStep(Rf(15, 30)),
                new ActionStep(w => w.Say(Pick(DanceEnd), 2f)),
                new IdleStep(0.5f));
    }

    public void RadioNow()
    {
        if (Busy) return;
        if (!App.Cfg.Radio) { Say("La radio est coupée (Réglages).", 2.2f); return; }
        Interrupt();
        if (App.Radio == null) { PlanRadio(); return; }
        if (App.Ear.Playing) { PlanDance(); return; }
        var r = App.Radio;
        var spot = new PointF(r.Pos.X + (Pos.X < r.Pos.X ? -60 : 60) * S, r.Pos.Y - 3 * S);
        Say("La radio est posée. Mets un peu de musique !", 2.6f);
        Enqueue(new WalkStep(() => spot, 85), new IdleStep(2f));
    }
}

/// <summary>Il danse sur la musique (le rythme vient du niveau du son de sortie).</summary>
class DanceStep(float maxT) : Step
{
    float t, quiet;
    int beats;

    public override void Begin(Worker w)
    {
        w.St.DanceStyle = w.R.Next(2);
        if (w.App.Radio is RadioBox r && MathF.Abs(r.Pos.X - w.Pos.X) > 4 * w.S) w.Facing = r.Pos.X > w.Pos.X ? 1 : -1;
        w.App.Trace($"dance: {w.Name} (style {w.St.DanceStyle})");
    }

    public override bool Update(Worker w, float dt)
    {
        t += dt;
        var ear = w.App.Ear;
        quiet = ear.Playing ? 0 : quiet + dt;
        w.St.Pose = Pose.Dance;
        w.St.DancePhase = ear.Phase;
        w.St.DanceBeat = ear.Beat;
        if (ear.Hit && ++beats % 8 == 0) w.Facing = -w.Facing;
        return quiet > 1.5f || t > maxT || w.App.Radio == null;
    }

    public override void End(Worker w)
    {
        w.SinceDance = 0;
        w.St.DanceBeat = 0;
        if (w.St.Pose == Pose.Dance) w.St.Pose = Pose.Stand;
        w.App.Trace($"dance end: {w.Name} after {t:0.0}s");
    }
}
