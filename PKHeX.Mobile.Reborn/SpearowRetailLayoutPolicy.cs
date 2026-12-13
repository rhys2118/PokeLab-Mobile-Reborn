namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Pure geometry/posture decision for the original Brilliant Diamond UI.
/// Physical spanning orientation wins over width: a tabletop hinge must never
/// be mistaken for a book split solely because the window is landscape.
/// </summary>
public static class SpearowRetailLayoutPolicy
{
    // Keep the original BD interface on the same phone/book/flex/side
    // posture policy as Luminescent. Hinge angle and orientation are necessary
    // because WindowManager often omits spanning regions on the Fold6.
    public static string GetLayout(double width, double height,
        double? hingeAngle, bool hasSpanningRegion, string preference)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) ||
            width <= 0 || height <= 0) return "phone";
        bool halfOpen = hingeAngle is >= 25 and <= 150;
        bool validRegion = (halfOpen || hingeAngle is null) && hasSpanningRegion;
        bool landscape = width >= height;
        return preference switch
        {
            "Single column" => "phone",
            "Side by side" => width >= 580 ? "side" : "phone",
            "Book (left/right)" => width >= 580 ? "book" : "phone",
            "Flex (top/bottom)" => height >= 400 ? "flex" : "phone",
            _ => (halfOpen || validRegion)
                ? (landscape ? "flex" : width >= 600 ? "book" : "phone")
                : landscape && width >= 620 ? "side" : "phone",
        };
    }

    /// <summary>
    /// Prefer a reported physical hinge orientation over aspect-ratio guesses.
    /// The legacy bool overload is retained for existing synthetic tests and
    /// callers that only know whether the window is spanning.
    /// </summary>
    public static string GetLayout(double width, double height,
        double? hingeAngle, string? spanMode, string preference)
    {
        string fallback = GetLayout(width, height, hingeAngle,
            spanMode is "Tall" or "Wide", preference);
        if (preference != "Automatic" ||
            !double.IsFinite(width) || !double.IsFinite(height) ||
            width <= 0 || height <= 0)
            return fallback;
        bool halfOpen = hingeAngle is >= 25 and <= 150;
        bool plausibleSpan = (halfOpen || hingeAngle is null) &&
            spanMode is "Tall" or "Wide";
        if (!plausibleSpan)
            return fallback;
        return spanMode switch
        {
            "Tall" => width >= 580 ? "book" : "phone",
            "Wide" => height >= 400 ? "flex" : "phone",
            _ => fallback,
        };
    }

    public static int StorageColumns(double width) => width switch
    {
        >= 940 => 5,
        >= 710 => 4,
        >= 510 => 3,
        >= 315 => 2,
        _ => 1,
    };

    public static bool UseSideBySide(double width, double height, string? spanMode)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) ||
            width <= 0 || height <= 0)
            return false;
        if (spanMode == "Wide") return false; // horizontal hinge: tabletop
        if (spanMode == "Tall") return true;  // vertical hinge: book
        return width >= 680 && width >= height * 1.08; // flat landscape
    }
}
