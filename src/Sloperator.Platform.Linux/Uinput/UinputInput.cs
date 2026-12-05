using System.Runtime.InteropServices;
using System.Text;
using Sloperator.Core.Platform;
using static Sloperator.Platform.Linux.InputCodes;

namespace Sloperator.Platform.Linux.Uinput;

/// <summary>
/// The keyboard layouts the desktop has and which is active, to type a character with the keys of
/// a layout that has it: under Wayland a program can only press keys, not send characters.
/// </summary>
internal interface IKeyboardLayouts
{
    /// <summary>The layouts as xkb names ("us", "ru"), in the desktop's order.</summary>
    IReadOnlyList<string> Layouts();

    int Current();

    void Switch(int index);
}

/// <summary>
/// Mouse and keyboard under Wayland, where no program may send another one input: two virtual
/// devices of the kernel's (uinput), a keyboard and an absolute pointer like a VM's tablet, which
/// the compositor takes as hardware. Opening /dev/uinput takes write access to it (a udev rule
/// giving it to the "input" group).
/// </summary>
/// <remarks>
/// The pointer's axes span the whole desktop (<c>desktop</c>, in the compositor's
/// coordinates): KWin maps an absolute device's range onto its workspace. Text goes as key presses
/// of the layout that has each character, switched to for it (<see cref="IKeyboardLayouts"/>) and
/// back after; the keys of US English and Russian are known (<see cref="Keys"/>).
/// </remarks>
internal sealed unsafe class UinputInput : IInputController, IDisposable
{
    private const int ClickHoldMs = 50;
    internal const int AxisMax = 65535;

    private readonly object _gate = new();
    private readonly int _keyboard;
    private readonly int _pointer;
    private readonly Func<ScreenRect> _desktop;
    private readonly Func<(int X, int Y)?> _cursor;
    private readonly IKeyboardLayouts? _layouts;
    private (int X, int Y) _lastMove;

    /// <summary>The axis values last sent; the device starts at 0, 0.</summary>
    private int _sentX, _sentY;

    /// <summary>Whether virtual devices can be made: /dev/uinput is there and writable.</summary>
    public static bool Available => File.Exists("/dev/uinput") && Libc.Access("/dev/uinput", Libc.W_OK) == 0;

    public UinputInput(Func<ScreenRect> desktop, Func<(int X, int Y)?> cursor, IKeyboardLayouts? layouts)
    {
        _desktop = desktop;
        _cursor = cursor;
        _layouts = layouts;
        _keyboard = Create("keyboard", fd =>
        {
            Set(fd, UI_SET_EVBIT, EV_KEY);
            for (var code = 1; code < 256; code++)
                Set(fd, UI_SET_KEYBIT, code);
        });
        _pointer = Create("pointer", fd =>
        {
            Set(fd, UI_SET_EVBIT, EV_KEY);
            Set(fd, UI_SET_KEYBIT, BTN_LEFT);
            Set(fd, UI_SET_KEYBIT, BTN_RIGHT);
            Set(fd, UI_SET_KEYBIT, BTN_MIDDLE);
            Set(fd, UI_SET_EVBIT, EV_REL);
            Set(fd, UI_SET_RELBIT, REL_WHEEL);
            Set(fd, UI_SET_RELBIT, REL_HWHEEL);
            Set(fd, UI_SET_EVBIT, EV_ABS);
            Set(fd, UI_SET_ABSBIT, ABS_X);
            Set(fd, UI_SET_ABSBIT, ABS_Y);
            foreach (var axis in new[] { ABS_X, ABS_Y })
            {
                var abs = new UinputAbsSetup { Code = axis, Minimum = 0, Maximum = AxisMax };
                Check(Libc.Ioctl(fd, UI_ABS_SETUP, &abs), "UI_ABS_SETUP");
            }
        });
        // The compositor takes a moment to see new devices; input sent before is lost.
        Thread.Sleep(300);
    }

    private static int Create(string kind, Action<int> setUp)
    {
        var fd = Libc.Open("/dev/uinput", Libc.O_WRONLY | Libc.O_NONBLOCK | Libc.O_CLOEXEC);
        if (fd < 0)
            throw new UnauthorizedAccessException(
                "Can't open /dev/uinput, which Sloperator needs to use the mouse and keyboard under Wayland. " +
                "Give it to the input group with a udev rule and add yourself to that group (see the README).");
        setUp(fd);
        var setup = new UinputSetup { BusType = BUS_VIRTUAL, Vendor = 0x1209, Product = kind == "keyboard" ? (ushort)1 : (ushort)2, Version = 1 };
        var name = Encoding.ASCII.GetBytes($"{Evdev.EvdevHub.OwnDevicePrefix} {kind}");
        for (var i = 0; i < Math.Min(name.Length, 79); i++)
            setup.Name[i] = name[i];
        Check(Libc.Ioctl(fd, UI_DEV_SETUP, &setup), "UI_DEV_SETUP");
        Check(Libc.Ioctl(fd, UI_DEV_CREATE, 0), "UI_DEV_CREATE");
        return fd;
    }

