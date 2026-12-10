using System;
using System.Drawing;

namespace SurfacePenPeek
{
    internal sealed class HoverDwell
    {
        private const int Jitter = 10;
        private int delay;
        private Point anchor;
        private long startedAt;
        private bool tracking, triggered;

        internal HoverDwell(int delay) { this.delay = delay; }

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
        internal bool Track(Point? position, long now)
        {
            if (!position.HasValue)
            {
                bool close = triggered;
                Reset();
                return close;
            }

            Point point = position.Value;
            if (tracking && NearAnchor(point)) return false;
            bool changed = triggered;
            Reset();
            tracking = true;
            anchor = point;
            startedAt = now;
            return changed;
        }

        internal bool TryTrigger(long now)
        {
            if (!tracking || triggered || now - startedAt < delay) return false;
            triggered = true;
            return true;
        }

        private bool NearAnchor(Point point)
        {
            return System.Math.Abs((long)point.X - anchor.X) <= Jitter &&
                System.Math.Abs((long)point.Y - anchor.Y) <= Jitter;
        }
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
        private bool? wasInside;

        internal void Begin(PenSample sample)
        {
            wasInRange = sample.InRange;
            wasInContact = sample.InContact;
            wasInside = true;
        }

        internal CloseTrigger Observe(PenSample sample, bool? inside, bool insideInteractivePreview = false)
        {
            var events = CloseTrigger.None;
            if (wasInRange && !sample.InRange) events |= CloseTrigger.Lift;
            if (!wasInContact && sample.InContact && !insideInteractivePreview) events |= CloseTrigger.Touch;
            if (wasInRange && sample.InRange && wasInside == true && inside == false)
                events |= CloseTrigger.MoveAway;

            wasInRange = sample.InRange;
            wasInContact = sample.InContact;
            if (!sample.InRange) wasInside = null;
            else if (inside.HasValue) wasInside = inside;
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
