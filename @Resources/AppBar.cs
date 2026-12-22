// InfobarAppBar.exe
// Registers a shell AppBar along the top edge of a monitor so the desktop
// work area is permanently reserved on that monitor, exactly like the
// Windows taskbar. Maximized windows, Win+arrow snapping and edge snapping
// all respect it because the shell owns the work-area calculation.
//
// Usage:
//   InfobarAppBar.exe add <height> [monX monY monW monH]     reserve on that monitor (default: primary)
//   InfobarAppBar.exe toggle <height> [monX monY monW monH]  reserve if not reserved, else release
//   InfobarAppBar.exe remove                                 release
//
// A single instance stays resident and moves itself when "add" is called with
// different coordinates, so moving the bar between monitors never restarts it.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

static class InfobarAppBar
{
    const int WM_APP = 0x8000;
    const int WM_CLOSE = 0x0010;
    const int WM_DESTROY = 0x0002;

    const int ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3;
    const int ABN_STATECHANGE = 0, ABN_POSCHANGED = 1, ABN_FULLSCREENAPP = 2;
    const int ABE_TOP = 1;

    const uint WS_POPUP = 0x80000000;

    const string MUTEX_NAME = "Local\\InfobarAppBarRunning";
    const string REMOVE_EVENT = "Local\\InfobarAppBarRemove";
    const string APPLY_EVENT = "Local\\InfobarAppBarApply";

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int L, T, R, B; }

    [StructLayout(LayoutKind.Sequential)]
    struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uCallbackMessage;
        public int uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASS
    {
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int ptX; public int ptY; }

    [StructLayout(LayoutKind.Sequential)]
    struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    delegate IntPtr WndProcDel(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern ushort RegisterClass(ref WNDCLASS wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);

    [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] static extern void PostQuitMessage(int code);


    [DllImport("shell32.dll", SetLastError = true)]
    static extern UIntPtr SHAppBarMessage(int msg, ref APPBARDATA data);

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr hdc, int x, int y);

    static IntPtr _hwnd;
    static WndProcDel _proc;
    static double _height;
    static RECT _mon;
    static Mutex _mutex;            // held for the whole process lifetime
    static EventWaitHandle _removeEvent;
    static EventWaitHandle _applyEvent;

    static string ArgsFile
    {
        get
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfobarTop");
            try { if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir); } catch { }
            return System.IO.Path.Combine(dir, "appbar.args");
        }
    }

    static RECT PrimaryRect()
    {
        MONITORINFO mi = new MONITORINFO();
        mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
        GetMonitorInfo(MonitorFromPoint(new POINT { X = 0, Y = 0 }, 1 /* MONITOR_DEFAULTTOPRIMARY */), ref mi);
        return mi.rcMonitor;
    }

    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

    // Locate the infobar_top skin window (a RainmeterMeterWindow) so the
    // reservation can be based on where the bar actually is.
    static bool TryFindBarWindow(out RECT found)
    {
        RECT result = new RECT();
        bool got = false;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h)) return true;

            System.Text.StringBuilder cls = new System.Text.StringBuilder(128);
            GetClassName(h, cls, 128);
            if (cls.ToString() != "RainmeterMeterWindow") return true;

            RECT r;
            if (!GetWindowRect(h, out r)) return true;

            // A top bar: wide, short, and hugging the top edge of a monitor.
            int w = r.R - r.L, hgt = r.B - r.T;
            if (w < 400 || hgt > 300) return true;

            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfo(MonitorFromPoint(new POINT { X = r.L + (w / 2), Y = r.T + (hgt / 2) }, 2), ref mi);
            if (r.T - mi.rcMonitor.T > 120) return true;

            result = r;
            got = true;
            return false;
        }, IntPtr.Zero);

        found = result;
        return got;
    }

    static void RegisterAndPosition()
    {
        APPBARDATA abd = new APPBARDATA();
        abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
        abd.hWnd = _hwnd;
        abd.uCallbackMessage = WM_APP + 1;
        SHAppBarMessage(ABM_NEW, ref abd);
        SetPosition();
    }

    // Physical thickness of the live Windows taskbar in screen pixels.
    // Returns 0 when the taskbar is unavailable (e.g. auto-hidden to nothing)
    // so the caller falls back to the configured height.
    static int TaskbarPhysicalHeight()
    {
        try
        {
            APPBARDATA d = new APPBARDATA();
            d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
            if (SHAppBarMessage(5 /* ABM_GETTASKBARPOS */, ref d) == UIntPtr.Zero) return 0;

            int thickness;
            if (d.uEdge == 1 || d.uEdge == 3) thickness = d.rc.B - d.rc.T;   // top / bottom taskbar
            else thickness = d.rc.R - d.rc.L;                                // left / right taskbar

            // Ignore nonsense sizes (auto-hidden taskbar reporting a few pixels).
            if (thickness < 20 || thickness > 400) return 0;
            return thickness;
        }
        catch { }
        return 0;
    }

    static int MonitorDpi(RECT mon)
    {
        try
        {
            POINT centre = new POINT { X = mon.L + ((mon.R - mon.L) / 2), Y = mon.T + ((mon.B - mon.T) / 2) };
            IntPtr hMon = MonitorFromPoint(centre, 2);
            uint dx, dy;
            if (GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out dx, out dy) == 0 && dx > 0)
                return (int)dx;
        }
        catch { }
        return 96;
    }

    // Rainmeter draws the bar in logical (96 DPI) pixels and scales it by the
    // monitor DPI. Convert the physical taskbar thickness into the logical
    // height for the bar's monitor so the bar keeps the same physical pixel
    // height as the taskbar on every display.
    static double LogicalHeightForMonitor(int physicalHeight, RECT mon)
    {
        // Floor so the drawn bar never ends up larger than the taskbar; the
        // reservation is rounded up to cover the bar's physical pixel rows.
        return Math.Floor(physicalHeight * 96.0 / MonitorDpi(mon));
    }

    // Publish the height the skin should draw (logical px for the bar's
    // monitor) so the bar and the reservation match the taskbar physically.
    static double _publishedHeight = -1;
    static void PublishHeight(double logical)
    {
        if (logical <= 0 || Math.Abs(logical - _publishedHeight) < 0.01) return;
        _publishedHeight = logical;
        try
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfobarTop");
            if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "taskbar.height"), logical.ToString("0.##", CultureInfo.InvariantCulture));
        }
        catch { }
    }

    class ColorBin { public int Count; public long SumR, SumG, SumB; }

    // Sample the live taskbar background so the skin can match its visible
    // colour exactly (the accent-tinted, composited colour, not the raw accent).
    static bool SampleTaskbarColor(out int r, out int g, out int b)
    {
        r = g = b = 0;
        try
        {
            APPBARDATA d = new APPBARDATA();
            d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
            if (SHAppBarMessage(5 /* ABM_GETTASKBARPOS */, ref d) == UIntPtr.Zero) return false;
            int w = d.rc.R - d.rc.L, h = d.rc.B - d.rc.T;
            if (w < 50 || h < 10) return false;

            IntPtr hdc = GetDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero) return false;
            Dictionary<int, ColorBin> bins = new Dictionary<int, ColorBin>();
            try
            {
                int padY = Math.Max(2, h / 8);
                int y0 = d.rc.T + padY, y1 = d.rc.B - padY - 1;
                if (y1 < y0) y1 = y0;
                int stepX = Math.Max(16, w / 60);
                int stepY = Math.Max(4, (y1 - y0) / 4);
                for (int y = y0; y <= y1; y += stepY)
                {
                    for (int x = d.rc.L + 2; x < d.rc.R - 2; x += stepX)
                    {
                        uint c = GetPixel(hdc, x, y);
                        if (c == 0xFFFFFFFF) continue;
                        int cr = (int)(c & 0xFF), cg = (int)((c >> 8) & 0xFF), cb = (int)((c >> 16) & 0xFF);
                        int key = ((cr >> 3) << 10) | ((cg >> 3) << 5) | (cb >> 3);
                        ColorBin bin;
                        if (!bins.TryGetValue(key, out bin)) { bin = new ColorBin(); bins[key] = bin; }
                        bin.Count++; bin.SumR += cr; bin.SumG += cg; bin.SumB += cb;
                    }
                }
            }
            finally { ReleaseDC(IntPtr.Zero, hdc); }

            ColorBin best = null;
            foreach (ColorBin bin in bins.Values)
                if (best == null || bin.Count > best.Count) best = bin;
            if (best == null || best.Count < 10) return false;
            r = (int)Math.Round((double)best.SumR / best.Count);
            g = (int)Math.Round((double)best.SumG / best.Count);
            b = (int)Math.Round((double)best.SumB / best.Count);
            // All-black usually means the desktop is locked or the screen is off.
            if (r == 0 && g == 0 && b == 0) return false;
            return true;
        }
        catch { }
        return false;
    }

    static void AddColorSample(IntPtr hdc, int x, int y, Dictionary<int, int> counts)
    {
        uint c = GetPixel(hdc, x, y);
        if (c == 0xFFFFFFFF) return;
        int cr = (int)(c & 0xFF), cg = (int)((c >> 8) & 0xFF), cb = (int)((c >> 16) & 0xFF);
        int key = (cr << 16) | (cg << 8) | cb;
        int n;
        counts.TryGetValue(key, out n);
        counts[key] = n + 1;
    }

    // Sample the taskbar's edge bevel: the 1px lighter line on its desktop-facing
    // edge (top edge for a bottom taskbar, etc.).
    static bool SampleTaskbarBevel(out int r, out int g, out int b)
    {
        r = g = b = 0;
        try
        {
            APPBARDATA d = new APPBARDATA();
            d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
            if (SHAppBarMessage(5 /* ABM_GETTASKBARPOS */, ref d) == UIntPtr.Zero) return false;
            int w = d.rc.R - d.rc.L, h = d.rc.B - d.rc.T;
            if (w < 50 || h < 10) return false;

            IntPtr hdc = GetDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero) return false;
            Dictionary<int, int> counts = new Dictionary<int, int>();
            try
            {
                if (d.uEdge == 3 || d.uEdge == 1)
                {
                    int y = d.uEdge == 3 ? d.rc.T : d.rc.B - 1;
                    int step = Math.Max(4, w / 100);
                    for (int x = d.rc.L + 2; x < d.rc.R - 2; x += step)
                        AddColorSample(hdc, x, y, counts);
                }
                else
                {
                    int x = d.uEdge == 0 ? d.rc.R - 1 : d.rc.L;
                    int step = Math.Max(4, h / 60);
                    for (int y = d.rc.T + 2; y < d.rc.B - 2; y += step)
                        AddColorSample(hdc, x, y, counts);
                }
            }
            finally { ReleaseDC(IntPtr.Zero, hdc); }

            int bestKey = 0, bestCount = 0;
            foreach (KeyValuePair<int, int> kv in counts)
                if (kv.Value > bestCount) { bestCount = kv.Value; bestKey = kv.Key; }
            if (bestCount < 5) return false;
            r = (bestKey >> 16) & 0xFF;
            g = (bestKey >> 8) & 0xFF;
            b = bestKey & 0xFF;
            if (r == 0 && g == 0 && b == 0) return false;
            return true;
        }
        catch { }
        return false;
    }

    static int _publishedR = -1, _publishedG = -1, _publishedB = -1;
    static void PublishTaskbarColor(int r, int g, int b)
    {
        if (r == _publishedR && g == _publishedG && b == _publishedB) return;
        _publishedR = r; _publishedG = g; _publishedB = b;
        try
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfobarTop");
            if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "taskbar.color"), r + "," + g + "," + b);
        }
        catch { }
    }

    static int _publishedBevelR = -1, _publishedBevelG = -1, _publishedBevelB = -1;
    static void PublishTaskbarBevel(int r, int g, int b)
    {
        if (r == _publishedBevelR && g == _publishedBevelG && b == _publishedBevelB) return;
        _publishedBevelR = r; _publishedBevelG = g; _publishedBevelB = b;
        try
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfobarTop");
            if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "taskbar.bevel"), r + "," + g + "," + b);
        }
        catch { }
    }

    static void PublishTaskbarLook()
    {
        int r, g, b;
        if (SampleTaskbarColor(out r, out g, out b)) PublishTaskbarColor(r, g, b);
        if (SampleTaskbarBevel(out r, out g, out b)) PublishTaskbarBevel(r, g, b);
    }

    static int PhysicalHeight(RECT mon)
    {
        return (int)Math.Ceiling(_height * (MonitorDpi(mon) / 96.0));
    }

    static void SetPosition()
    {
        APPBARDATA abd = new APPBARDATA();
        abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
        abd.hWnd = _hwnd;
        abd.uCallbackMessage = WM_APP + 1;
        abd.uEdge = ABE_TOP;
        abd.rc = new RECT { L = _mon.L, T = _mon.T, R = _mon.R, B = _mon.T + PhysicalHeight(_mon) };
        SHAppBarMessage(ABM_QUERYPOS, ref abd);
        abd.rc.L = _mon.L;
        abd.rc.R = _mon.R;
        SHAppBarMessage(ABM_SETPOS, ref abd);
    }

    static void Remove()
    {
        APPBARDATA abd = new APPBARDATA();
        abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
        abd.hWnd = _hwnd;
        SHAppBarMessage(ABM_REMOVE, ref abd);
    }

    // Re-read the args file (written by a later "add") and re-apply in place.
    static void ApplyArgsFile()
    {
        try
        {
            double h = _height;
            RECT mon = _mon;

            if (System.IO.File.Exists(ArgsFile))
            {
                string[] a = System.IO.File.ReadAllText(ArgsFile).Trim().Split(' ');
                double ph;
                int mx, my, mw, mh;
                if (a.Length >= 5 &&
                    double.TryParse(a[0], NumberStyles.Float, CultureInfo.InvariantCulture, out ph) &&
                    int.TryParse(a[1], out mx) && int.TryParse(a[2], out my) &&
                    int.TryParse(a[3], out mw) && int.TryParse(a[4], out mh) &&
                    ph > 0 && ph <= 400 && mw > 100 && mh > 100)
                {
                    h = ph;
                    mon = new RECT { L = mx, T = my, R = mx + mw, B = my + mh };
                }
            }

            // Prefer the bar's own window position: it is authoritative even
            // when Rainmeter still reports the old monitor after a move.
            RECT bar;
            if (TryFindBarWindow(out bar) && (bar.R - bar.L) > 100)
            {
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                POINT centre = new POINT { X = bar.L + ((bar.R - bar.L) / 2), Y = bar.T + ((bar.B - bar.T) / 2) };
                GetMonitorInfo(MonitorFromPoint(centre, 2), ref mi);
                mon = mi.rcMonitor;
            }

            int tbPhys = TaskbarPhysicalHeight();
            if (tbPhys > 0)
            {
                h = LogicalHeightForMonitor(tbPhys, mon);
                PublishHeight(h);
            }

            Apply(h, mon);
        }
        catch { }
    }

    // Apply a height/monitor, re-registering when the monitor changed (the shell
    // corrupts the work area if an existing registration is re-posed elsewhere).
    static void Apply(double h, RECT mon)
    {
        bool monitorChanged = (mon.L != _mon.L) || (mon.T != _mon.T) ||
                              ((mon.R - mon.L) != (_mon.R - _mon.L)) || ((mon.B - mon.T) != (_mon.B - _mon.T));
        _height = h;
        _mon = mon;

        if (monitorChanged) { Remove(); RegisterAndPosition(); }
        else SetPosition();
    }

    static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_APP + 1)
        {
            int n = wParam.ToInt32();
            if (n == ABN_STATECHANGE || n == ABN_POSCHANGED || n == ABN_FULLSCREENAPP) SetPosition();
            return IntPtr.Zero;
        }
        if (msg == WM_APP + 2) { ApplyArgsFile(); return IntPtr.Zero; }   // moved
        if (msg == WM_APP + 3) { ApplyArgsFile(); return IntPtr.Zero; }   // watchdog: re-detect + re-assert
        if (msg == WM_CLOSE) { DestroyWindow(hWnd); return IntPtr.Zero; }
        if (msg == WM_DESTROY) { Remove(); PostQuitMessage(0); return IntPtr.Zero; }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    static void Run()
    {
        _proc = WndProc;
        WNDCLASS wc = new WNDCLASS();
        wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc);
        wc.hInstance = GetModuleHandle(null);
        wc.lpszClassName = "InfobarAppBarWindow";
        RegisterClass(ref wc);

        _hwnd = CreateWindowEx(0, "InfobarAppBarWindow", "", WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        RegisterAndPosition();

        // Sample the taskbar colour once at startup (off the UI thread) so it
        // never delays the reservation and stays stable while the taskbar hides.
        new Thread(delegate() { PublishTaskbarLook(); }) { IsBackground = true }.Start();

        _removeEvent = new EventWaitHandle(false, EventResetMode.ManualReset, REMOVE_EVENT);
        _removeEvent.Reset();
        new Thread(delegate()
        {
            _removeEvent.WaitOne();
            PostMessage(_hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }) { IsBackground = true }.Start();

        // A later "add" with new coordinates signals here instead of restarting us.
        _applyEvent = new EventWaitHandle(false, EventResetMode.AutoReset, APPLY_EVENT);
        _applyEvent.Reset();
        new Thread(delegate()
        {
            while (true)
            {
                _applyEvent.WaitOne();
                PostMessage(_hwnd, WM_APP + 2, IntPtr.Zero, IntPtr.Zero);
            }
        }) { IsBackground = true }.Start();

        // Re-assert periodically: the shell can recompute the work area shortly
        // after (re)registration, which would silently drop the reservation.
        new Thread(delegate()
        {
            while (true)
            {
                Thread.Sleep(1500);
                PostMessage(_hwnd, WM_APP + 3, IntPtr.Zero, IntPtr.Zero);
            }
        }) { IsBackground = true }.Start();

        MSG msg;
        while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref msg);
    }

    // Take ownership of the single-instance mutex. Returns true and keeps the
    // handle open for the process lifetime; false if another instance owns it.
    static bool TryBecomeInstance()
    {
        bool createdNew;
        Mutex m = new Mutex(true, MUTEX_NAME, out createdNew);
        if (createdNew) { _mutex = m; return true; }

        try
        {
            // Exists already: if its owner died, WaitOne throws AbandonedMutexException.
            if (m.WaitOne(0)) { _mutex = m; return true; }
        }
        catch (AbandonedMutexException) { _mutex = m; return true; }

        m.Dispose();
        return false;
    }

    static void Signal(string eventName)
    {
        try
        {
            using (EventWaitHandle ev = EventWaitHandle.OpenExisting(eventName)) ev.Set();
        }
        catch { }
    }

    static int Main(string[] args)
    {
        // Per-monitor DPI aware so monitor and window rects are in real pixels
        // and match Rainmeter (which scales its meters per display DPI).
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }

        string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "toggle";

        if (cmd == "remove") { Signal(REMOVE_EVENT); return 0; }

        double height = 48;
        if (args.Length > 1) double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out height);
        if (height <= 0 || height > 400) height = 48;

        // Follow the bar window itself: it is authoritative even at startup,
        // when Rainmeter still reports the primary monitor for the variables.
        RECT mon = PrimaryRect();
        RECT bar;
        if (TryFindBarWindow(out bar) && (bar.R - bar.L) > 100)
        {
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            POINT centre = new POINT { X = bar.L + ((bar.R - bar.L) / 2), Y = bar.T + ((bar.B - bar.T) / 2) };
            GetMonitorInfo(MonitorFromPoint(centre, 2), ref mi);
            mon = mi.rcMonitor;
        }

        // Match the real Windows taskbar height in physical pixels (varies with
        // Windows settings); convert to logical px for the bar's monitor DPI.
        int tbPhys = TaskbarPhysicalHeight();
        if (tbPhys > 0)
        {
            height = LogicalHeightForMonitor(tbPhys, mon);
            PublishHeight(height);
        }

        // Record the requested geometry first, so a running instance can adopt it.
        try { System.IO.File.WriteAllText(ArgsFile, height.ToString("0.##", CultureInfo.InvariantCulture) + " " + mon.L + " " + mon.T + " " + (mon.R - mon.L) + " " + (mon.B - mon.T)); } catch { }

        if (cmd == "toggle" && !TryBecomeInstance()) { Signal(REMOVE_EVENT); return 0; }

        if (!TryBecomeInstance())
        {
            // Already running: hand the new geometry over and let it move itself.
            for (int i = 0; i < 40; i++)
            {
                Signal(APPLY_EVENT);
                try { using (EventWaitHandle probe = EventWaitHandle.OpenExisting(APPLY_EVENT)) { return 0; } }
                catch { Thread.Sleep(50); }
            }
            return 0;
        }

        _height = height;
        _mon = mon;
        Run();
        return 0;
    }
}
