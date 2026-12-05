#if LINUX
using System.Diagnostics;
using Sloperator.Core.Platform;
using Sloperator.Platform.Linux;
using Xunit;

namespace Sloperator.Core.Tests;

/// <summary>
/// The Linux backend. The X11 tests need an X server (DISPLAY, Xvfb will do) with an EWMH window
/// manager and xterm, and are skipped without one; scripts/linux-x11-test.sh runs them in a container.
/// </summary>
[Collection(LinuxDesktop.Name)]
public class LinuxPlatformTests
{
    private static bool HasX => Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 }
                                && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is not { Length: > 0 };

    [Fact]
    public void Keys_of_the_us_and_russian_layouts()
    {
        Assert.True(Keys.TryStroke("ru", 'Ж', out var zhe));
        Assert.Equal((ushort)39, zhe.Code); // the ; key
        Assert.True(zhe.Shift);
        Assert.True(Keys.TryStroke("ru", '№', out var number));
        Assert.Equal((ushort)4, number.Code); // Shift+3
        Assert.True(Keys.TryStroke("us", '*', out var star));
        Assert.Equal((ushort)9, star.Code); // Shift+8
        Assert.True(star.Shift);
        Assert.False(Keys.TryStroke("us", 'ж', out _));
        Assert.True(Keys.TryNamed("pagedown", out var keysym, out var code));
        Assert.Equal(("Next", (ushort)109), (keysym, code));
        Assert.True(Keys.TryNamed("F13", out _, out var f13));
        Assert.Equal((ushort)183, f13);
    }

    [Fact]
    public void Tesseract_lines_are_its_words_by_block_paragraph_and_line()
    {
        const string tsv = "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext\n" +
                           "1\t1\t0\t0\t0\t0\t0\t0\t200\t100\t-1\t\n" +
                           "5\t1\t1\t1\t1\t1\t10\t20\t30\t12\t96\tFile\n" +
                           "5\t1\t1\t1\t1\t2\t45\t20\t30\t12\t95\tEdit\n" +
                           "5\t1\t1\t1\t2\t1\t10\t40\t50\t12\t91\tПривет\n";
        var lines = TesseractTextReader.Parse(tsv);
        Assert.Equal(["File Edit", "Привет"], lines.Select(l => l.Text));
        Assert.Equal(new TextWord("Edit", 45, 20, 30, 12), lines[0].Words[1]);
    }

    [Fact]
    public void X11_screen_and_pixels()
    {
        Assert.SkipUnless(HasX && OnPath("xsetroot"), "Needs an X server and xsetroot.");
        var platform = new LinuxPlatform();
        Assert.Equal(LinuxPlatform.Session.X11, platform.Kind);
        var screen = platform.Screen.GetScreens()[0];
        Assert.True(screen.Width > 0 && screen.Height > 0);

        Run("xsetroot", "-solid", "#2040c0");
        Thread.Sleep(200);
        var picture = platform.Screen.Capture(new ScreenRect(screen.X, screen.Y, 8, 8), includeCursor: false);
        Assert.Equal(8, picture.Width);
        // BGRA: blue 0xC0, green 0x40, red 0x20, opaque.
        Assert.Equal(new byte[] { 0xC0, 0x40, 0x20, 0xFF }, picture.Bgra[..4]);
    }

    [Fact]
    public void X11_mouse_moves_where_it_is_told()
    {
        Assert.SkipUnless(HasX, "Needs an X server.");
        var platform = new LinuxPlatform();
        platform.Input.MoveMouse(123, 77);
        Assert.Equal((123, 77), platform.Input.GetCursorPosition());
        Assert.True(platform.Input.IsKnownKey("ctrl"));
        Assert.True(platform.Input.IsKnownKey("*"));
        Assert.False(platform.Input.IsKnownKey("nosuchkey"));
    }

    [Fact]
    public void X11_typing_reaches_a_window_in_any_script_and_the_window_is_listed()
    {
        Assert.SkipUnless(HasX && OnPath("xterm"), "Needs an X server and xterm.");
        var platform = new LinuxPlatform();
        var output = Path.Combine(Path.GetTempPath(), $"bb-typed-{Guid.NewGuid():N}.txt");
        using var xterm = Process.Start(new ProcessStartInfo("xterm")
        {
            ArgumentList = { "-T", "Sloperator typing test", "-geometry", "80x10+50+50", "-e", "sh", "-c", $"cat > '{output}'" },
            Environment = { ["LC_ALL"] = "C.UTF-8" },
        })!;
        try
        {
            ScreenWindow? window = null;
            for (var i = 0; i < 50 && window is null; i++)
            {
                Thread.Sleep(100);
                window = platform.Screen.GetWindows().FirstOrDefault(w => w.Title == "Sloperator typing test");
            }
            Assert.True(window is not null, "The window manager didn't list xterm's window: " +
                                            string.Join(", ", platform.Screen.GetWindows().Select(w => w.Title)));
            Assert.Equal("xterm", window.Value.Program);
            var b = window.Value.Bounds;
            platform.Input.MoveMouse(b.X + b.Width / 2, b.Y + b.Height / 2);
            platform.Input.Click(MouseButton.Left, 1);
            Thread.Sleep(200);
            platform.Input.TypeText("Hello, *world* Привет ёЁ №1\n");
            platform.Input.PressKeys(["ctrl", "d"]);
            for (var i = 0; i < 50 && !xterm.HasExited; i++)
                Thread.Sleep(100);
            Assert.Equal("Hello, *world* Привет ёЁ №1\n", File.ReadAllText(output));
        }
        finally
        {
            if (!xterm.HasExited)
                xterm.Kill();
            File.Delete(output);
        }
    }

    /// <summary>
    /// The uinput pointer's axis value for a logical pixel lands inside that pixel as KWin reads it back
    /// (value * size / (max + 1), the device mapped onto its whole workspace), all the way to the far edge. Scaled by size - 1 instead, a point near the bottom of a 960 px tall workspace came out
    /// 0.9 px lower (y 878 read back as 878.9, and KWin said 879).
    /// </summary>
    [Theory]
    [InlineData(960)]
    [InlineData(1080)]
    [InlineData(1200)]
    [InlineData(1536)]
    [InlineData(2560)]
    [InlineData(3840)]
    public void Uinput_axis_values_land_inside_the_pixel_asked_for(int size)
    {
        for (var at = 0; at < size; at++)
        {
            var back = (double)Sloperator.Platform.Linux.Uinput.UinputInput.Scale(at, size) * size / (Sloperator.Platform.Linux.Uinput.UinputInput.AxisMax + 1);
            Assert.True(Math.Abs(back - (at + Sloperator.Platform.Linux.Uinput.UinputInput.InPixel)) < 0.05, $"{at} of {size} comes back as {back:0.###}");
        }
    }

    /// <summary>
    /// Opt-in (BB_DESKTOP_TESTS=1, under KDE Plasma on Wayland; moves the real pointer, clicks nothing): the
    /// pointer goes where it is told, read back from KWin, over the whole screen and near its bottom edge,
    /// where the message box of a chat sits.
    /// </summary>
    [Fact]
    public void Kde_pointer_lands_on_the_logical_pixel_it_is_sent_to()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable("BB_DESKTOP_TESTS") is null, "Set BB_DESKTOP_TESTS=1 to run (moves the real pointer).");
        var platform = new LinuxPlatform();
        Assert.SkipUnless(platform.Kind == LinuxPlatform.Session.KdeWayland, "KDE Plasma on Wayland only.");
        var screen = platform.Screen.GetScreens()[0];
        var start = platform.Input.GetCursorPosition();
        var misses = new List<string>();
        try
        {
            foreach (var fx in new[] { 0.0, 0.001, 0.26, 0.5, 0.75, 1.0 })
                foreach (var y in new[] { 0, 1, 2, 3, 100, 300, 479, 480, 481, 600, 821, 845, 850, 870, 878, 900, 950, screen.Height - 2, screen.Height - 1 })
                {
                    var x = screen.X + (int)Math.Min(screen.Width - 1, fx * screen.Width);
                    // A corner is KWin's screen edge: it pushes the pointer 1 px back out ((0, 0) read as (1, 1)) and
                    // may start what the corner does (Overview).
                    if ((x == screen.X || x == screen.X + screen.Width - 1) && (y == 0 || y == screen.Height - 1))
                        continue;
                    platform.Input.MoveMouse(x, screen.Y + y);
                    Thread.Sleep(40);
                    var got = platform.Input.GetCursorPosition();
                    if (got != (x, screen.Y + y))
                        misses.Add($"({x}, {screen.Y + y}) -> ({got.X}, {got.Y})");
                }
        }
        finally
        {
            platform.Input.MoveMouse(start.X, start.Y);
        }
        Assert.True(misses.Count == 0, $"{screen.Width}x{screen.Height}: {misses.Count} off: " + string.Join(", ", misses));
    }

    private static void Run(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe);
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit(5000);
    }

    private static bool OnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Any(d => d.Length > 0 && File.Exists(Path.Combine(d, exe)));
}

/// <summary>The tests that use the one X display (its pointer, its windows), one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LinuxDesktop
{
    public const string Name = "Linux desktop";
}
#endif
