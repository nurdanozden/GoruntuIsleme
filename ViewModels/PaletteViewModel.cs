using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;
using GoruntuIsleme.ViewModels.Tools;

namespace GoruntuIsleme.ViewModels;

/// <summary>
/// Renk paleti: ton × doygunluk alanı ve seçilen rengin beyazdan siyaha açıklık şeridi (HSL). R, G, B değerleri elle de
/// yazılabilir; beğenilen renkler dosyaya kaydedilir ve sonraki açılışta geri gelir.
/// </summary>
public sealed class PaletteViewModel : ViewModelBase
{
    private const int MaxSaved = 40;

    private static readonly string SavePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoruntuIsleme", "palet.txt");

    private double _hue;        // 0–360
    private double _saturation; // 0–1
    private double _lightness;  // 0–1
    private Rgb _color;

    public PaletteViewModel(Rgb initial, bool isPicker)
    {
        IsPicker = isPicker;
        SetColor(initial);
        SaveCommand = new RelayCommand(Save, () => Saved.All(s => s.Color != _color));
        foreach (var color in ReadSaved())
        {
            Saved.Add(CreateSwatch(color));
        }
    }

    /// <summary>true: bir araç için renk seçiliyor ("Bu Rengi Kullan" butonu görünür).</summary>
    public bool IsPicker { get; }

    public ICommand SaveCommand { get; }

    public ObservableCollection<SavedColorViewModel> Saved { get; } = [];

    public Rgb Color => _color;
    public Brush Brush => ColorParameterViewModel.ToBrush(_color);

    /// <summary>Açıklık şeridinin ortasındaki saf renk.</summary>
    public Color PureColor => ToMedia(FromHsl(_hue, _saturation, 0.5));

    public double Hue => _hue;
    public double Saturation => _saturation;
    public double Lightness => _lightness;

    public string HexText => $"#{_color.R:X2}{_color.G:X2}{_color.B:X2}";

    public int R { get => _color.R; set => SetColor(_color with { R = Clamp(value) }); }
    public int G { get => _color.G; set => SetColor(_color with { G = Clamp(value) }); }
    public int B { get => _color.B; set => SetColor(_color with { B = Clamp(value) }); }

    /// <summary>Renk alanından seçim. Açıklık uçlardaysa (siyah / beyaz) seçilen renk görünsün diye ortaya alınır.</summary>
    public void PickHueSaturation(double hue, double saturation)
    {
        _hue = Math.Clamp(hue, 0, 360);
        _saturation = Math.Clamp(saturation, 0, 1);
        if (_lightness is < 0.02 or > 0.98)
        {
            _lightness = 0.5;
        }
        UpdateFromHsl();
    }

    public void PickLightness(double lightness)
    {
        _lightness = Math.Clamp(lightness, 0, 1);
        UpdateFromHsl();
    }

    /// <summary>h: 0–360, s ve l: 0–1.</summary>
    public static Rgb FromHsl(double h, double s, double l)
    {
        double a = s * Math.Min(l, 1 - l);
        byte Channel(int n)
        {
            double k = (n + h / 30) % 12;
            return (byte)Math.Round(255 * (l - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))));
        }
        return new Rgb(Channel(0), Channel(8), Channel(4));
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private static Color ToMedia(Rgb c) => System.Windows.Media.Color.FromRgb(c.R, c.G, c.B);

    private void SetColor(Rgb color)
    {
        _color = color;
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), range = max - min;
        _lightness = (max + min) / 2;
        if (range > 0)
        {
            _saturation = range / (1 - Math.Abs(2 * _lightness - 1));
            double h = max == r ? (g - b) / range % 6 : max == g ? (b - r) / range + 2 : (r - g) / range + 4;
            _hue = (h * 60 + 360) % 360;
        }
        else
        {
            _saturation = 0; // gri: ton korunur
        }
        RaiseAll();
    }

    private void UpdateFromHsl()
    {
        _color = FromHsl(_hue, _saturation, _lightness);
        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertiesChanged(nameof(Color), nameof(Brush), nameof(PureColor), nameof(Hue), nameof(Saturation), nameof(Lightness),
            nameof(HexText), nameof(R), nameof(G), nameof(B));
        CommandManager.InvalidateRequerySuggested();
    }

    private void Save()
    {
        Saved.Insert(0, CreateSwatch(_color));
        while (Saved.Count > MaxSaved)
        {
            Saved.RemoveAt(Saved.Count - 1);
        }
        WriteSaved();
    }

    private SavedColorViewModel CreateSwatch(Rgb color) => new(
        color,
        new RelayCommand(() => SetColor(color)),
        new RelayCommand(() =>
        {
            if (Saved.FirstOrDefault(s => s.Color == color) is { } swatch)
            {
                Saved.Remove(swatch);
                WriteSaved();
            }
        }));

    private static List<Rgb> ReadSaved()
    {
        var colors = new List<Rgb>();
        try
        {
            if (File.Exists(SavePath))
            {
                foreach (string line in File.ReadLines(SavePath).Take(MaxSaved))
                {
                    if (int.TryParse(line.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
                    {
                        colors.Add(new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Kayıtlı renkler okunamazsa palet boş başlar.
        }
        return colors.Distinct().ToList();
    }

    private void WriteSaved()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
            File.WriteAllLines(SavePath, Saved.Select(s => $"{s.Color.R:X2}{s.Color.G:X2}{s.Color.B:X2}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Yazılamazsa renkler yalnızca pencere açıkken kalır.
        }
    }
}

public sealed record SavedColorViewModel(Rgb Color, ICommand SelectCommand, ICommand RemoveCommand)
{
    public Brush Brush { get; } = ColorParameterViewModel.ToBrush(Color);
    public string Text => $"{Color.R}, {Color.G}, {Color.B}";
}
