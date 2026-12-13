using Android.App;
using Android.Content;
using Android.Content.PM;
using AndroidUri = Android.Net.Uri;
using Microsoft.Maui;

namespace PKHeX.Mobile.Reborn;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    ConfigurationChanges =
        ConfigChanges.ScreenSize |
        ConfigChanges.Orientation |
        ConfigChanges.UiMode |
        ConfigChanges.ScreenLayout |
        ConfigChanges.SmallestScreenSize |
        ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    private const int SaveDocumentRequest = 7007;
    private TaskCompletionSource<AndroidUri?>? pendingDocument;

    // One weak page observer sees raw touch events before nested MAUI
    // ScrollViews and Pokémon cards consume them. It never intercepts input.
    private static WeakReference<MainPage>? touchObserver;

    internal static void ObserveBrowserTouches(MainPage? page) =>
        touchObserver = page is null ? null : new WeakReference<MainPage>(page);

    // The two save backends use separate pages but the same Android gesture
    // delivery. Keep both weak references so neither page retains an Activity
    // or leaks across a Fold6 rotation/navigation transition.
    private static WeakReference<SpearowVanillaPage>? retailTouchObserver;

    internal static void ObserveRetailTouches(SpearowVanillaPage? page) =>
        retailTouchObserver = page is null
            ? null : new WeakReference<SpearowVanillaPage>(page);

    public override bool DispatchTouchEvent(Android.Views.MotionEvent? touch)
    {
        if (touch is not null)
        {
            if (retailTouchObserver is not null &&
                retailTouchObserver.TryGetTarget(out var retail))
            {
                try { retail.ObserveAndroidTouch(touch); }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("Fearow retail touch observer: " + ex.Message);
                }
            }
            else if (touchObserver is not null &&
                     touchObserver.TryGetTarget(out var page))
            {
                try { page.ObserveAndroidTouch(touch); }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("Pidgeotto touch observer: " + ex.Message);
                }
            }
        }
        // Never consume the original event. MAUI owns scrolling, taps, and
        // drag/drop even while our non-modal action palette is visible.
        return base.DispatchTouchEvent(touch);
    }

    // Android's document picker temporarily replaces the foreground Activity.
    // MAUI's Platform.CurrentActivity can therefore point at a picker Activity
    // (or briefly be null) immediately after picking Backup.bin. Keep only a
    // weak reference to OUR most recently resumed, still-live MainActivity.
    private static WeakReference<MainActivity>? lastResumedActivity;

    internal static MainActivity? GetActiveInstance()
    {
        if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is MainActivity current &&
            !current.IsFinishing && !current.IsDestroyed)
            return current;
        return lastResumedActivity is not null &&
               lastResumedActivity.TryGetTarget(out var resumed) &&
               !resumed.IsFinishing && !resumed.IsDestroyed ? resumed : null;
    }

    protected override void OnResume()
    {
        base.OnResume();
        lastResumedActivity = new WeakReference<MainActivity>(this);
    }

    protected override void OnDestroy()
    {
        if (lastResumedActivity is not null &&
            lastResumedActivity.TryGetTarget(out var instance) &&
            ReferenceEquals(instance, this))
            lastResumedActivity = null;
        base.OnDestroy();
    }

    internal Task<AndroidUri?> ChooseNewSaveDocumentAsync(string suggestedName,
        string mimeType = "application/octet-stream")
    {
        if (pendingDocument is not null)
            throw new InvalidOperationException("A save-file picker is already open.");

        var completion = new TaskCompletionSource<AndroidUri?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingDocument = completion;
        try
        {
            // Android's Storage Access Framework creates a NEW document selected by the user.
            // Never ask for write access to the original SaveData.bin URI.
            var intent = new Intent(Intent.ActionCreateDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType(mimeType);
            intent.PutExtra(Intent.ExtraTitle, suggestedName);
            StartActivityForResult(intent, SaveDocumentRequest);
        }
        catch (Exception ex)
        {
            pendingDocument = null;
            completion.TrySetException(ex);
        }
        return completion.Task;
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != SaveDocumentRequest)
            return;
        var completion = pendingDocument;
        pendingDocument = null;
        completion?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
    }
}
