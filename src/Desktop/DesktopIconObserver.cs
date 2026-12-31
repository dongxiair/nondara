using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Accessibility;

namespace nondara
{
    internal sealed class DesktopIconObserver : IDisposable
    {
        private const uint ClientObject = unchecked((uint)-4);
        private const int Invisible = 0x8000;
        private const int Offscreen = 0x10000;
        private const uint ObjectCreate = 0x8000;
        private const uint ObjectDestroy = 0x8001;
        private const uint ObjectFocus = 0x8005;
        private const uint ObjectParentChange = 0x800F;
        private const uint SkipOwnProcess = 0x0002;
        private static readonly Rectangle[] EmptyBounds = new Rectangle[0];

        private readonly SynchronizationContext dispatcher;
        private readonly Action changed;
        private readonly WinEventObserver observeEvents;
        private readonly object mailbox = new object();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private bool disposed, stopping;
        private Request queued;
        private IntPtr view, parent, hook;
        private int revision, requestedRevision = -1;

        private sealed class Request
        {
            internal readonly IntPtr View;
            internal readonly int Revision;
            internal Request(IntPtr view, int revision) { View = view; Revision = revision; }
        }

        internal DesktopIconObserver(Action changed)
        {
            this.changed = changed;
            dispatcher = SynchronizationContext.Current as WindowsFormsSynchronizationContext ?? new WindowsFormsSynchronizationContext();
            observeEvents = OnWinEvent;
            var reader = new Thread(ReadLoop) { IsBackground = true, Name = "nondara desktop icons" };
            reader.SetApartmentState(ApartmentState.STA);
            reader.Start();
        }

        internal Rectangle[] Bounds { get; private set; }

        internal void Observe(IntPtr listView)
        {
            if (disposed || view == listView) return;
            StopObservingEvents();
            view = listView;
            parent = listView == IntPtr.Zero ? IntPtr.Zero : GetParent(listView);
            revision++;
            Publish(null);
            if (view == IntPtr.Zero) return;
            uint process;
            uint thread = GetWindowThreadProcessId(view, out process);
            if (process != 0 && thread != 0)
                hook = SetWinEventHook(ObjectCreate, ObjectParentChange, IntPtr.Zero, observeEvents, process, thread, SkipOwnProcess);
            Refresh();
        }

        internal void Refresh()
        {
            if (disposed || view == IntPtr.Zero || requestedRevision == revision) return;
            requestedRevision = revision;
            lock (mailbox)
            {
                queued = new Request(view, revision);
                wake.Set();
            }
        }

        private void OnWinEvent(IntPtr source, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time)
        {
            if (disposed || source != hook || window == IntPtr.Zero || (window != view && window != parent) || eventId == ObjectFocus) return;
            revision++;
            Publish(null);
            if (window == view && eventId == ObjectDestroy)
            {
                Observe(IntPtr.Zero);
                return;
            }
            Refresh();
        }

        private void Publish(Rectangle[] bounds)
        {
            var previous = Bounds;
            if (previous == bounds || (previous != null && bounds != null && previous.SequenceEqual(bounds))) return;
            Bounds = bounds;
            if (changed != null) changed();
        }

        private void ReadLoop()
        {
            using (wake)
            {
                while (true)
                {
                    wake.WaitOne();
                    Request request;
                    lock (mailbox)
                    {
                        if (stopping) return;
                        request = queued;
                        queued = null;
                    }
                    if (request == null) continue;
                    Rectangle[] bounds = ReadVisibleBounds(request.View);
                    try { dispatcher.Post(delegate { Complete(request, bounds); }, null); }
                    catch (InvalidAsynchronousStateException) { }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }
                }
            }
        }

        private void Complete(Request request, Rectangle[] bounds)
        {
            if (disposed || request.View != view || request.Revision != revision) return;
            requestedRevision = -1;
            Publish(bounds);
        }

        internal static Rectangle[] ReadVisibleBounds(IntPtr listView)
        {
            if (listView == IntPtr.Zero || !IsWindow(listView)) return null;
            if (!IsWindowVisible(listView)) return IsWindow(listView) ? EmptyBounds : null;
            object accessible = null;
            try
            {
                Guid interfaceId = typeof(IAccessible).GUID;
                if (AccessibleObjectFromWindow(listView, ClientObject, ref interfaceId, out accessible) < 0) return null;
                var list = accessible as IAccessible;
                if (list == null) return null;
                int count = list.accChildCount;
                if (count < 0) return null;
                var bounds = new List<Rectangle>();
                const int batchSize = 64;
                for (int start = 0; start < count; start += batchSize)
                {
                    var children = new object[Math.Min(batchSize, count - start)];
                    try
                    {
                        int fetched;
                        if (AccessibleChildren(list, start, children.Length, children, out fetched) < 0 || fetched != children.Length) return null;
                        foreach (var entry in children)
                        {
                            var child = entry as IAccessible;
                            if (child == null && !(entry is int)) return null;
                            if (!ReadItem(child ?? list, child == null ? entry : 0, bounds)) return null;
                        }
                    }
                    finally
                    {
                        foreach (var child in children) Release(child);
                    }
                }
                if (!IsWindow(listView) || list.accChildCount != count) return null;
                if (!IsWindowVisible(listView)) return IsWindow(listView) ? EmptyBounds : null;
                return bounds.Distinct().OrderBy(rectangle => rectangle.Left).ThenBy(rectangle => rectangle.Top)
                    .ThenBy(rectangle => rectangle.Width).ThenBy(rectangle => rectangle.Height).ToArray();
            }
            catch (COMException) { return null; }
            catch (InvalidCastException) { return null; }
            catch (InvalidComObjectException) { return null; }
            catch (ArgumentException) { return null; }
            finally { Release(accessible); }
        }

        private static bool ReadItem(IAccessible accessible, object childId, List<Rectangle> bounds)
        {
            object state = accessible.get_accState(childId);
            if (!(state is int)) return false;
            if (((int)state & (Invisible | Offscreen)) != 0) return true;
            int x, y, width, height;
            accessible.accLocation(out x, out y, out width, out height, childId);
            if (width < 1 || height < 1) return false;
            var target = new Rectangle(x, y, width, height);
            target.Inflate(4, 4);
            bounds.Add(target);
            return true;
        }

        private static void Release(object instance)
        {
            if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
        }

        private void StopObservingEvents()
        {
            if (hook == IntPtr.Zero) return;
            UnhookWinEvent(hook);
            hook = IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            StopObservingEvents();
            lock (mailbox)
            {
                stopping = true;
                queued = null;
                wake.Set();
            }
        }

        private delegate void WinEventObserver(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time);

        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
            WinEventObserver callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromWindow(IntPtr window, uint objectId, ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out object accessible);
        [DllImport("oleacc.dll")] private static extern int AccessibleChildren(IAccessible container, int start, int count,
            [Out, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.Struct, SizeParamIndex = 2)] object[] children, out int fetched);
    }
}
