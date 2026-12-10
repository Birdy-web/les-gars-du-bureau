using System.Text;
using Microsoft.Win32;

namespace Ouvrier;

/// <param name="Name">Texte affiché sous l'icône.</param>
/// <param name="Box">Zone "icône" renvoyée par le ListView (coordonnées écran).</param>
/// <param name="Glyph">Carré de l'image de l'icône (coordonnées écran).</param>
record DesktopIcon(string Name, Rectangle Box, RectangleF Glyph, int Index);

/// <summary>
/// Lit les icônes du bureau en interrogeant le SysListView32 d'explorer.exe
/// (mémoire partagée via VirtualAllocEx, comme le font les outils de sauvegarde de disposition).
/// </summary>
static class DesktopIcons
{
    const uint LVM_FIRST = 0x1000;
    const uint LVM_GETITEMCOUNT = LVM_FIRST + 4;
    const uint LVM_GETITEMRECT = LVM_FIRST + 14;
    const uint LVM_GETITEMTEXTW = LVM_FIRST + 115;
    const uint SMTO_ABORTIFHUNG = 0x2, SMTO_BLOCK = 0x1;
    const int LVIR_ICON = 1;

    static IntPtr cached;

    public static IntPtr ListView
    {
        get
        {
            if (cached == IntPtr.Zero || !Native.IsWindow(cached)) cached = Find();
            return cached;
        }
    }

    static IntPtr Find()
    {
        IntPtr progman = Native.FindWindow("Progman", null);
        IntPtr defView = Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (defView == IntPtr.Zero)
        {
            IntPtr w = IntPtr.Zero;
            while ((w = Native.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
            {
                defView = Native.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero) break;
            }
        }
        return defView == IntPtr.Zero ? IntPtr.Zero : Native.FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
    }

    static int IconSizeSetting()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Bags\1\Desktop");
            if (k?.GetValue("IconSize") is int v && v >= 16 && v <= 256) return v;
        }
        catch { }
        return 48;
    }

    static bool Send(IntPtr h, uint msg, long w, IntPtr l, out long result)
    {
        var ok = Native.SendMessageTimeout(h, msg, new IntPtr(w), l, SMTO_ABORTIFHUNG | SMTO_BLOCK, 400, out var r);
        result = r.ToInt64();
        return ok != IntPtr.Zero;
    }

    public static bool TryRead(out List<DesktopIcon> icons, out IntPtr lv)
    {
        icons = new List<DesktopIcon>();
        lv = ListView;
        if (lv == IntPtr.Zero || !Native.IsWindowVisible(lv)) return false;

        Native.GetWindowThreadProcessId(lv, out uint pid);
        IntPtr proc = Native.OpenProcess(0x0008 | 0x0010 | 0x0020, false, pid); // VM_OPERATION | VM_READ | VM_WRITE
        if (proc == IntPtr.Zero) return false;
        IntPtr mem = Native.VirtualAllocEx(proc, IntPtr.Zero, (UIntPtr)4096, 0x3000, 0x04);
        if (mem == IntPtr.Zero) { Native.CloseHandle(proc); return false; }

        try
        {
            if (!Send(lv, LVM_GETITEMCOUNT, 0, IntPtr.Zero, out long count)) return false;
            float dpi = Native.GetDpiForWindow(lv) / 96f;
            if (dpi <= 0) dpi = 1;
            float iconPx = IconSizeSetting() * dpi;

            var rectBuf = new byte[16];
            var item = new byte[88];       // LVITEMW (x64)
            var text = new byte[520];
            IntPtr itemAddr = mem + 128, textAddr = mem + 1024;

            for (int i = 0; i < count && i < 512; i++)
            {
                Array.Clear(rectBuf);
                BitConverter.TryWriteBytes(rectBuf.AsSpan(0, 4), LVIR_ICON);
                Native.WriteProcessMemory(proc, mem, rectBuf, 16, out _);
                if (!Send(lv, LVM_GETITEMRECT, i, mem, out long ok) || ok == 0) continue;
                Native.ReadProcessMemory(proc, mem, rectBuf, 16, out _);
                var r = new RECT
                {
                    Left = BitConverter.ToInt32(rectBuf, 0),
                    Top = BitConverter.ToInt32(rectBuf, 4),
                    Right = BitConverter.ToInt32(rectBuf, 8),
                    Bottom = BitConverter.ToInt32(rectBuf, 12),
                };
                Native.MapWindowPoints(lv, IntPtr.Zero, ref r, 2);

                Array.Clear(item);
                BitConverter.TryWriteBytes(item.AsSpan(0, 4), 0x1u);              // mask = LVIF_TEXT
                BitConverter.TryWriteBytes(item.AsSpan(4, 4), i);                 // iItem
                BitConverter.TryWriteBytes(item.AsSpan(24, 8), textAddr.ToInt64()); // pszText
                BitConverter.TryWriteBytes(item.AsSpan(32, 4), 255);              // cchTextMax
                Native.WriteProcessMemory(proc, itemAddr, item, item.Length, out _);
                Send(lv, LVM_GETITEMTEXTW, i, itemAddr, out long len);
                Array.Clear(text);
                Native.ReadProcessMemory(proc, textAddr, text, text.Length, out _);
                int chars = (int)Math.Clamp(len, 0, 255);
                string name = Encoding.Unicode.GetString(text, 0, chars * 2);
                if (string.IsNullOrEmpty(name)) name = "#" + i;

                var box = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                float side = Math.Min(iconPx, Math.Min(box.Width, box.Height));
                var glyph = new RectangleF(box.Left + (box.Width - side) / 2f, box.Top + (box.Height - side) / 2f, side, side);
                icons.Add(new DesktopIcon(name, box, glyph, i));
            }
            return true;
        }
        finally
        {
            Native.VirtualFreeEx(proc, mem, UIntPtr.Zero, 0x8000);
            Native.CloseHandle(proc);
        }
    }
}
