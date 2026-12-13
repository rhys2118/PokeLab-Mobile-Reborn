using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace PKHeX.Mobile.Reborn;

/// <summary>A small Poké Ball drawn locally, with no downloaded or bundled image.</summary>
public sealed class PokeBallIcon : GraphicsView
{
    public PokeBallIcon(double size = 54)
    {
        Drawable = new BallArt();
        HeightRequest = size;
        WidthRequest = size;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
    }

    private sealed class BallArt : IDrawable
    {
        public void Draw(ICanvas canvas, RectF rect)
        {
            float diameter = MathF.Min(rect.Width, rect.Height) - 6;
            float radius = diameter / 2;
            float cx = rect.Center.X;
            float cy = rect.Center.Y;
            float x = cx - radius;
            float y = cy - radius;

            canvas.FillColor = PokemonTheme.Scarlet;
            canvas.FillEllipse(x, y, diameter, diameter);

            const float k = 0.55228475f;
            var whiteHalf = new PathF();
            whiteHalf.MoveTo(cx - radius, cy);
            whiteHalf.CurveTo(cx - radius, cy + radius * k,
                cx - radius * k, cy + radius, cx, cy + radius);
            whiteHalf.CurveTo(cx + radius * k, cy + radius,
                cx + radius, cy + radius * k, cx + radius, cy);
            whiteHalf.Close();
            canvas.FillColor = PokemonTheme.Cream;
            canvas.FillPath(whiteHalf);

            canvas.StrokeColor = PokemonTheme.Background;
            canvas.StrokeSize = 4;
            canvas.DrawLine(cx - radius, cy, cx + radius, cy);
            canvas.DrawEllipse(x, y, diameter, diameter);
            canvas.FillColor = PokemonTheme.Background;
            canvas.FillEllipse(cx - radius * .28f, cy - radius * .28f, radius * .56f, radius * .56f);
            canvas.FillColor = PokemonTheme.Cream;
            canvas.FillEllipse(cx - radius * .15f, cy - radius * .15f, radius * .30f, radius * .30f);
        }
    }
}
