using System.Windows.Media;
using GoruntuIsleme.Models;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels;

/// <summary>Durum çubuğunda imlecin altındaki pikselin koordinatı ve RGB değeri.</summary>
public sealed class PixelInspectorViewModel : ViewModelBase
{
    private const string EmptyValue = "—";

    private string _positionText = EmptyValue;
    private string _colorText = EmptyValue;
    private Brush _swatch = Brushes.Transparent;

    public string PositionText
    {
        get => _positionText;
        private set => SetProperty(ref _positionText, value);
    }

    public string ColorText
    {
        get => _colorText;
        private set => SetProperty(ref _colorText, value);
    }

    /// <summary>Pikselin rengini gösteren küçük kare.</summary>
    public Brush Swatch
    {
        get => _swatch;
        private set => SetProperty(ref _swatch, value);
    }

    public void Show(ImageData image, int x, int y)
    {
        int i = (y * image.Width + x) * ImageData.BytesPerPixel;
        byte b = image.Pixels[i];
        byte g = image.Pixels[i + 1];
        byte r = image.Pixels[i + 2];

        PositionText = $"{x}, {y}";
        ColorText = $"{r}, {g}, {b}";

        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        Swatch = brush;
    }

    public void Clear()
    {
        PositionText = EmptyValue;
        ColorText = EmptyValue;
        Swatch = Brushes.Transparent;
    }
}
