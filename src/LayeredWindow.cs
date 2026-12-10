using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Ouvrier;

/// <summary>
/// Fenêtre sans bord, transparente au pixel près (UpdateLayeredWindow),
/// qui laisse passer tous les clics et n'apparaît ni dans la barre des tâches ni dans Alt+Tab.
/// </summary>
class LayeredWindow : Form
{
    const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    IntPtr memDC, dib, oldObj, bits;
    Bitmap surface;
    int bw, bh;
    bool interactive;

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int idx, IntPtr v);

    /// <summary>Quand vrai, la fenêtre reçoit la souris (au lieu de la laisser passer au bureau).</summary>
    public void SetInteractive(bool on)
    {
        if (on == interactive || !IsHandleCreated) return;
        interactive = on;
        long ex = GetWindowLongPtr(Handle, -20).ToInt64();
        ex = on ? ex & ~WS_EX_TRANSPARENT : ex | WS_EX_TRANSPARENT;
        SetWindowLongPtr(Handle, -20, new IntPtr(ex));
    }

    public LayeredWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Text = Brand.Name;
        Location = new Point(-32000, -32000);
        Size = new Size(1, 1);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEACTIVATE = 0x21, WM_NCHITTEST = 0x84;
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = new IntPtr(3); return; }  // MA_NOACTIVATE
        if (m.Msg == WM_NCHITTEST) { m.Result = new IntPtr(interactive ? 1 : -1); return; } // HTCLIENT / HTTRANSPARENT
        base.WndProc(ref m);
    }

    void Alloc(int w, int h)
    {
        Free();
        memDC = Native.CreateCompatibleDC(IntPtr.Zero);
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        dib = Native.CreateDIBSection(memDC, ref bi, 0, out bits, IntPtr.Zero, 0);
        oldObj = Native.SelectObject(memDC, dib);
        surface = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        bw = w; bh = h;
    }

    void Free()
    {
        surface?.Dispose(); surface = null;
        if (memDC != IntPtr.Zero)
        {
            Native.SelectObject(memDC, oldObj);
            Native.DeleteObject(dib);
            Native.DeleteDC(memDC);
            memDC = IntPtr.Zero;
        }
    }

    public Graphics Begin(int w, int h)
    {
        w = Math.Max(1, w); h = Math.Max(1, h);
        if (w != bw || h != bh || surface == null) Alloc(w, h);
        var g = Graphics.FromImage(surface);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        return g;
    }

    public void End(Graphics g, int x, int y)
    {
        g.Dispose();
        if (!IsHandleCreated || memDC == IntPtr.Zero) return;
        var pt = new POINT { X = x, Y = y };
        var sz = new SIZE { CX = bw, CY = bh };
        var src = new POINT();
        var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref pt, ref sz, memDC, ref src, 0, ref bf, 2);
    }

    protected override void Dispose(bool disposing)
    {
        Free();
        base.Dispose(disposing);
    }
}
