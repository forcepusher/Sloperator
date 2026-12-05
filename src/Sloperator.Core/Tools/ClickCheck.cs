using Sloperator.Core.Platform;

namespace Sloperator.Core.Tools;

/// <summary>
/// Notices a click that changed nothing on screen, which almost always means it missed its target
/// (a menu a few pixels lower, a tab next to the spot). Without this the result reads like a
/// success, and the model clicks the same spot again and again. The screen is compared before and
/// after the click (without the mouse cursor); a change near the click, one the size of a digit a little
/// further, or a big one anywhere (a dialog opening), counts as a reaction. Small changes elsewhere (a clock,
/// a blinking caret, the hover highlight under the old mouse position) don't.
/// </summary>
internal sealed class ClickCheck
{
    /// <summary>Radius around the click, in screen pixels, where any change counts as a reaction.</summary>
    private const int NearRadius = 60;

    /// <summary>Changed pixels near the click that count as a reaction (a checkbox tick, a caret).</summary>
    private const int NearPixels = 6;

    /// <summary>
    /// The ring past <see cref="NearRadius"/> where a change the size of a digit counts: a page's counter over the
    /// button clicked went from 0 to 1 some 70 px from the click, far under a big change's share, and each click
    /// was told it missed (Haiku 5.5, 2026-11-09).
    /// </summary>
    private const int MidRadius = 150;

    /// <summary>Changed pixels in that ring that count as a reaction: a large digit is hundreds, a caret's blink about 20.</summary>
    private const int MidPixels = 40;

    /// <summary>Changed share of the screen elsewhere that counts as a reaction (about 55x50 px on 2560x1080).</summary>
    private const double FarShare = 0.001;

    /// <summary>A pixel counts as changed when a colour channel moves by more than this.</summary>
    private const int Threshold = 24;

    /// <summary>When nothing has changed yet, how long to keep looking for a slow reaction.</summary>
    private static readonly TimeSpan[] Rechecks = [TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(700)];

    /// <summary>How a click's result starts telling the model it probably missed; the agent looks for it too.</summary>
    internal const string MissedNote = "Nothing on screen changed after this click";

    /// <summary>Off only to measure what the check adds (ClickAccuracyTests).</summary>
    internal static bool Enabled { get; set; } = true;

    private readonly ScreenRect _screen;
    private readonly RawImage _before;
    private readonly (int X, int Y) _oldCursor;

    private ClickCheck(ScreenRect screen, RawImage before, (int X, int Y) oldCursor)
    {
        _screen = screen;
        _before = before;
        _oldCursor = oldCursor;
    }

    /// <summary>Remembers the screen the click is about to happen on.</summary>
    public static ClickCheck Start(ToolContext ctx)
    {
        var screen = ctx.GetScreenSpace().Screen;
        return new(screen, ctx.Platform.Screen.Capture(screen, includeCursor: false), ctx.Platform.Input.GetCursorPosition());
    }

    /// <summary>
    /// After the click (and the usual pause for the UI to react): whether nothing changed,
    /// rechecking a couple of times for slow reactions.
    /// </summary>
    public async Task<bool> MissedAsync(ToolContext ctx, CancellationToken ct)
    {
        var click = ctx.Platform.Input.GetCursorPosition();
        if (!_screen.Contains(click.X, click.Y))
            return false;
        if (Reacted(ctx.Platform.Screen.Capture(_screen, includeCursor: false), click))
            return false;
        foreach (var delay in Rechecks)
        {
            await Task.Delay(delay, ct).ConfigureAwait(false);
            if (Reacted(ctx.Platform.Screen.Capture(_screen, includeCursor: false), click))
                return false;
        }
        return true;
    }

