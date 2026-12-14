using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace SurfacePenPeek
{
    internal sealed class HoverDwell
    {
        private const int JitterDip = 10;
        private readonly Func<Point, int> getDpi;
        private int delay;
        private int anchorTolerance;
        private Point anchor;
        private long startedAt;
        private bool tracking, triggered;

        internal HoverDwell(int delay, Func<Point, int> getDpi = null)
        {
            this.delay = delay;
            this.getDpi = getDpi ?? MonitorDpi;
        }

        internal void SetDelay(int value)
        {
            delay = value;
            Reset();
        }

        internal void Reset()
        {
            tracking = triggered = false;
        }

        internal bool IsWaiting { get { return tracking && !triggered; } }

        // True indicates that a previous request lost its target and must be closed.
        internal bool Track(Point? position, long now, bool resolving = false)
        {
            if (!position.HasValue)
            {
                bool close = triggered;
                Reset();
                return close;
            }

            Point point = position.Value;
            int tolerance = resolving && triggered ? anchorTolerance + anchorTolerance / 2 : anchorTolerance;
            if (tracking && NearAnchor(point, tolerance)) return false;
            bool changed = triggered;
            Reset();
            tracking = true;
            anchor = point;
            int dpi = getDpi(point);
            anchorTolerance = (int)Math.Round(JitterDip * (dpi > 0 ? dpi : 96) / 96.0);
            startedAt = now;
            return changed;
        }

        internal bool TryTrigger(long now)
        {
            if (!tracking || triggered || now - startedAt < delay) return false;
            triggered = true;
            return true;
        }

        private bool NearAnchor(Point point, int tolerance)
        {
            return Math.Abs((long)point.X - anchor.X) <= tolerance && Math.Abs((long)point.Y - anchor.Y) <= tolerance;
        }

        private static int MonitorDpi(Point point)
        {
            var monitor = MonitorFromPoint(point, 2); // MONITOR_DEFAULTTONEAREST
            uint dpi, vertical;
            return monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out dpi, out vertical) == 0 ? (int)dpi : 96;
        }

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    }

    [Flags]
    internal enum CloseTrigger
    {
        None = 0,
        Lift = 1,
        Touch = 2,
        MoveAway = 4,
        All = Lift | Touch | MoveAway
    }

    internal sealed class PreviewCloseTracker
    {
        private bool wasInRange, wasInContact;
        private bool wasOverSource;

        internal void Begin(PenSample sample)
        {
            wasInRange = sample.InRange;
            wasInContact = sample.InContact;
            wasOverSource = true;
        }

        internal void Reset()
        {
            wasInRange = wasInContact = wasOverSource = false;
        }

        internal CloseTrigger Observe(PenSample sample, bool? overSource, bool insideInteractivePreview = false)
        {
            var events = CloseTrigger.None;
            if (wasInRange && !sample.InRange) events |= CloseTrigger.Lift;
            if (!wasInContact && sample.InContact && !insideInteractivePreview) events |= CloseTrigger.Touch;
            if (wasInRange && sample.InRange && wasOverSource && overSource == false && !insideInteractivePreview)
                events |= CloseTrigger.MoveAway;

            wasInRange = sample.InRange;
            wasInContact = sample.InContact;
            if (!sample.InRange || overSource == false) wasOverSource = false;
            else if (overSource == true && !insideInteractivePreview) wasOverSource = true;
            return events;
        }
    }

    internal sealed class HoverPosition
    {
        private readonly object gate = new object();
        private Point? current;
        internal HoverPosition(Point initial) { current = initial; }
        internal Point? Read() { lock (gate) return current; }
        internal void Move(Point point) { lock (gate) if (current.HasValue) current = point; }
        internal void End() { lock (gate) current = null; }
    }
}
