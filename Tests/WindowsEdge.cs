#if PORTABLE_TEST
using System;

namespace QuotaRings
{
    static class WindowsEdge
    {
        static int cases;
        static void Check(bool condition) {
            cases++;
            if (!condition) throw new Exception("Edge geometry assertion " + cases);
        }

        internal static void Run()
        {
            foreach (var area in new[] {new SnapRect(0,0,1920,1040),new SnapRect(-1440,-1120,1440,2520),
                                       new SnapRect(40,20,1024,720)})
            foreach (bool compact in new[] {true,false})
            foreach (var edge in EdgeSnap.Edges) {
                var center = new SnapRect(area.MidX,area.MidY,0,0);
                var frame = EdgeSnap.Place(center,edge,area,compact);
                Check(EdgeSnap.Side(edge) == (frame.H > frame.W));
                Check(Math.Abs(frame.Gap(edge,area)-10)<.001);
                var detached = EdgeSnap.Place(frame,SnapEdge.None,area,compact,edge);
                Check(detached.Gap(edge,area) > EdgeSnap.Capture);
                foreach (var d in new[] {-20,0,8,10,30,32,33,40,53,54,55,65,70,120}) {
                    var raw = frame.Shift(edge,d-10);
                    var start = EdgeSnap.Attract(raw,area,SnapEdge.None,true);
                    var hold = EdgeSnap.Attract(raw,area,edge,true);
                    var skip = EdgeSnap.Attract(raw,area,edge,false);
                    Check(start.Candidate == (d<=32 ? edge : SnapEdge.None));
                    Check(hold.Candidate == (d<=54 ? edge : SnapEdge.None));
                    Check(skip.Candidate == SnapEdge.None && skip.Frame.Equals(raw));
                    Check(hold.Tension >= 0 && hold.Tension <= 1);
                    var end = EdgeSnap.Place(hold.Frame,hold.Candidate,area,compact);
                    Check(end.X >= area.X && end.Y >= area.Y && end.Right <= area.Right && end.Bottom <= area.Bottom);
                    Check(EdgeSnap.Tween(hold.Frame,end,hold.Candidate,1).Equals(end));
                    if (d>54) Check(end.W > end.H);
                }
            }
            int edges = cases;
            foreach (var monitor in new[] {new SnapRect(0,0,1920,1080), new SnapRect(-1440,-1120,1440,2560),
                                           new SnapRect(1920,0,3840,2160)}) {
                Check(Fullscreen.Covers(monitor,monitor));
                Check(Fullscreen.Covers(new SnapRect(monitor.X+1, monitor.Y, monitor.W-2,monitor.H-1),monitor));
                Check(Fullscreen.Covers(new SnapRect(monitor.X-12,monitor.Y-12,monitor.W+24,monitor.H+24),monitor));
                Check(!Fullscreen.Covers(new SnapRect(monitor.X,monitor.Y+32,monitor.W,monitor.H-32),monitor));
                Check(!Fullscreen.Covers(new SnapRect(monitor.X,monitor.Y,monitor.W,monitor.H-40),monitor));
                Check(!Fullscreen.Covers(new SnapRect(monitor.X,monitor.Y,monitor.W-48,monitor.H),monitor));
                Check(!Fullscreen.Covers(new SnapRect(monitor.Right,monitor.Y,monitor.W,monitor.H),monitor));
                Check(!Fullscreen.Covers(new SnapRect(monitor.X,monitor.Y,0,0),monitor));
            }
            Console.WriteLine("PASS fullscreen, work area, title bar, scaling and multiple displays: " + (cases - edges));
            int before = cases;
            foreach (bool showing in new[] {true,false})
            foreach (bool full in new[] {true,false})
            foreach (bool visible in new[] {true,false})
            foreach (bool detached in new[] {true,false})
            {
                var result = BubblePlacement.Route(showing,full,visible,detached);
                if (!showing || full) Check(result == BubbleRoute.Silent);
                else if (detached || !visible) Check(result == BubbleRoute.Left);
                else Check(result == BubbleRoute.Attached);
            }
            foreach (var area in new[] {new SnapRect(0,0,1920,1040),new SnapRect(-1440,-1120,1440,2520),
                                        new SnapRect(40,20,310,721),new SnapRect(1200,-760,1400,920)})
            foreach (var width in new[] {198, 324, 350}) {
                var toast = BubblePlacement.AtLeft(area,width);
                Check(toast.X == area.X+14 && toast.Right <= area.Right-14);
                Check(Math.Abs(toast.MidY-area.MidY) <= .5 && toast.H == 56);
                Check(toast.W == Math.Min(width,area.W-28));
            }
            Console.WriteLine("PASS bubble routing, partial cover, full screen, tray, multiple monitors: " + (cases-before));
            Console.WriteLine("PASS Windows edge geometry, logical coordinates, four sides, motion, bypass: " + edges);
        }
    }
}
#endif
