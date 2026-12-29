using System.Runtime.InteropServices;

namespace Arto.Launcher;

/// <summary>The launcher's icon by the clock: a click shows or hides it, a right click offers the few things to do.</summary>
internal sealed class Tray : IDisposable
{
    private const uint Callback = 0x8001, LeftUp = 0x202, RightUp = 0x205, NoticeClicked = 0x405;
    private Action? noticed;
    private readonly IntPtr window;
    private readonly Action clicked;
    private readonly IReadOnlyList<(string Text, Action Act)> menu;
    // Held so that it is not collected while Windows still calls it.
    private readonly SubclassProcedure procedure;
    private readonly uint taskbarMade = RegisterWindowMessage("TaskbarCreated");
    private Data data;

    public Tray(IntPtr window, string icon, string tip, Action clicked, IReadOnlyList<(string, Action)> menu)
    {
        (this.window, this.clicked, this.menu) = (window, clicked, menu);
        data = new Data
        {
            Size = Marshal.SizeOf<Data>(), Window = window, Id = 1, Flags = 1 | 2 | 4, Message = Callback,
            Icon = LoadImage(IntPtr.Zero, icon, 1, GetSystemMetrics(49), GetSystemMetrics(50), 0x10), Tip = tip,
            Info = "", InfoTitle = ""
        };
        procedure = Receive;
        SetWindowSubclass(window, procedure, 1, IntPtr.Zero);
        Shell_NotifyIcon(0, ref data);
    }

    /// <summary>Shows a Windows notification from the icon; a click on it does what is given.</summary>
    public void Say(string title, string text, Action clicked)
    {
        noticed = clicked;
        var said = data with { Flags = 0x10, InfoTitle = title, Info = text, InfoFlags = 1 };
        Shell_NotifyIcon(1, ref said);
    }

    public void Dispose()
    {
        Shell_NotifyIcon(2, ref data);
        RemoveWindowSubclass(window, procedure, 1);
        DestroyIcon(data.Icon);
    }

    private IntPtr Receive(IntPtr handle, uint message, IntPtr wide, IntPtr extra, IntPtr id, IntPtr reference)
    {
        // Explorer restarting forgets every icon.
        if (message == taskbarMade) Shell_NotifyIcon(0, ref data);
        else if (message == Callback)
        {
            var mouse = (uint)(extra.ToInt64() & 0xFFFF);
            if (mouse == LeftUp) clicked();
            else if (mouse == RightUp) Offer();
            else if (mouse == NoticeClicked) noticed?.Invoke();
        }
        return DefSubclassProc(handle, message, wide, extra);
    }

    private void Offer()
    {
        var made = CreatePopupMenu();
        for (var i = 0; i < menu.Count; i++) AppendMenu(made, 0, i + 1, menu[i].Text);
        GetCursorPos(out var at);
        // Without the foreground the menu would not close on a click elsewhere.
        SetForegroundWindow(window);
        var chosen = TrackPopupMenu(made, 0x100 | 0x20, at.X, at.Y, 0, window, IntPtr.Zero);
        DestroyMenu(made);
        if (chosen > 0) menu[chosen - 1].Act();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public int Size;
        public IntPtr Window;
        public int Id, Flags;
        public uint Message;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public int InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    private delegate IntPtr SubclassProcedure(IntPtr window, uint message, IntPtr wide, IntPtr extra, IntPtr id, IntPtr reference);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")]
    private static extern bool Shell_NotifyIcon(int message, ref Data data);
    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr window, SubclassProcedure procedure, IntPtr id, IntPtr reference);
    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr window, SubclassProcedure procedure, IntPtr id);
    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr window, uint message, IntPtr wide, IntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImage(IntPtr instance, string name, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, nint id, string text);
    [DllImport("user32.dll")]
    private static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr window, IntPtr area);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point at);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
}
