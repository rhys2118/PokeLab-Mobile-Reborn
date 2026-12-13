using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Foldable;
using Microsoft.Maui.Foldable;
using System.ComponentModel;
using Microsoft.Maui.Dispatching;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Use the same Fold6 posture and manual layout preferences as the main editor.
/// TwoPaneView handles real WindowManager hinge geometry; these thresholds
/// provide a fallback when Samsung exposes an angle but no spanning bounds.
/// The panes never change parents during rotation or half-fold transitions.
/// </summary>
// The physical posture requested by the hinge sensor and user preferences.
// Do not equate this with TwoPaneView.Mode: Android can leave the latter
// in Tall/Wide when the Fold6 is fully open at 180 degrees.
internal enum MysteryGiftLayoutMode { Flat, Book, Flex, Single }

internal sealed class MysteryGiftFoldCoordinator(
    TwoPaneView panes,
    VisualElement page,
    Action<string>? report = null,
    Action<MysteryGiftLayoutMode>? layoutChanged = null)
{
    private bool listening;
    private double? angle;
    private IDispatcherTimer? pollTimer;
    private bool polling;
    private string? foldRegion;
    private string? lastStatus;
    private MysteryGiftLayoutMode? lastLayout;
    // Build 12.4.2: hinge angle refresh + explicit diagnostic and posture.


    public void Start()
    {
        if (listening)
            return;
        listening = true;
        page.SizeChanged += OnSizeChanged;
        try
        {
            DualScreenInfo.Current.HingeAngleChanged += OnAngleChanged;
            DualScreenInfo.Current.PropertyChanged += OnFoldInfoChanged;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mystery Gift fold sensor unavailable: {ex.Message}");
        }
        RefreshFoldRegion();
        Adjust();
        _ = RefreshAngleAsync();
        // Some Samsung builds do not raise angle events consistently while
        // a page is open. Refresh conservatively and stop on navigation.
        pollTimer = page.Dispatcher.CreateTimer();
        pollTimer.Interval = TimeSpan.FromSeconds(2);
        pollTimer.Tick += OnPollTick;
        pollTimer.Start();
    }

    public void Stop()
    {
        if (!listening)
            return;
        listening = false;
        page.SizeChanged -= OnSizeChanged;
        if (pollTimer is not null)
        {
            pollTimer.Stop();
            pollTimer.Tick -= OnPollTick;
            pollTimer = null;
        }
        try
        {
            DualScreenInfo.Current.HingeAngleChanged -= OnAngleChanged;
            DualScreenInfo.Current.PropertyChanged -= OnFoldInfoChanged;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mystery Gift fold observer removal: {ex.Message}");
        }
    }

    private void OnSizeChanged(object? sender, EventArgs e) => Adjust();

    private void OnFoldInfoChanged(object? sender, PropertyChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() => { RefreshFoldRegion(); Adjust(); });

    private void OnPollTick(object? sender, EventArgs e)
    {
        if (!listening || polling)
            return;
        RefreshFoldRegion();
        Adjust();
        _ = RefreshAngleAsync();
    }

    private void RefreshFoldRegion()
    {
        string? next = null;
        try
        {
            var info = DualScreenInfo.Current;
            if (info.SpanningBounds.Length >= 2)
            {
                string mode = info.SpanMode.ToString();
                if (mode is "Tall" or "Wide") next = mode;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mystery Gift fold region: {ex.Message}");
        }
        foldRegion = next;
    }

    private void OnAngleChanged(object? sender, HingeAngleChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() => SetAngle(e.HingeAngleInDegrees));

    private void SetAngle(double reading)
    {
        if (!listening)
            return;
        double? next = reading > 0 && reading <= 220 && !double.IsNaN(reading)
            ? reading : null;
        if (next == angle)
            return;
        angle = next;
        Adjust();
    }

    private async Task RefreshAngleAsync()
    {
        if (polling) return;
        polling = true;
        try
        {
            double reading = await DualScreenInfo.Current.GetHingeAngleAsync();
            MainThread.BeginInvokeOnMainThread(() => SetAngle(reading));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mystery Gift hinge angle unavailable: {ex.Message}");
        }
        finally { polling = false; }
    }

    private void Adjust()
    {
        if (!listening)
            return;
        string preference = PokelabPreferences.FoldableLayout;
        bool landscape = page.Width > 0 && page.Height > 0 && page.Width >= page.Height;
        bool halfOpen = angle is >= 25 and <= 150;
        bool regionHint = foldRegion is not null && angle is null;
        bool folded = halfOpen || regionHint;
        // Use the same physical posture policy as the Fold6 dashboard.
        // With no hinge reading, do not assume that a wide flat tablet is folded.
        bool forceWide = preference is "Side by side" or "Book (left/right)" ||
                         (preference == "Automatic" && folded && !landscape);
        bool forceTall = preference == "Flex (top/bottom)" ||
                         (preference == "Automatic" && folded && landscape);
        bool forceSingle = preference == "Single column";
        if (forceTall)
        {
            panes.MinWideModeWidth = 1000000;
            panes.MinTallModeHeight = 0;
        }
        else if (forceWide)
        {
            panes.MinWideModeWidth = 0;
            panes.MinTallModeHeight = 1000000;
        }
        else if (forceSingle)
        {
            panes.MinWideModeWidth = 1000000;
            panes.MinTallModeHeight = 1000000;
        }
        else
        {
            // Build 12.4.3: flat/unfolded = full-width single-pane gallery;
            // tapping a gift opens the existing detailed preview page.
            panes.MinWideModeWidth = 1000000;
            panes.MinTallModeHeight = 1000000;
        }

        // Decouple the gallery's physical layout from TwoPaneView's cached Mode.
        // A fully flat Fold6 can continue to report Tall due to spanning bounds.
        MysteryGiftLayoutMode layout = forceSingle ? MysteryGiftLayoutMode.Single :
            forceTall ? MysteryGiftLayoutMode.Flex :
            forceWide ? MysteryGiftLayoutMode.Book : MysteryGiftLayoutMode.Flat;
        if (lastLayout != layout)
        {
            lastLayout = layout;
            layoutChanged?.Invoke(layout);
        }

        string posture = forceTall ? "Flex · top/bottom" :
            forceWide && folded ? "Book · left/right" :
            forceWide ? "Side by side (manual)" :
            forceSingle ? "Single column" : "Flat / automatic";
        string reading = angle is double a ? $"{a:0}°" : "sensor unavailable";
        string region = foldRegion is null ? "" : $" · region {foldRegion}";
        string status = $"Mystery Gift layout: {posture} · hinge {reading}{region} · {preference}";
        if (status != lastStatus)
        {
            lastStatus = status;
            report?.Invoke(status);
        }
    }
}
