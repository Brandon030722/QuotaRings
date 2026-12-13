using System;

namespace QuotaRings
{
    enum SnapEdge { None, Left, Right, Top, Bottom }

    // Top-down desktop coordinates in logical pixels. No WPF dependency in the geometry tests.
    struct SnapRect
    {
        public double X, Y, W, H;
        public double Right => X + W;
        public double Bottom => Y + H;
        public double MidX => X + W / 2;
        public double MidY => Y + H / 2;
        public SnapRect(double x, double y, double w, double h) { X=x; Y=y; W=w; H=h; }

        public double Gap(SnapEdge edge, SnapRect area)
        {
            switch (edge)
            {
                case SnapEdge.Left: return X - area.X;
                case SnapEdge.Right: return area.Right - Right;
                case SnapEdge.Top: return Y - area.Y;
                case SnapEdge.Bottom: return area.Bottom - Bottom;
                default: return double.PositiveInfinity;
            }
        }

        public SnapRect Shift(SnapEdge edge, double distance)
        {
            var rect = this;
            switch (edge)
            {
                case SnapEdge.Left: rect.X += distance; break;
                case SnapEdge.Right: rect.X -= distance; break;
                case SnapEdge.Top: rect.Y += distance; break;
                case SnapEdge.Bottom: rect.Y -= distance; break;
            }
            return rect;
        }
    }

    static class EdgeSnap
    {
        public const double Margin = 10, Capture = 32, Release = 54, Reach = 66;
        public static readonly SnapEdge[] Edges = { SnapEdge.Left, SnapEdge.Right, SnapEdge.Top, SnapEdge.Bottom };
        public struct Pull
        {
            public SnapRect Frame;
            public SnapEdge Candidate, Edge;
            public double Tension;
        }
        public static bool Side(SnapEdge edge) => edge == SnapEdge.Left || edge == SnapEdge.Right;

        public static double Smooth(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t*t*(3-2*t);
        }

        // Only test the raw drag position. A captured edge releases further away to avoid chatter.
        public static Pull Attract(SnapRect raw, SnapRect area, SnapEdge latched, bool enabled)
        {
            if (!enabled) return new Pull { Frame = raw };
            var edge = latched;
            if (raw.Gap(edge, area) > Release)
                foreach (var e in Edges) if (raw.Gap(e,area) < raw.Gap(edge,area)) edge = e;
            double d = raw.Gap(edge,area);
            bool locked = d <= (latched == edge ? Release : Capture);
            double strength = Smooth((Reach-d)/(Reach-Margin));
            double gap = Math.Max(2, Margin + (d-Margin) * (1-strength*(locked ? .86 : .66)));
            return new Pull { Frame = raw.Shift(edge, gap-d), Candidate = locked ? edge : SnapEdge.None,
                Edge = strength > 0 ? edge : SnapEdge.None, Tension = strength };
        }

        public static SnapRect Place(SnapRect start, SnapEdge edge, SnapRect area, bool compact, SnapEdge releasing = SnapEdge.None)
        {
            double width = Side(edge) ? (compact ? 72 : 110) : (compact ? 214 : 428);
            double height = Side(edge) ? (compact ? 282 : 428) : (compact ? 102 : 128);
            var frame = new SnapRect(start.MidX-width/2, start.MidY-height/2, width, height);
            if (edge != SnapEdge.None) frame = frame.Shift(edge, Margin-frame.Gap(edge,area));
            else if (releasing != SnapEdge.None) frame = frame.Shift(releasing,Math.Max(0,Capture+Margin-frame.Gap(releasing,area)));
            frame.X = Math.Max(area.X, Math.Min(Math.Round(frame.X), area.Right-width));
            frame.Y = Math.Max(area.Y, Math.Min(Math.Round(frame.Y), area.Bottom-height));
            return frame;
        }

        public static double Mix(double a, double b, double t) => a + (b-a)*t;
        public static SnapRect Tween(SnapRect a, SnapRect b, SnapEdge edge, double t)
        {
            var progress = Smooth(t/.74);
            var r = new SnapRect(Mix(a.X,b.X,progress), Mix(a.Y,b.Y,progress),
                                 Mix(a.W,b.W,progress), Mix(a.H,b.H,progress));
            return r.Shift(edge,-8*Math.Sin(t*Math.PI*2.5)*(1-t)*(1-t));
        }
    }
}
