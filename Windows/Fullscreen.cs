using System;
using System.Runtime.InteropServices;
using System.Text;

namespace QuotaRings
{
    enum BubbleRoute { Silent, Attached, Left }

    static class BubblePlacement
    {
        internal static BubbleRoute Route(bool visible, bool fullscreen, bool ringExposed, bool alreadyDetached)
        {
            if (!visible || fullscreen) return BubbleRoute.Silent;
            return ringExposed && !alreadyDetached ? BubbleRoute.Attached : BubbleRoute.Left;
        }

        internal static SnapRect AtLeft(SnapRect work, double width)
        {
            return new SnapRect(work.X+14, Math.Round(work.MidY-28), Math.Min(width,Math.Max(1,work.W-28)),56);
        }
    }

    // Win32 client and monitor coordinates, never WPF logical widths or the work area.
    // Keep only the covering HWND so a video can continue on one display while
    // the user works on another. Do not inspect window titles or capture content.
    sealed class Fullscreen
    {
        IntPtr previous;

        internal static bool Covers(SnapRect client, SnapRect monitor)
        {
            const int tolerance = 2; // Allow rounding at mixed DPI boundaries.
            return monitor.W > 0 && monitor.H > 0 && client.W > 0 && client.H > 0 &&
                client.X <= monitor.X + tolerance && client.Y <= monitor.Y + tolerance &&
                client.Right >= monitor.Right - tolerance && client.Bottom >= monitor.Bottom - tolerance;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo { public int Size; public Bounds Frame, Work; public uint Flags; }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);

        internal static bool RingExposed(IntPtr widget, double x, double y)
        {
            var top = WindowFromPoint(new Point { X=(int)Math.Round(x), Y=(int)Math.Round(y) });
            const uint root = 2;
            return top != IntPtr.Zero && (top == widget || GetAncestor(top,root) == widget);
        }

        // Also stay quiet when the active full-screen app is on another monitor.
        internal static bool ForegroundIsFullscreen()
        {
            var front = GetForegroundWindow();
            return front != IntPtr.Zero && CoversMonitor(front,MonitorFromWindow(front,0));
        }
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, uint fallback);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern int GetClassName(IntPtr window, StringBuilder name, int count);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Bounds rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        internal static bool CoversMonitor(IntPtr candidate, IntPtr monitor)
        {
            if (candidate == IntPtr.Zero || monitor == IntPtr.Zero || !IsWindowVisible(candidate) ||
                IsIconic(candidate) || candidate == GetShellWindow()) return false;
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(monitor, ref info) || !GetClientRect(candidate, out Bounds rect)) return false;
            var start = new Point { X=rect.Left, Y=rect.Top };
            var end = new Point { X=rect.Right, Y=rect.Bottom };
            if (!ClientToScreen(candidate, ref start) || !ClientToScreen(candidate, ref end)) return false;
            var b = info.Frame;
            if (!Covers(new SnapRect(Math.Min(start.X,end.X), Math.Min(start.Y,end.Y),
                Math.Abs(end.X-start.X), Math.Abs(end.Y-start.Y)),
                new SnapRect(b.Left,b.Top,b.Right-b.Left,b.Bottom-b.Top))) return false;
            const int cloaked = 14;
            if (DwmGetWindowAttribute(candidate,cloaked,out int hidden,sizeof(int)) == 0 && hidden != 0) return false;
            var name = new StringBuilder(128);
            if (GetClassName(candidate,name,name.Capacity)==0) return false;
            switch (name.ToString()) {
                case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": return false;
                default: return true;
            }
        }

        public bool Over(IntPtr widget)
        {
            if (widget == IntPtr.Zero) return false;
            var monitor = MonitorFromWindow(widget,2); // nearest display
            var front = GetForegroundWindow();
            IntPtr candidate = front;
            if (front == IntPtr.Zero) candidate = previous;
            else {
                GetWindowThreadProcessId(front, out uint foregroundProcess);
                GetWindowThreadProcessId(widget, out uint ownProcess);
                if (foregroundProcess == ownProcess) candidate = previous;
                else if (MonitorFromWindow(front,0) != monitor && !CoversMonitor(front,monitor))
                    candidate = previous;
            }
            if (CoversMonitor(candidate, monitor)) { previous = candidate; return true; }
            previous = IntPtr.Zero;
            return false;
        }
    }
}
