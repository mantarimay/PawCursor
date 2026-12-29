using System;
using System.Collections.Generic;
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
        private static readonly Queue<int> _pressQueue = new Queue<int>();
        private static int _heldButtons;
        private static double _verticalScrollDelta;
        private static double _horizontalScrollDelta;
        private static float _pressX;
        private static float _pressY;
        private static bool _dragged;
        private const float DragStartDistance = 3f;
        private static float _lastCompX = float.NaN;
        private static float _lastCompY = float.NaN;
        private static readonly bool Debug = Environment.GetEnvironmentVariable("PAW_DEBUG") == "1";
        private static readonly object _syncLock = new object();

        public static (float X, float Y) GetInput(
            float width, float height,
            bool hasCompositorPos, float compX, float compY,
            out bool hasPosition, out int pressedButtons, out int heldButtons, out int scroll, out bool dragging)
        {
            bool start = false;
            (float X, float Y) position;
            lock (_syncLock)
            {
                _width = Math.Max(1f, width);
                _height = Math.Max(1f, height);
                if (!_initialized)
                {
                    _x = hasCompositorPos ? compX : _width * 0.5f;
                    _y = hasCompositorPos ? compY : _height * 0.5f;
                    _initialized = true;
                    start = true;
                }
                else if (hasCompositorPos && (compX != _lastCompX || compY != _lastCompY))
                {
                    // Sync with real compositor pointer position whenever XWayland/GDK reports movement
                    _x = compX;
                    _y = compY;
                    _hasPosition = true;
                }
                if (hasCompositorPos)
                {
                    _lastCompX = compX;
                    _lastCompY = compY;
                }
                _x = Math.Clamp(_x, 0f, _width);
                _y = Math.Clamp(_y, 0f, _height);
                position = (_x, _y);
            }
            if (start)
            {
                var worker = new Thread(EventLoop) { IsBackground = true, Name = "PawCursor libinput tracker" };
                worker.Start();
            }
            lock (_syncLock)
            {
                hasPosition = _hasPosition || hasCompositorPos;
                pressedButtons = _pressQueue.Count == 0 ? 0 : _pressQueue.Dequeue();
                heldButtons = _heldButtons;
                int vertical = (int)Math.Round(_verticalScrollDelta, MidpointRounding.AwayFromZero);
                int horizontal = (int)Math.Round(_horizontalScrollDelta, MidpointRounding.AwayFromZero);
                scroll = Math.Abs(vertical) >= Math.Abs(horizontal) ? vertical : horizontal;
                _verticalScrollDelta -= vertical;
                _horizontalScrollDelta -= horizontal;
                dragging = (_heldButtons & 1) != 0 && _dragged;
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
        private static extern IntPtr libinput_event_get_device(IntPtr ev);

        [DllImport("libinput.so.10")]
        private static extern void libinput_event_destroy(IntPtr ev);

        [DllImport("libinput.so.10")]
        private static extern uint libinput_device_config_tap_get_finger_count(IntPtr device);

        [DllImport("libinput.so.10")]
        private static extern int libinput_device_config_tap_set_enabled(IntPtr device, int enabled);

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

        [DllImport("libinput.so.10")]
        private static extern uint libinput_event_pointer_get_button(IntPtr pev);

        [DllImport("libinput.so.10")]
        private static extern int libinput_event_pointer_get_button_state(IntPtr pev);

        [DllImport("libinput.so.10")]
        private static extern int libinput_event_pointer_has_axis(IntPtr pev, int axis);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_pointer_get_axis_value(IntPtr pev, int axis);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_pointer_get_scroll_value(IntPtr pev, int axis);

        [DllImport("libinput.so.10")]
        private static extern IntPtr libinput_event_get_gesture_event(IntPtr ev);

        [DllImport("libinput.so.10")]
        private static extern uint libinput_event_gesture_get_finger_count(IntPtr gev);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_gesture_get_dx(IntPtr gev);

        [DllImport("libinput.so.10")]
        private static extern double libinput_event_gesture_get_dy(IntPtr gev);

        private const int LIBINPUT_EVENT_DEVICE_ADDED = 1;
        private const int LIBINPUT_EVENT_POINTER_MOTION = 400;
        private const int LIBINPUT_EVENT_POINTER_MOTION_ABSOLUTE = 401;
        private const int LIBINPUT_EVENT_POINTER_BUTTON = 402;
        private const int LIBINPUT_EVENT_POINTER_AXIS = 403;
        private const int LIBINPUT_EVENT_POINTER_SCROLL_WHEEL = 500;
        private const int LIBINPUT_EVENT_POINTER_SCROLL_FINGER = 501;
        private const int LIBINPUT_EVENT_GESTURE_SWIPE_BEGIN = 800;
        private const int LIBINPUT_EVENT_GESTURE_SWIPE_UPDATE = 801;
        private const int LIBINPUT_EVENT_GESTURE_SWIPE_END = 802;
        private const int LIBINPUT_EVENT_GESTURE_PINCH_BEGIN = 803;
        private const int LIBINPUT_EVENT_GESTURE_PINCH_END = 805;
        private const int LIBINPUT_EVENT_GESTURE_HOLD_BEGIN = 806;
        private const int LIBINPUT_EVENT_GESTURE_HOLD_END = 807;

        private static void UpdateDragState()
        {
            if ((_heldButtons & 1) == 0 || _dragged)
                return;

            float dx = _x - _pressX;
            float dy = _y - _pressY;
            _dragged = dx * dx + dy * dy > DragStartDistance * DragStartDistance;
        }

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
                const int LIBINPUT_POINTER_AXIS_SCROLL_VERTICAL = 0;
                const int LIBINPUT_POINTER_AXIS_SCROLL_HORIZONTAL = 1;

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
                            if (eventType == LIBINPUT_EVENT_DEVICE_ADDED)
                            {
                                IntPtr device = libinput_event_get_device(ev);
                                if (device != IntPtr.Zero &&
                                    libinput_device_config_tap_get_finger_count(device) > 0)
                                {
                                    int status = libinput_device_config_tap_set_enabled(device, 1);
                                    if (Debug)
                                        Console.Error.WriteLine(status == 0
                                            ? "PawCursor libinput enabled touchpad tapping."
                                            : $"PawCursor libinput could not enable touchpad tapping (status {status}).");
                                }
                            }
                            IntPtr pev;
                            if (eventType is LIBINPUT_EVENT_POINTER_MOTION or
                                LIBINPUT_EVENT_POINTER_MOTION_ABSOLUTE or
                                LIBINPUT_EVENT_POINTER_BUTTON or
                                LIBINPUT_EVENT_POINTER_AXIS or
                                LIBINPUT_EVENT_POINTER_SCROLL_WHEEL or
                                LIBINPUT_EVENT_POINTER_SCROLL_FINGER)
                            {
                                pev = libinput_event_get_pointer_event(ev);
                                if (eventType == LIBINPUT_EVENT_POINTER_MOTION)
                                {
                                    float dx = (float)libinput_event_pointer_get_dx(pev);
                                    float dy = (float)libinput_event_pointer_get_dy(pev);
                                    lock (_syncLock)
                                    {
                                        _x = Math.Clamp(_x + dx, 0f, _width);
                                        _y = Math.Clamp(_y + dy, 0f, _height);
                                        _hasPosition = true;
                                        UpdateDragState();
                                    }
                                    LogPosition();
                                }
                                else if (eventType == LIBINPUT_EVENT_POINTER_MOTION_ABSOLUTE)
                                {
                                    lock (_syncLock)
                                    {
                                        _x = (float)libinput_event_pointer_get_absolute_x_transformed(pev, (uint)_width);
                                        _y = (float)libinput_event_pointer_get_absolute_y_transformed(pev, (uint)_height);
                                        _hasPosition = true;
                                        UpdateDragState();
                                    }
                                    LogPosition();
                                }
                                else if (eventType == LIBINPUT_EVENT_POINTER_BUTTON)
                                {
                                    uint code = libinput_event_pointer_get_button(pev);
                                    int mask = code switch { 272 or 330 => 1, 273 => 2, 274 => 4, _ => 0 };
                                    int state = libinput_event_pointer_get_button_state(pev);
                                    if (mask != 0)
                                    {
                                        lock (_syncLock)
                                        {
                                            if (state == 1 && (_heldButtons & mask) == 0)
                                            {
                                                _pressQueue.Enqueue(mask);
                                                _heldButtons |= mask;
                                                if (mask == 1)
                                                {
                                                    _pressX = _x;
                                                    _pressY = _y;
                                                    _dragged = false;
                                                }
                                            }
                                            else if (state == 0)
                                            {
                                                _heldButtons &= ~mask;
                                                if (mask == 1)
                                                    _dragged = false;
                                            }
                                        }
                                        if (Debug)
                                            Console.Error.WriteLine($"PawCursor libinput button {code}: " +
                                                (state == 1 ? "pressed" : "released"));
                                    }
                                }
                                else if (eventType is LIBINPUT_EVENT_POINTER_AXIS or
                                         LIBINPUT_EVENT_POINTER_SCROLL_WHEEL or
                                         LIBINPUT_EVENT_POINTER_SCROLL_FINGER)
                                {
                                    for (int axis = LIBINPUT_POINTER_AXIS_SCROLL_VERTICAL;
                                         axis <= LIBINPUT_POINTER_AXIS_SCROLL_HORIZONTAL; axis++)
                                    {
                                        if (libinput_event_pointer_has_axis(pev, axis) == 0)
                                            continue;
                                        double value = eventType is LIBINPUT_EVENT_POINTER_SCROLL_WHEEL or
                                            LIBINPUT_EVENT_POINTER_SCROLL_FINGER
                                            ? libinput_event_pointer_get_scroll_value(pev, axis)
                                            : libinput_event_pointer_get_axis_value(pev, axis);
                                        lock (_syncLock)
                                        {
                                            if (axis == LIBINPUT_POINTER_AXIS_SCROLL_VERTICAL)
                                                _verticalScrollDelta += value * 8;
                                            else
                                                _horizontalScrollDelta += value * 8;
                                        }
                                        if (Debug)
                                            Console.Error.WriteLine($"PawCursor libinput scroll axis {axis}: {value:0.##}");
                                    }
                                }
                            }
                            else if (eventType is >= LIBINPUT_EVENT_GESTURE_SWIPE_BEGIN and <= LIBINPUT_EVENT_GESTURE_HOLD_END)
                            {
                                IntPtr gesture = libinput_event_get_gesture_event(ev);
                                if (gesture != IntPtr.Zero)
                                {
                                    uint fingers = libinput_event_gesture_get_finger_count(gesture);
                                    if (eventType == LIBINPUT_EVENT_GESTURE_SWIPE_UPDATE && fingers >= 3)
                                    {
                                        double dx = libinput_event_gesture_get_dx(gesture);
                                        double dy = libinput_event_gesture_get_dy(gesture);
                                        lock (_syncLock)
                                        {
                                            _horizontalScrollDelta += dx * 8;
                                            _verticalScrollDelta += dy * 8;
                                        }
                                        if (Debug)
                                            Console.Error.WriteLine($"PawCursor libinput swipe scroll: {fingers} fingers, {dx:0.##},{dy:0.##}");
                                    }
                                    if (Debug && fingers >= 2 &&
                                        eventType is LIBINPUT_EVENT_GESTURE_SWIPE_BEGIN or LIBINPUT_EVENT_GESTURE_SWIPE_END or
                                            LIBINPUT_EVENT_GESTURE_PINCH_BEGIN or LIBINPUT_EVENT_GESTURE_PINCH_END or
                                            LIBINPUT_EVENT_GESTURE_HOLD_BEGIN or LIBINPUT_EVENT_GESTURE_HOLD_END)
                                        Console.Error.WriteLine($"PawCursor libinput gesture {eventType}: {fingers} fingers.");
                                }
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
