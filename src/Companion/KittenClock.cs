using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using Timer = System.Windows.Forms.Timer;

namespace nondara
{
    // A 15 ms WM_TIMER cannot divide a 30 fps film evenly. Wake once for
    // the next film boundary, without changing the system timer resolution.
    // Only the UI thread may sample the film or touch the shared artwork.
    internal sealed class KittenClock : IDisposable
    {
        private sealed class Alarm : WaitHandle
        {
            internal Alarm(SafeWaitHandle handle) { SafeWaitHandle=handle; }
        }

        [DllImport("kernel32.dll",EntryPoint="CreateWaitableTimerExW")]
        private static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attributes,IntPtr name,uint flags,uint access);
        [DllImport("kernel32.dll")]
        private static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long due,int period,IntPtr callback,IntPtr state,bool resume);
        [DllImport("kernel32.dll")]
        private static extern bool CancelWaitableTimer(SafeWaitHandle timer);

        private readonly Control owner;
        private readonly Func<double> elapsed;
        private readonly Action advance;
        private readonly MethodInvoker deliver;
        private readonly Timer fallback = new Timer { Interval=15 };
        private readonly Alarm alarm;
        private RegisteredWaitHandle wait;
        private bool enabled, disposed;

        internal KittenClock(Control owner,Func<double> elapsed,Action advance)
        {
            this.owner=owner;
            this.elapsed=elapsed;
            this.advance=advance;
            deliver=Deliver;
            owner.HandleCreated+=HandleCreated;
            fallback.Tick+=delegate { if (enabled) advance(); };
            try
            {
                const uint highResolution=2, synchronizeAndModify=0x100002;
                var handle=CreateWaitableTimerEx(IntPtr.Zero,IntPtr.Zero,highResolution,synchronizeAndModify);
                if (handle.IsInvalid) { handle.Dispose(); return; }
                alarm=new Alarm(handle);
            }
            catch (EntryPointNotFoundException) { } // Older Windows uses the UI timer.
        }

        internal bool Enabled
        {
            get { return enabled; }
            set
            {
                if (disposed || value==enabled) return;
                enabled=value;
                if (enabled)
                {
                    if (alarm!=null)
                        wait=ThreadPool.RegisterWaitForSingleObject(alarm,Wake,null,Timeout.Infinite,false);
                    Resync();
                }
                else
                {
                    fallback.Stop();
                    if (alarm!=null) CancelWaitableTimer(alarm.SafeWaitHandle);
                    if (wait!=null) { wait.Unregister(null); wait=null; }
                }
            }
        }

        private void HandleCreated(object sender,EventArgs e) { Resync(); }

        internal void Resync()
        {
            if (!enabled || !owner.IsHandleCreated || fallback.Enabled) return;
            double t=elapsed();
            double next=(KittenStrip.Tick(t)+1)/(double)KittenStrip.Fps;
            long due=-Math.Max(1L,(long)Math.Ceiling((next-t)*10000000));
            if (alarm==null || !SetWaitableTimer(alarm.SafeWaitHandle,ref due,0,IntPtr.Zero,IntPtr.Zero,false))
                fallback.Start();
        }

        private void Wake(object state,bool timedOut)
        {
            try { owner.BeginInvoke(deliver); }
            catch (InvalidOperationException) { } // Handle destroyed while dispatching.
        }

        private void Deliver()
        {
            if (!enabled || owner.IsDisposed || owner.Disposing) return;
            advance();
            Resync();
        }

        internal void Stop() { Enabled=false; }

        public void Dispose()
        {
            if (disposed) return;
            Stop();
            disposed=true;
            owner.HandleCreated-=HandleCreated;
            if (alarm!=null) alarm.Dispose();
            fallback.Dispose();
        }
    }
}
