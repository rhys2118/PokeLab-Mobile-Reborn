using Microsoft.Maui.ApplicationModel;

namespace PKHeX.Mobile.Reborn;

/// <summary>Writes only to a user-created Android document, then reads it back byte-for-byte.</summary>
public static class AndroidSaveExporter
{
    public static async Task<bool> SaveCopyAsync(byte[] validatedBytes, string suggestedName,
        string mimeType = "application/octet-stream")
    {
        // When FilePicker has just closed, Platform.CurrentActivity may
        // temporarily reference its picker Activity rather than PokéLab's
        // MainActivity. Use our still-live, most-recently-resumed instance.
        var activity = MainActivity.GetActiveInstance()
            ?? throw new InvalidOperationException(
                "PokéLab's Android activity is not ready. Return to the app and try the export again.");

        var uri = await MainThread.InvokeOnMainThreadAsync(
            () => activity.ChooseNewSaveDocumentAsync(suggestedName, mimeType));
        if (uri is null)
            return false; // User cancelled.

        var resolver = activity.ContentResolver
            ?? throw new InvalidOperationException("Android document storage is unavailable.");
        using (var output = resolver.OpenOutputStream(uri, "w")
            ?? throw new IOException("Could not open the new document for writing."))
        {
            await output.WriteAsync(validatedBytes.AsMemory());
            await output.FlushAsync();
        }

        // A successful write alone is not enough. Read back and compare every byte.
        using var input = resolver.OpenInputStream(uri)
            ?? throw new IOException("The new document was created but could not be reopened for verification.");
        using var copy = new MemoryStream();
        await input.CopyToAsync(copy);
        if (!copy.ToArray().AsSpan().SequenceEqual(validatedBytes))
            throw new IOException("The exported document did not match the validated bytes. Do not use this file in-game.");
        return true;
    }
}