    private static void Set(int fd, nuint request, int value) => Check(Libc.Ioctl(fd, request, value), "uinput setup");

    private static void Check(int result, string what)
    {
        if (result < 0)
            throw new InvalidOperationException($"{what} failed (errno {Marshal.GetLastPInvokeError()}).");
    }

    private static void Emit(int fd, ushort type, ushort code, int value)
    {
        var ev = new InputEvent { Type = type, Code = code, Value = value };
        Libc.Write(fd, &ev, InputEventSize);
    }

    private static void Sync(int fd) => Emit(fd, EV_SYN, SYN_REPORT, 0);

    public (int X, int Y) GetCursorPosition() => _cursor() ?? _lastMove;

    public void MoveMouse(int x, int y)
    {
        lock (_gate)
        {
            var d = _desktop();
            var (ax, ay) = (Scale(x - d.X, d.Width), Scale(y - d.Y, d.Height));
            // The kernel drops an axis value the device already has, so the pointer, moved by the user since,
            // stayed where they left it: the very first move to (0, 0) went nowhere (2026-12-05). One step
            // beside it first makes the value new.
            if (ax == _sentX || ay == _sentY)
            {
                Emit(_pointer, EV_ABS, ABS_X, ax == _sentX ? Beside(ax) : ax);
                Emit(_pointer, EV_ABS, ABS_Y, ay == _sentY ? Beside(ay) : ay);
                Sync(_pointer);
            }
            Emit(_pointer, EV_ABS, ABS_X, ax);
            Emit(_pointer, EV_ABS, ABS_Y, ay);
            Sync(_pointer);
            (_sentX, _sentY) = (ax, ay);
            _lastMove = (x, y);
        }
        Thread.Sleep(10); // the compositor moves the pointer on its next frame
    }

    /// <summary>
    /// The axis value for logical pixel <paramref name="at"/> of <paramref name="span"/>: inside that pixel, a little
    /// short of its middle, as KWin reads it back (value * span / (max + 1)). Scaled by span - 1 before, KWin put the
    /// pointer up to 0.9 px right of and below the point, a whole pixel from about two thirds of the way across
    /// (y 878 of 960 landed at 878.9 and KWin said 879; measured on the laptop, 1536x960 logical, 2026-12-05).
    /// Not its very middle: KWin rounds the position it gives back, which at x.5 goes either way.
    /// </summary>
    internal static int Scale(int at, int span) =>
        span <= 0 ? 0 : (int)Math.Clamp(Math.Round((at + InPixel) * (AxisMax + 1) / span), 0, AxisMax);

    /// <summary>Where in its pixel a point is aimed (0 its left or top edge, 1 the next pixel's).</summary>
    internal const double InPixel = 0.4;

    private static int Beside(int value) => value > 0 ? value - 1 : value + 1;

    public void MouseDown(MouseButton button) => Button(button, true);

    public void MouseUp(MouseButton button) => Button(button, false);

    private void Button(MouseButton button, bool down)
    {
        lock (_gate)
        {
            Emit(_pointer, EV_KEY, button switch { MouseButton.Right => BTN_RIGHT, MouseButton.Middle => BTN_MIDDLE, _ => BTN_LEFT }, down ? 1 : 0);
            Sync(_pointer);
        }
    }

