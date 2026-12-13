using Microsoft.Maui.Controls;

namespace PKHeX.Mobile.Reborn;

public class App : Application
{
    public App()
    {
        Resources = PokemonTheme.CreateResources();
        MainPage = new NavigationPage(new MainPage())
        {
            BarBackgroundColor = PokemonTheme.ScarletDark,
            BarTextColor = PokemonTheme.Cream,
        };
    }
}
