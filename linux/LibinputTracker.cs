using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace PawLinux
{
    public static unsafe class LibinputTracker
    {
        private static float _x = 683f;
        private static float _y = 384f;
        private static float _width = 1366f;
        private static float _height = 768f;
        private static bool _initialized = false;
        private static readonly object _syncLock = new object();

        public static (float X, float Y) GetPosition()
        {
            if (!_initialized) Initialize();
            lock (_syncLock) return (_x, _y);
        }

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            ReadNiriOutputSize();
            _x = _width * 0.5f;
            _y = _height * 0.5f;

            var worker = new Thread(EventLoop) { IsBackground = true };
            worker.Start();
        }

        private static void ReadNiriOutputSize()
        {
            try
            {
                var startInfo = new ProcessStartInfo("niri", "msg outputs")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false
                };
                using var process = Process.Start(startInfo);
                string output = process?.StandardOutput.ReadToEnd() ?? string.Empty;
                process?.WaitForExit();

                foreach (var line in output.Split('\n'))
                {
                    var trimmed = line.Trim();
                    if (trimmed.StartsWith("Logical size:"))
                    {
                        var parts = trimmed.Substring("Logical size:".Length).Trim().Split('x');
                        if (parts.Length == 2 &&
                            float.TryParse(parts[0].Trim(), out float w) &&
                            float.TryParse(parts[1].Trim(), out float h))
                        {
                            _width = w;
                            _height = h;
                            break;
                        }
                    }
                }
            }
            catch { }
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
            return fd < 0 ? -Marshal.GetLastWin32Error() : fd;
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

        [DllImport("libc")]
        private static extern int poll(ref PollFd fds, ulong nfds, int timeout);

        [DllImport("libudev.so.1")]
        private static extern IntPtr udev_new();

        [DllImport("libinput.so.10")]
        private static extern IntPtr libinput_udev_create_context(ref LibinputInterface iface, IntPtr userData, IntPtr udev);

        [DllImport("libinput.so.10")]
        private static extern int libinput_udev_assign_seat(IntPtr li, [MarshalAs(UnmanagedType.LPStr)] string seatId);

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
            var iface = new LibinputInterface
            {
                open_restricted = &OpenRestricted,
                close_restricted = &CloseRestricted
            };

            IntPtr udev = udev_new();
            if (udev == IntPtr.Zero) return;

            IntPtr li = libinput_udev_create_context(ref iface, IntPtr.Zero, udev);
            if (li == IntPtr.Zero) return;

            if (libinput_udev_assign_seat(li, "seat0") != 0) return;

            int fd = libinput_get_fd(li);
            const int LIBINPUT_EVENT_POINTER_MOTION = 400;
            const int LIBINPUT_EVENT_POINTER_MOTION_ABSOLUTE = 401;

            while (true)
            {
                var pfd = new PollFd { fd = fd, events = 1, revents = 0 };
                poll(ref pfd, 1, -1);

                if (libinput_dispatch(li) != 0) break;

                IntPtr ev;
                while ((ev = libinput_get_event(li)) != IntPtr.Zero)
                {
                    int eventType = libinput_event_get_type(ev);
                    if (eventType == LIBINPUT_EVENT_POINTER_MOTION)
                    {
                        IntPtr pev = libinput_event_get_pointer_event(ev);
                        float dx = (float)libinput_event_pointer_get_dx(pev);
                        float dy = (float)libinput_event_pointer_get_dy(pev);
                        lock (_syncLock)
                        {
                            _x = Math.Clamp(_x + dx, 0f, _width);
                            _y = Math.Clamp(_y + dy, 0f, _height);
                        }
                    }
                    else if (eventType == LIBINPUT_EVENT_POINTER_MOTION_ABSOLUTE)
                    {
                        IntPtr pev = libinput_event_get_pointer_event(ev);
                        float ax = (float)libinput_event_pointer_get_absolute_x_transformed(pev, (uint)_width);
                        float ay = (float)libinput_event_pointer_get_absolute_y_transformed(pev, (uint)_height);
                        lock (_syncLock)
                        {
                            _x = ax;
                            _y = ay;
                        }
                    }
                    libinput_event_destroy(ev);
                }
            }
        }
    }
}
