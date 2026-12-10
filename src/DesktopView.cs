using System.Runtime.InteropServices;

namespace Ouvrier;

/// <summary>
/// La vue du bureau d'Explorer (IFolderView2), pour lire et changer « Aligner les icônes sur la grille ».
/// Sur Windows 11 ce réglage appartient à la vue (FWF_SNAPTOGRID), pas au style du ListView : tant qu'il est actif,
/// Explorer range toute icône qu'on déplace dans la case la plus proche (et bouscule celle qui s'y trouve).
/// </summary>
static class DesktopView
{
    const uint FWF_SNAPTOGRID = 0x4;
    static IFolderView2 view;

    /// <summary>Vrai/faux selon le réglage, null si la vue du bureau est introuvable.</summary>
    public static bool? SnapToGrid
    {
        get
        {
            try
            {
                if (View() is not { } v) return null;
                v.GetCurrentFolderFlags(out uint f);
                return (f & FWF_SNAPTOGRID) != 0;
            }
            catch { view = null; return null; }
        }
    }

    public static bool SetSnapToGrid(bool on)
    {
        try
        {
            if (View() is not { } v) return false;
            v.SetCurrentFolderFlags(FWF_SNAPTOGRID, on ? FWF_SNAPTOGRID : 0);
            return true;
        }
        catch { view = null; return false; }
    }

    static IFolderView2 View()
    {
        if (view != null) return view;
        // la vue n'est joignable que depuis un thread STA (le thread de l'interface)
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) return null;
        var sw = (IShellWindows)new ShellWindowsClass();
        try
        {
            object loc = 0 /* CSIDL_DESKTOP */, root = null;
            var disp = sw.FindWindowSW(ref loc, ref root, 8 /* SWC_DESKTOP */, out _, 1 /* SWFO_NEEDDISPATCH */);
            if (disp is not IServiceProvider sp) return null;
            Guid sid = new("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = typeof(IShellBrowser).GUID; // SID_STopLevelBrowser
            if (sp.QueryService(ref sid, ref iid, out var o) != 0 || o is not IShellBrowser sb) return null;
            sb.QueryActiveShellView(out var v);
            return view = v as IFolderView2;
        }
        finally { Marshal.ReleaseComObject(sw); }
    }

    [ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")] class ShellWindowsClass { }

    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface IShellWindows
    {
        [DispId(0x60020000)] int Count { get; }
        object Item(object i);
        object _NewEnum();
        void Register(object d, int h, int c, out int cookie);
        void RegisterPending(int t, ref object a, ref object b, int c, out int cookie);
        void Revoke(int c);
        void OnNavigate(int c, ref object loc);
        void OnActivated(int c, bool a);
        [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW(ref object loc, ref object root, int cls, out int hwnd, int opts);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider { [PreserveSig] int QueryService(ref Guid s, ref Guid i, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(out IntPtr h); void ContextSensitiveHelp(bool b); void InsertMenusSB(IntPtr a, IntPtr b); void SetMenuSB(IntPtr a, IntPtr b, IntPtr c);
        void RemoveMenusSB(IntPtr a); void SetStatusTextSB(IntPtr a); void EnableModelessSB(bool b); void TranslateAcceleratorSB(IntPtr a, short b);
        void BrowseObject(IntPtr a, uint b); void GetViewStateStream(uint a, out IntPtr b); void GetControlWindow(uint a, out IntPtr b);
        void SendControlMsg(uint a, uint b, IntPtr c, IntPtr d, out IntPtr e);
        void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object v);
    }

    [ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView2
    {
        // IFolderView
        void GetCurrentViewMode(out uint m); void SetCurrentViewMode(uint m); void GetFolder(ref Guid r, out IntPtr p); void Item(int i, out IntPtr p);
        void ItemCount(uint f, out int c); void Items(uint f, ref Guid r, out IntPtr p); void GetSelectionMarkedItem(out int i); void GetFocusedItem(out int i);
        void GetItemPosition(IntPtr pidl, out Point p); void GetSpacing(out Point p); void GetDefaultSpacing(out Point p); void GetAutoArrange();
        void SelectItem(int i, uint f); void SelectAndPositionItems(uint c, IntPtr a, IntPtr b, uint f);
        // IFolderView2
        void SetGroupBy(IntPtr k, bool a); void GetGroupBy(IntPtr k, out bool a); void SetViewProperty(IntPtr p, IntPtr k, IntPtr v); void GetViewProperty(IntPtr p, IntPtr k, IntPtr v);
        void SetTileViewProperties(IntPtr p, IntPtr s); void SetExtendedTileViewProperties(IntPtr p, IntPtr s); void SetText(int t, IntPtr s);
        void SetCurrentFolderFlags(uint mask, uint flags); void GetCurrentFolderFlags(out uint flags);
    }
}
