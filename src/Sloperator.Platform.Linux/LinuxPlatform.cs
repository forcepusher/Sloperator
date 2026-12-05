using System.Diagnostics;
using Sloperator.Core.Platform;
using Sloperator.Platform.Linux.Evdev;
using Sloperator.Platform.Linux.Kde;
using Sloperator.Platform.Linux.Uinput;
using Sloperator.Platform.Linux.X11;

namespace Sloperator.Platform.Linux;

/// <summary>
/// Linux: X11 sessions through Xlib and XTest; KDE Plasma's Wayland sessions through KWin (D-Bus)
/// for the screen and windows and the kernel's virtual devices (uinput) for input. The user's own
/// input (the stop key, the lock, whether they are busy) is read from the kernel's devices under
/// both, where Sloperator may read them (the "input" group); under X11 the stop key falls back to a
/// key grab without.
/// </summary>
public sealed class LinuxPlatform : IPlatformServices
{
    /// <summary>Which desktop Sloperator found itself on.</summary>
    public enum Session { X11, KdeWayland, OtherWayland }

    public Session Kind { get; }

    public LinuxPlatform()
    {
        var wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 }
                      || string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase);
        var hasX = Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 };
        KWinScripts? kwin = wayland ? KWinScripts.Shared.Value : null;
        Kind = !wayland ? Session.X11 : kwin is not null ? Session.KdeWayland : Session.OtherWayland;

        IInputController input;
        Func<bool> onSloperator;
        if (Kind == Session.KdeWayland)
        {
            KdeScreen.DesktopFile.Ensure();
            var screen = new KdeScreen(kwin!);
            Screen = screen;
            HostWindow = new KdeHostWindow(screen);
            var layouts = KdeKeyboardLayouts.Available ? new KdeKeyboardLayouts() : null;
            input = new LazyInput(() => new UinputInput(screen.Bounds, () => screen.Query(fresh: true).Cursor, layouts),
                "Sloperator uses the mouse and keyboard under Wayland through /dev/uinput, which it can't open. " + InputGroupHelp);
            onSloperator = () =>
            {
                var desktop = screen.Query();
                return desktop.Cursor is { } c && desktop.Windows.FirstOrDefault(w => w.Bounds.Contains(c.X, c.Y)) is { } top && top.Pid == Environment.ProcessId;
            };
        }
        else if (hasX && TryX11() is var (screen, x11Input))
        {
            // X11, or a Wayland desktop other than KDE's through XWayland: there only X11 programs'
            // windows can be seen and used.
            Screen = screen;
            HostWindow = new X11HostWindow(screen);
            input = x11Input;
            onSloperator = () =>
            {
                var (x, y) = screen.Pointer();
                return screen.OwnWindows().Any(w => w.Bounds.Contains(x, y));
            };
        }
        else
        {
            // No desktop Sloperator can use (a console, an SSH session): it still runs, without the screen tools.
            var none = new UnsupportedPlatform();
            Screen = none;
            HostWindow = NoHostWindow.Instance;
            input = none;
            onSloperator = () => false;
            hasX = false;
        }

        // The click log and the frame are X11 windows (through XWayland under KWin), taken off the
        // screen for each capture, as neither X11 nor KWin can keep a window out of one.
        if (hasX)
        {
            var overlay = new X11InputOverlay(Screen is KdeScreen kde ? kde.Bounds : null);
            InputOverlay = overlay;
            Screen = new OverlayHidingCapture(Screen, overlay);
        }
        Input = new OverlayInputController(input, InputOverlay);
        if (EvdevHub.Available)
        {
            StopKey = new EvdevStopKey();
            UserInput = new EvdevUserInput(onSloperator);
        }
        else
        {
            StopKey = Kind == Session.X11 && hasX ? new X11StopKey() : NoStopKey.Instance;
        }
        if (OnPath("tesseract"))
            Text = new TesseractTextReader();
    }

    /// <summary>The X11 screen and input, or null where the display can't be opened or Xlib isn't installed.</summary>
    private static (X11Screen Screen, X11Input Input)? TryX11()
    {
        try
        {
            return (new X11Screen(), new X11Input());
        }
        catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException)
        {
            return null;
        }
    }

    internal const string InputGroupHelp =
        "To allow it, run once: echo 'KERNEL==\"uinput\", GROUP=\"input\", MODE=\"0660\", OPTIONS+=\"static_node=uinput\"' | " +
        "sudo tee /etc/udev/rules.d/60-sloperator-uinput.rules && sudo usermod -aG input $USER, then restart the PC.";

    public string Name => Kind switch
    {
        Session.KdeWayland => $"Linux, KDE Plasma on Wayland ({System.Runtime.InteropServices.RuntimeInformation.OSDescription})",
        Session.OtherWayland => $"Linux, Wayland without KWin: only X11 programs' windows can be used ({System.Runtime.InteropServices.RuntimeInformation.OSDescription})",
        _ => $"Linux, X11 ({System.Runtime.InteropServices.RuntimeInformation.OSDescription})",
    };

    public IScreenCapture Screen { get; }
    public IInputController Input { get; }
    public IStopKey StopKey { get; } = NoStopKey.Instance;
    public IUserInput UserInput { get; } = NoUserInput.Instance;
    public IHostWindow HostWindow { get; }
    public IInputOverlay InputOverlay { get; } = NoInputOverlay.Instance;

    /// <summary>A screen capture that takes the input overlay off the screen for each picture.</summary>
    private sealed class OverlayHidingCapture(IScreenCapture inner, X11InputOverlay overlay) : IScreenCapture
    {
        public IReadOnlyList<ScreenRect> GetScreens() => inner.GetScreens();

        public RawImage Capture(ScreenRect region, bool includeCursor)
        {
            using (overlay.Hidden())
                return inner.Capture(region, includeCursor);
        }

        public IReadOnlyList<ScreenWindow> GetWindows() => inner.GetWindows();
        public void BringToFront(ScreenWindow window) => inner.BringToFront(window);
    }
    public INotifications? Notifications { get; } = SessionBus.Connection is not null ? new LinuxNotifications() : null;
    public ITextReader? Text { get; }

    public Core.Media.IAudioOutput? CreateAudioOutput() => LinuxAudioOutput.Player is not null ? new LinuxAudioOutput() : null;

    /// <summary>Bash where there is one (every desktop distribution), sh otherwise.</summary>
    public ProcessStartInfo CreateShellStartInfo(string command)
    {
        return new ProcessStartInfo(Shell) { ArgumentList = { "-c", command } };
    }

    /// <summary>The command in a systemd scope of its own, in its chat's slice (see <see cref="ChatScopes"/>).</summary>
    public ProcessStartInfo CreateShellStartInfo(string command, ShellGroup group) => ChatScopes.StartInfo(Shell, command, group);

    public IReadOnlyList<LeftProgram> LeftRunning(ShellGroup group) => ChatScopes.LeftRunning(group);

    public IReadOnlyList<LeftProgram> ChatPrograms(string chat) => ChatScopes.ChatPrograms(chat);

    public void StopPrograms(IReadOnlyList<int> pids) => ChatScopes.Stop(pids);

    private static string Shell => File.Exists("/bin/bash") ? "/bin/bash" : "/bin/sh";

    internal static bool OnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Any(d => d.Length > 0 && File.Exists(Path.Combine(d, exe)));

    /// <summary>An input controller made at its first use, so a desktop where it can't be made still starts, and says why at that use.</summary>
    private sealed class LazyInput(Func<IInputController> make, string why) : IInputController
    {
        private readonly Lazy<IInputController> _inner = new(() =>
        {
            try { return make(); }
            catch (UnauthorizedAccessException ex) { throw new InvalidOperationException(why, ex); }
        });

        private IInputController Inner => _inner.Value;

        public (int X, int Y) GetCursorPosition() => Inner.GetCursorPosition();
        public void MoveMouse(int x, int y) => Inner.MoveMouse(x, y);
        public void MouseDown(MouseButton button) => Inner.MouseDown(button);
        public void MouseUp(MouseButton button) => Inner.MouseUp(button);
        public void Click(MouseButton button, int count) => Inner.Click(button, count);
        public void Scroll(int dx, int dy) => Inner.Scroll(dx, dy);
        public void TypeText(string text) => Inner.TypeText(text);
        public void PressKeys(IReadOnlyList<string> keys) => Inner.PressKeys(keys);
        public IDisposable HoldKeys(IReadOnlyList<string> keys) => Inner.HoldKeys(keys);
        public bool IsKnownKey(string key) => Keys.TryNamed(key, out _, out _) || key.Trim().Length == 1;
    }
}