    private bool Reacted(RawImage after, (int X, int Y) click)
    {
        if (after.Width != _before.Width || after.Height != _before.Height)
            return true;
        var (cx, cy) = (click.X - _screen.X, click.Y - _screen.Y);
        var (ox, oy) = (_oldCursor.X - _screen.X, _oldCursor.Y - _screen.Y);
        const int r2 = NearRadius * NearRadius, m2 = MidRadius * MidRadius;
        var hover2 = 2 * r2; // the old hover highlight can be a bit bigger than the click's surroundings
        var farLimit = (long)(after.Width * (long)after.Height * FarShare);
        long near = 0, mid = 0, far = 0;
        var a = _before.Bgra;
        var b = after.Bgra;
        for (var y = 0; y < after.Height; y++)
        {
            var row = y * after.Stride;
            var dyc = (y - cy) * (y - cy);
            var dyo = (y - oy) * (y - oy);
            for (var x = 0; x < after.Width; x++)
            {
                var i = row + x * 4;
                if (!Changed(a, b, i))
                    continue;
                var dc = (x - cx) * (x - cx) + dyc;
                if (dc <= r2)
                {
                    if (++near >= NearPixels) return true;
                }
                else if ((x - ox) * (x - ox) + dyo > hover2 && ((dc <= m2 && ++mid >= MidPixels) || ++far >= farLimit))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether two pictures of a screen differ by more than a sliver: what counts as a big change
    /// for a click (a reply in a chat, a window opening), while a clock or a blinking caret doesn't.
    /// </summary>
    internal static bool Differ(RawImage before, RawImage after)
    {
        if (after.Width != before.Width || after.Height != before.Height)
            return true;
        var limit = (long)(after.Width * (long)after.Height * FarShare);
        long changed = 0;
        for (var i = 0; i < after.Bgra.Length; i += 4)
            if (Changed(before.Bgra, after.Bgra, i) && ++changed >= limit)
                return true;
        return false;
    }

    /// <summary>
    /// Whether the square of <paramref name="radius"/> around <paramref name="point"/> (screen
    /// pixels) shows something else <paramref name="now"/> than in <paramref name="look"/>: a window
    /// moved over it, a page scrolled. A blinking caret or a hover highlight is too small to count,
    /// and the mouse pointer the look shows is left out (<paramref name="now"/> has none).
    /// </summary>
    internal static bool ChangedAround(ScreenLook look, RawImage now, (int X, int Y) point, int radius)
    {
        var before = look.Frame;
        if (now.Width != before.Width || now.Height != before.Height)
            return true;
        var (px, py) = (point.X - look.Screen.X, point.Y - look.Screen.Y);
        var (cx, cy) = (look.Cursor.X - look.Screen.X, look.Cursor.Y - look.Screen.Y);
        int left = Math.Max(0, px - radius), right = Math.Min(now.Width, px + radius);
        int top = Math.Max(0, py - radius), bottom = Math.Min(now.Height, py + radius);
        if (right <= left || bottom <= top)
            return false;
        var limit = Math.Max(1, (right - left) * (bottom - top) / 100);
        var changed = 0;
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                // The pointer reaches right and down from its tip, up to 48 px at 150 %.
                if (x >= cx - 16 && x < cx + 64 && y >= cy - 16 && y < cy + 64)
                    continue;
                if (Changed(before.Bgra, now.Bgra, y * now.Stride + x * 4) && ++changed >= limit)
                    return true;
            }
        return false;
    }

    /// <summary>Pixels that differ between two pictures of a screen, counted up to <paramref name="enough"/>; a new size counts as enough.</summary>
    internal static long CountChanged(RawImage before, RawImage after, long enough)
    {
        if (after.Width != before.Width || after.Height != before.Height)
            return enough;
        long changed = 0;
        for (var y = 0; y < after.Height; y++)
        {
            var row = y * after.Stride;
            for (var x = 0; x < after.Width; x++)
                if (Changed(before.Bgra, after.Bgra, row + x * 4) && ++changed >= enough)
                    return changed;
        }
        return changed;
    }

    private static bool Changed(byte[] a, byte[] b, int i) =>
        Math.Abs(a[i] - b[i]) > Threshold || Math.Abs(a[i + 1] - b[i + 1]) > Threshold || Math.Abs(a[i + 2] - b[i + 2]) > Threshold;
}

/// <summary>
/// Notices typing that changed nothing on screen: no text box had the focus, so the keys went nowhere, and
/// "Typed 82 characters" read as if the text were there. Kilo's free Nemotron clicked 8 px under a chat's message
/// box, which only brought its window to the front, typed, pressed Enter and said it was done (2026-12-05). The
/// screen is compared before and after: typed text that shows anywhere, a few pixels of it, counts.
/// </summary>
internal sealed class TypeCheck
{
    /// <summary>Changed pixels that count as the text showing: a full stop in small type is a handful.</summary>
    private const int Pixels = 3;

    /// <summary>When nothing has changed yet, how long to keep looking for a slow window (a remote desktop).</summary>
    private static readonly TimeSpan[] Rechecks = [TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(700)];

    /// <summary>How a typing result starts telling the model nothing showed; the agent looks for it too.</summary>
    internal const string NothingNote = "Nothing on screen changed after typing";

    /// <summary>The whole note added to the result.</summary>
    internal const string Note = NothingNote + ", so the text probably went nowhere: no text box had the focus. Don't take it as typed. " +
                                 "Zoom in on the box, click inside it (aim at its middle), check that it took the focus, and type again. " +
                                 "Ignore this only if what you typed into never shows typing (a password prompt in a terminal).";

    private readonly ScreenRect _screen;
    private readonly RawImage _before;

    private TypeCheck(ScreenRect screen, RawImage before)
    {
        _screen = screen;
        _before = before;
    }

    /// <summary>
    /// Remembers the screen before typing <paramref name="text"/>; null when the check is off or the text has nothing
    /// to show (spaces and line breaks alone: a caret moved in its off phase shows nothing either).
    /// </summary>
    public static TypeCheck? Start(ToolContext ctx, string text)
    {
        if (!ClickCheck.Enabled || !ctx.Settings.ScreenshotAfterActions || string.IsNullOrWhiteSpace(text))
            return null;
        var screen = ctx.GetScreenSpace().Screen;
        return new(screen, ctx.Platform.Screen.Capture(screen, includeCursor: false));
    }

    /// <summary>After typing (and the usual pause for the UI): whether nothing changed, rechecking for a slow reaction.</summary>
    public async Task<bool> NothingShowedAsync(ToolContext ctx, CancellationToken ct)
    {
        if (Showed(ctx.Platform.Screen.Capture(_screen, includeCursor: false)))
            return false;
        foreach (var delay in Rechecks)
        {
            await Task.Delay(delay, ct).ConfigureAwait(false);
            if (Showed(ctx.Platform.Screen.Capture(_screen, includeCursor: false)))
                return false;
        }
        return true;
    }

    internal bool Showed(RawImage after) => ClickCheck.CountChanged(_before, after, Pixels) >= Pixels;
}
