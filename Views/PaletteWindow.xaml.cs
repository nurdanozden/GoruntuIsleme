using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GoruntuIsleme.ViewModels;

namespace GoruntuIsleme.Views;

/// <summary>Renk paleti penceresi. Code-behind yalnızca fare konumunu renge, rengi işaretçi konumuna çevirir.</summary>
public partial class PaletteWindow : Window
{
    private static readonly BitmapSource FieldImage = CreateField();

    public PaletteWindow()
    {
        InitializeComponent();
        Field.Source = FieldImage;
        DataContextChanged += (_, _) =>
        {
            if (ViewModel is { } viewModel)
            {
                viewModel.PropertyChanged += OnColorChanged;
            }
        };
        Loaded += (_, _) => PlaceMarks();
    }

    private PaletteViewModel? ViewModel => DataContext as PaletteViewModel;

    private void OnColorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PaletteViewModel.Color))
        {
            PlaceMarks();
        }
    }

    private void PlaceMarks()
    {
        if (ViewModel is not { } vm)
        {
            return;
        }
        Canvas.SetLeft(FieldMark, vm.Hue / 360 * FieldHost.ActualWidth - FieldMark.Width / 2);
        Canvas.SetTop(FieldMark, (1 - vm.Saturation) * FieldHost.ActualHeight - FieldMark.Height / 2);
        Canvas.SetLeft(ToneMark, (1 - vm.Lightness) * ToneHost.ActualWidth - ToneMark.Width / 2);
    }

    private void OnFieldDown(object sender, MouseButtonEventArgs e)
    {
        FieldHost.CaptureMouse();
        PickField(e);
    }

    private void OnFieldMove(object sender, MouseEventArgs e)
    {
        if (FieldHost.IsMouseCaptured) PickField(e);
    }

    private void OnToneDown(object sender, MouseButtonEventArgs e)
    {
        ToneHost.CaptureMouse();
        PickTone(e);
    }

    private void OnToneMove(object sender, MouseEventArgs e)
    {
        if (ToneHost.IsMouseCaptured) PickTone(e);
    }

    private void OnReleased(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

    private void PickField(MouseEventArgs e)
    {
        var p = e.GetPosition(FieldHost);
        ViewModel?.PickHueSaturation(p.X / FieldHost.ActualWidth * 360, 1 - p.Y / FieldHost.ActualHeight);
    }

    private void PickTone(MouseEventArgs e) => ViewModel?.PickLightness(1 - e.GetPosition(ToneHost).X / ToneHost.ActualWidth);

    private void OnUse(object sender, RoutedEventArgs e) => DialogResult = true;

    private static BitmapSource CreateField()
    {
        const int W = 720, H = 256;
        var pixels = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                var c = PaletteViewModel.FromHsl(x * 360.0 / W, 1 - y / (H - 1.0), 0.5);
                int i = (y * W + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (c.B, c.G, c.R, 255);
            }
        }
        var bitmap = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, pixels, W * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
