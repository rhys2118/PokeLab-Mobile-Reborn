namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Android-neutral touch-motion classifier used by the PC grid. Observe events
/// without consuming them so MAUI scrolling, taps and drag/drop still receive
/// the exact original touch sequence.
/// </summary>
public sealed class PokemonTouchMotion
{
    private float startX;
    private float startY;
    private long beganAt;
    private bool canSwipe;
    public bool Pressed { get; private set; }
    public bool MovedBeyondHold { get; private set; }

    public void Begin(float rawX, float rawY, long elapsedRealtimeMs, bool startedInsideBox)
    {
        startX = rawX;
        startY = rawY;
        beganAt = elapsedRealtimeMs;
        canSwipe = startedInsideBox;
        Pressed = true;
        MovedBeyondHold = false;
    }

    /// <summary>Returns true once the movement cancels a stationary hold.</summary>
    public bool Move(float rawX, float rawY, float density)
    {
        if (!Pressed) return false;
        float dx = rawX - startX;
        float dy = rawY - startY;
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        if (distance >= 14 * MathF.Max(1, density))
            MovedBeyondHold = true;
        return MovedBeyondHold;
    }

    // Android DragStarting occurs when the OS detects a long-click, before
    // any pointer motion. Never cancel an eligible drag just because the
    // finger is still stationary: the same gesture cannot restart later.
    // The native UI provides an explicit ⋯ menu for actions instead.

    /// <summary>
    /// Swipe left means next PC box (+1), swipe right previous (-1).
    /// Vertical scroll, small motions, long drags and any drag/hold popup
    /// are not box navigation gestures.
    /// </summary>
    public int Finish(float rawX, float rawY, long elapsedRealtimeMs, float density,
        bool nativeDragActive, bool menuOpened)
    {
        if (!Pressed) return 0;
        float dx = rawX - startX;
        float dy = rawY - startY;
        long duration = elapsedRealtimeMs - beganAt;
        bool allow = canSwipe && !nativeDragActive && !menuOpened;
        Reset();
        return allow ? ClassifySwipe(dx, dy, duration, density) : 0;
    }

    public static int ClassifySwipe(float deltaX, float deltaY, long elapsedMs, float density)
    {
        float pxPerDp = MathF.Max(1, density);
        if (elapsedMs < 40 || elapsedMs > 1200 ||
            MathF.Abs(deltaX) < 75 * pxPerDp ||
            MathF.Abs(deltaX) < 1.5f * MathF.Abs(deltaY))
            return 0;
        return deltaX < 0 ? 1 : -1;
    }

    public void Reset()
    {
        Pressed = false;
        MovedBeyondHold = false;
        canSwipe = false;
    }
}


// Pidgeot #018: isolated, testable policy for the glass PC-box drag edges.
// No touch events are consumed here, and no Pokémon/save data is modified.
public static class BoxEdgeNavigationPolicy
{
    public static bool CanSwitch(int currentBox, int boxCount, int direction,
        TimeSpan dragElapsed, TimeSpan sincePreviousSwitch)
    {
        if (boxCount <= 0 || currentBox < 0 || currentBox >= boxCount ||
            direction is not (-1 or 1))
            return false;

        int next = currentBox + direction;
        return next >= 0 && next < boxCount &&
            dragElapsed >= TimeSpan.FromMilliseconds(550) &&
            sincePreviousSwitch >= TimeSpan.FromMilliseconds(900);
    }
}
