using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace PawLinux
{
    public static unsafe class LibinputTracker
    {
        private static float _x;
        private static float _y;
        private static float _width;
        private static float _height;
        private static bool _initialized = false;
        private static bool _hasPosition;
        private static readonly bool Debug = Environment.GetEnvironmentVariable("PAW_DEBUG") == "1";
        private static readonly object _syncLock = new object();

        public static (float X, float Y) GetPosition(float width, float height, out bool hasPosition)
        {
            bool start = false;
            (float X, float Y) position;
            lock (_syncLock)
            {
                _width = Math.Max(1f, width);
                _height = Math.Max(1f, height);
                if (!_initialized)
                {
                    // Relative libinput events have no compositor cursor-position baseline.
                    _x = _width * 0.5f;
                    _y = _height * 0.5f;
                    _initialized = true;
                    start = true;
                }
                _x = Math.Clamp(_x, 0f, _width);
                _y = Math.Clamp(_y, 0f, _height);
                hasPosition = _hasPosition;
                position = (_x, _y);
            }
            if (start)
            {
                var worker = new Thread(EventLoop) { IsBackground = true, Name = "PawCursor libinput tracker" };
                worker.Start();
            }
            return position;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LibinputInterface
        {
            public delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, int> open_restricted;
            public delegate* unmanaged[Cdecl]<int, IntPtr, void> close_restricted;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PollFd
        {
            public int fd;
            public short events;
            public short revents;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static int OpenRestricted(IntPtr path, int flags, IntPtr userData)
        {
            int fd = open(path, flags);
            int error = fd < 0 ? Marshal.GetLastWin32Error() : 0;
            if (Debug)
                Console.Error.WriteLine($"PawCursor libinput open {Marshal.PtrToStringUTF8(path)}: " +
                    (fd < 0 ? $"failed (errno {error})" : $"fd {fd}"));
            return fd < 0 ? -error : fd;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void CloseRestricted(int fd, IntPtr userData)
        {
            close(fd);
        }

        [DllImport("libc", SetLastError = true)]
        private static extern int open(IntPtr pathname, int flags);

        [DllImport("libc", SetLastError = true)]
        private static extern int close(int fd);

        [DllImport("libc", SetLastError = true)]
        private static extern int poll(ref PollFd fds, ulong nfds, int timeout);

        [DllImport("libudev.so.1")]
        private static extern IntPtr udev_new();

        [DllImport("libudev.so.1")]
        private static extern IntPtr udev_unref(IntPtr udev);

        [DllImport("libinput.so.10")]
        private static extern IntPtr libinput_udev_create_context(ref LibinputInterface iface, IntPtr userData, IntPtr udev);

        [DllImport("libinput.so.10")]
        private static extern int libinput_udev_assign_seat(IntPtr li, [MarshalAs(UnmanagedType.LPStr)] string seatId);

        [DllImport("libinput.so.10")]
        private static extern IntPtr libinput_unref(IntPtr li);

        [DllImport("libinput.so.10")]
        private static extern int libinput_get_fd(IntPtr li);

        [DllImport("libinput.so.10")]
        private static extern int libinput_dispatch(IntPtr li);

        [DllImport("libinput.so.10")]
        private static extern IntPtr libinput_get_event(IntPtr li);

        [DllImport("libinput.so.10")]
        private static extern int libinput_event_get_type(IntPtr ev);

        [DllImport("libinput.so.10")]
        private static extern void libinput_event_destroy(IntPtr ev);

        [DllImport("libinput.so.10")]
        private static extern IntPtr libinput_event_get_pointer_event(IntPtr ev);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_pointer_get_dx(IntPtr pev);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_pointer_get_dy(IntPtr pev);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_pointer_get_absolute_x_transformed(IntPtr pev, uint width);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_pointer_get_absolute_y_transformed(IntPtr pev, uint height);

        private static void EventLoop()
        {
            IntPtr udev = IntPtr.Zero;
            IntPtr li = IntPtr.Zero;
            try
            {
                var iface = new LibinputInterface
                {
                    open_restricted = &OpenRestricted,
                    close_restricted = &CloseRestricted
                };

                udev = udev_new();
                if (udev == IntPtr.Zero)
                    throw new InvalidOperationException("libudev could not create a context.");

                li = libinput_udev_create_context(ref iface, IntPtr.Zero, udev);
                if (li == IntPtr.Zero)
                    throw new InvalidOperationException("libinput could not create a udev context.");

                string seat = Environment.GetEnvironmentVariable("XDG_SEAT");
                if (string.IsNullOrEmpty(seat)) seat = "seat0";
                if (libinput_udev_assign_seat(li, seat) != 0)
                    throw new InvalidOperationException($"libinput could not access seat '{seat}'. Check the session's input-device permissions.");
                if (Debug) Console.Error.WriteLine($"PawCursor libinput assigned seat {seat}.");

                int fd = libinput_get_fd(li);
                if (fd < 0) throw new InvalidOperationException("libinput returned an invalid event descriptor.");
                const int LIBINPUT_EVENT_POINTER_MOTION = 400;
                const int LIBINPUT_EVENT_POINTER_MOTION_ABSOLUTE = 401;

                while (true)
                {
                    var pfd = new PollFd { fd = fd, events = 1, revents = 0 };
                    int ready = poll(ref pfd, 1, -1);
                    if (ready < 0)
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == 4) continue;
                        throw new InvalidOperationException($"Polling libinput failed with errno {error}.");
                    }
                    if (libinput_dispatch(li) != 0)
                        throw new InvalidOperationException("libinput could not dispatch pointer events.");

                    IntPtr ev;
                    while ((ev = libinput_get_event(li)) != IntPtr.Zero)
                    {
                        try
                        {
                            int eventType = libinput_event_get_type(ev);
                            IntPtr pev;
                            if (eventType == LIBINPUT_EVENT_POINTER_MOTION)
                            {
                                pev = libinput_event_get_pointer_event(ev);
                                float dx = (float)libinput_event_pointer_get_dx(pev);
                                float dy = (float)libinput_event_pointer_get_dy(pev);
                                lock (_syncLock)
                                {
                                    _x = Math.Clamp(_x + dx, 0f, _width);
                                    _y = Math.Clamp(_y + dy, 0f, _height);
                                    _hasPosition = true;
                                }
                                LogPosition();
                            }
                            else if (eventType == LIBINPUT_EVENT_POINTER_MOTION_ABSOLUTE)
                            {
                                pev = libinput_event_get_pointer_event(ev);
                                lock (_syncLock)
                                {
                                    _x = (float)libinput_event_pointer_get_absolute_x_transformed(pev, (uint)_width);
                                    _y = (float)libinput_event_pointer_get_absolute_y_transformed(pev, (uint)_height);
                                    _hasPosition = true;
                                }
                                LogPosition();
                            }
                        }
                        finally
                        {
                            libinput_event_destroy(ev);
                        }
                    }

                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"PawCursor libinput tracker stopped: {ex.Message}");
            }
            finally
            {
                if (li != IntPtr.Zero) libinput_unref(li);
                if (udev != IntPtr.Zero) udev_unref(udev);
            }
        }

        private static void LogPosition()
        {
            if (!Debug) return;
            lock (_syncLock)
                Console.Error.WriteLine($"PawCursor libinput position: {_x:0.0},{_y:0.0} ({_width:0}x{_height:0})");
        }
    }
}