    public void Click(MouseButton button, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Button(button, true);
            Thread.Sleep(ClickHoldMs);
            Button(button, false);
            if (i < count - 1) Thread.Sleep(40);
        }
    }

    public void Scroll(int dx, int dy)
    {
        // REL_WHEEL is positive away from the user (up), as Windows' wheel is.
        for (var i = 0; i < Math.Abs(dy); i++)
        {
            lock (_gate)
            {
                Emit(_pointer, EV_REL, REL_WHEEL, -Math.Sign(dy));
                Sync(_pointer);
            }
            Thread.Sleep(15);
        }
        for (var i = 0; i < Math.Abs(dx); i++)
        {
            lock (_gate)
            {
                Emit(_pointer, EV_REL, REL_HWHEEL, Math.Sign(dx));
                Sync(_pointer);
            }
            Thread.Sleep(15);
        }
    }

    private void Key(ushort code, bool down)
    {
        Emit(_keyboard, EV_KEY, code, down ? 1 : 0);
        Sync(_keyboard);
    }

    private void Tap(Keys.Stroke stroke)
    {
        lock (_gate)
        {
            if (stroke.Shift) Key(KEY_LEFTSHIFT, true);
            Key(stroke.Code, true);
            Key(stroke.Code, false);
            if (stroke.Shift) Key(KEY_LEFTSHIFT, false);
        }
        Thread.Sleep(2);
    }

    public void TypeText(string text)
    {
        var layouts = _layouts?.Layouts() ?? [];
        var start = layouts.Count > 0 ? _layouts!.Current() : -1;
        var active = start;
        try
        {
            var count = 0;
            foreach (var ch in text)
            {
                switch (ch)
                {
                    case '\r':
                        continue;
                    case '\n':
                        Tap(new Keys.Stroke(28, false));
                        break;
                    case '\t':
                        Tap(new Keys.Stroke(15, false));
                        break;
                    default:
                        Tap(StrokeFor(ch, layouts, ref active));
                        break;
                }
                if (++count % 16 == 0) Thread.Sleep(10);
            }
        }
        finally
        {
            if (active != start && start >= 0)
                _layouts!.Switch(start);
        }
    }

    /// <summary>The keys for <paramref name="ch"/>: on the layout in use if it has it, else on the first that does, switched to.</summary>
    private Keys.Stroke StrokeFor(char ch, IReadOnlyList<string> layouts, ref int active)
    {
        if (layouts.Count == 0)
            return Keys.TryStroke("us", ch, out var us) ? us : throw Untypable(ch, ["us"]);
        if (active >= 0 && active < layouts.Count && Keys.TryStroke(layouts[active], ch, out var here))
            return here;
        for (var i = 0; i < layouts.Count; i++)
        {
            if (!Keys.TryStroke(layouts[i], ch, out var there))
                continue;
            _layouts!.Switch(i);
            active = i;
            Thread.Sleep(30); // the compositor applies the layout before the next key
            return there;
        }
        throw Untypable(ch, layouts);
    }

    private static ArgumentException Untypable(char ch, IReadOnlyList<string> layouts) => new(
        $"Can't type '{ch}' (U+{(int)ch:X4}): none of the keyboard layouts set up ({string.Join(", ", layouts)}) that Sloperator knows the keys of " +
        $"({string.Join(", ", Keys.KnownLayouts)}) has it. Paste it instead, or add a layout that has it.");

    public void PressKeys(IReadOnlyList<string> keys)
    {
        var codes = ChordKeys(keys);
        lock (_gate)
        {
            foreach (var code in codes) Key(code, true);
            for (var i = codes.Count - 1; i >= 0; i--) Key(codes[i], false);
        }
    }

    public IDisposable HoldKeys(IReadOnlyList<string> keys)
    {
        var codes = ChordKeys(keys);
        lock (_gate)
            foreach (var code in codes) Key(code, true);
        return new Release(this, codes);
    }

    private sealed class Release(UinputInput input, List<ushort> codes) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
                return;
            lock (input._gate)
                for (var i = codes.Count - 1; i >= 0; i--) input.Key(codes[i], false);
        }
    }

    public bool IsKnownKey(string key) => Keys.TryNamed(key, out _, out _) || Keys.TryCharKey(key.Trim(), out _);

    /// <summary>The key codes of a chord, Shift first where a character key needs it on a US layout ("*" is Shift+8).</summary>
    private static List<ushort> ChordKeys(IReadOnlyList<string> keys)
    {
        var codes = new List<ushort>();
        var shift = false;
        foreach (var key in keys)
        {
            var name = key.Trim();
            if (Keys.TryNamed(name, out _, out var code))
                codes.Add(code);
            else if (Keys.TryCharKey(name, out var stroke))
            {
                codes.Add(stroke.Code);
                shift |= stroke.Shift && !char.IsAsciiLetter(name[0]);
            }
            else
                throw new ArgumentException($"Unknown key '{key}'.");
        }
        if (shift && !codes.Contains(KEY_LEFTSHIFT) && !codes.Contains(KEY_RIGHTSHIFT))
            codes.Insert(0, KEY_LEFTSHIFT);
        return codes;
    }

    public void Dispose()
    {
        foreach (var fd in new[] { _keyboard, _pointer })
        {
            Libc.Ioctl(fd, UI_DEV_DESTROY, 0);
            Libc.Close(fd);
        }
    }
}
