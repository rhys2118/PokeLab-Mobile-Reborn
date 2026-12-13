using Microsoft.Maui.Hosting;
using Microsoft.Maui.Foldable;
namespace PKHeX.Mobile.Reborn;
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.UseFoldable();
        return builder.Build();
    }
}
