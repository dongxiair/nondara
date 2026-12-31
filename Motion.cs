using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nondara
{
    // Each transition owns one value. All visible transitions share the UI thread
    // and a single clock which sleeps between interactions.
    internal sealed class Motion
    {
        private static readonly List<Motion> Active = new List<Motion>();
        private static readonly Timer Clock = new Timer { Interval = 15 };
        private static readonly Stopwatch Time = Stopwatch.StartNew();
        private readonly Control owner;
        private readonly Action redraw;
        private float from, target;
        private long start;
        private int duration;
        private bool linear;
        internal float Value { get; private set; }
        internal static bool Reduce { get; set; }

        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);

        internal static bool Enabled
        {
            get
            {
                int enabled;
                const uint getClientAreaAnimation = 0x1042;
                return !Reduce && !SystemInformation.HighContrast &&
                    (!SystemParametersInfo(getClientAreaAnimation, 0, out enabled, 0) || enabled != 0);
            }
        }

        static Motion()
        {
            Clock.Tick += delegate
            {
                long now = Time.ElapsedMilliseconds;
                for (int i = Active.Count - 1; i >= 0; i--)
                {
                    Motion item = Active[i];
                    if (item.owner.IsDisposed || item.owner.Disposing)
                    {
                        Active.RemoveAt(i);
                        continue;
                    }
                    if (now < item.start && !Reduce) continue;
                    float rest = Math.Max(0, 1f - (now - item.start) / (float)item.duration);
                    if (Reduce || !item.owner.Visible) rest = 0;
                    float remaining = item.linear ? rest : rest * rest * rest;
                    item.Value = item.target + (item.from - item.target) * remaining;
                    if (rest == 0) Active.RemoveAt(i);
                    item.redraw();
                }
                if (Active.Count == 0) Clock.Stop();
            };
        }

        internal Motion(Control owner, float initial = 0, Action redraw = null)
        {
            this.owner = owner;
            this.redraw = redraw ?? owner.Invalidate;
            target = Value = initial;
        }

        internal void To(float end, int milliseconds = 165, int delay = 0)
        {
            if (target == end) return;
            Animate(Value, end, milliseconds, delay);
        }

        internal void Animate(float begin, float end, int milliseconds, int delay = 0, bool linear = false)
        {
            Active.Remove(this);
            target = end;
            if (milliseconds <= 0 || begin == end || !Enabled)
            {
                Value = end;
            }
            else
            {
                from = Value = begin;
                duration = milliseconds;
                this.linear = linear;
                start = Time.ElapsedMilliseconds + delay;
                Active.Add(this);
                Clock.Start();
            }
            redraw();
        }
    }
}
