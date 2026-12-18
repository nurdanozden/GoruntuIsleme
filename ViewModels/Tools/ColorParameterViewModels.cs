using System.Windows.Input;
using System.Windows.Media;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>Renk paletini açan parametreler; pencereyi araç kartı (ana ViewModel üzerinden) sağlar.</summary>
public interface IPaletteUser
{
    /// <summary>Verilen renkle paleti açar; vazgeçilirse null.</summary>
    Func<Rgb, Rgb?>? Palette { get; set; }
}

/// <summary>Renk paletinden seçilen tek renk.</summary>
public sealed class ColorParameterViewModel : ParameterViewModel, IPaletteUser
{
    private Rgb _value;

    public ColorParameterViewModel(ColorParameter parameter) : base(parameter)
    {
        _value = parameter.Default;
        PickCommand = new RelayCommand(() =>
        {
            if (Palette?.Invoke(_value) is { } color)
            {
                Value = color;
            }
        });
    }

    public Func<Rgb, Rgb?>? Palette { get; set; }
    public ICommand PickCommand { get; }

    public Rgb Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, value))
            {
                OnPropertiesChanged(nameof(Swatch), nameof(StatusText));
                RaiseValueChanged();
            }
        }
    }

    public Brush Swatch => ToBrush(_value);
    public string StatusText => $"{_value.R}, {_value.G}, {_value.B}";
    public override object? CurrentValue => _value;

    internal static Brush ToBrush(Rgb color)
    {
        var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Görüntü üzerine konan renkli noktalar. Sol tık: seçili renkle nokta ekler · noktayı sürükle: taşır ·
/// sağ tık: imlecin altındaki noktayı (yoksa sonuncuyu) siler.
/// </summary>
public sealed class ColorHintsParameterViewModel : ParameterViewModel, ICanvasInteraction, IPaletteUser
{
    private const double HitRadiusDip = 11;

    private readonly List<ColorHint> _points = [];
    private Rgb _current;
    private bool _isArmed;
    private int _dragIndex = -1;

    public ColorHintsParameterViewModel(ColorHintsParameter parameter) : base(parameter)
    {
        Hint = parameter.Hint;
        Swatches = parameter.Swatches.Select(s => new ColorSwatchViewModel(s.Name, s.Color, c => Current = c)).ToList();
        _current = parameter.Swatches.Count > 0 ? parameter.Swatches[0].Color : new Rgb(224, 172, 138);
        PickCommand = new RelayCommand(() =>
        {
            if (Palette?.Invoke(_current) is { } color)
            {
                Current = color;
            }
        });
        ClearCommand = new RelayCommand(Clear, () => _points.Count > 0);
    }

    public string Hint { get; }
    public IReadOnlyList<ColorSwatchViewModel> Swatches { get; }
    public ICommand PickCommand { get; }
    public ICommand ClearCommand { get; }
    public Func<Rgb, Rgb?>? Palette { get; set; }

    /// <summary>Yeni noktaların rengi. Renk seçmek nokta koyma modunu da açar.</summary>
    public Rgb Current
    {
        get => _current;
        set
        {
            _current = value;
            OnPropertiesChanged(nameof(Current), nameof(CurrentBrush));
            IsArmed = true;
        }
    }

    public Brush CurrentBrush => ColorParameterViewModel.ToBrush(_current);

    public bool IsArmed
    {
        get => _isArmed;
        set
        {
            if (SetProperty(ref _isArmed, value))
            {
                _dragIndex = -1;
                OverlayChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public string StatusText => _points.Count == 0 ? "Nokta yok" : $"{_points.Count} nokta";

    public override object? CurrentValue => _points.ToArray();
    public override bool IsReady => _points.Count > 0;

    public event EventHandler? OverlayChanged;

    public bool HandlePointer(ImagePointerInfo info, int width, int height, OperationArguments args)
    {
        if (!_isArmed)
        {
            return false;
        }

        var p = new PointD(Math.Clamp(info.X, 0, width - 1), Math.Clamp(info.Y, 0, height - 1));
        switch (info.Action)
        {
            case ImagePointerAction.LeftDown:
            case ImagePointerAction.DoubleClick:
                _dragIndex = FindAt(p, info.Scale);
                if (_dragIndex < 0)
                {
                    _points.Add(new ColorHint(p, _current.R, _current.G, _current.B));
                    _dragIndex = _points.Count - 1;
                    OnPointsChanged();
                }
                break;

            case ImagePointerAction.Move when _dragIndex >= 0:
                _points[_dragIndex] = _points[_dragIndex] with { Position = p };
                OnPointsChanged();
                break;

            case ImagePointerAction.LeftUp:
                _dragIndex = -1;
                break;

            case ImagePointerAction.RightDown when _points.Count > 0:
                int hit = FindAt(p, info.Scale);
                _points.RemoveAt(hit >= 0 ? hit : _points.Count - 1);
                _dragIndex = -1;
                OnPointsChanged();
                break;
        }
        return true;
    }

    public bool Cancel()
    {
        if (!_isArmed)
        {
            return false;
        }
        IsArmed = false;
        return true;
    }

    public void OnImageSizeChanged() => Clear();

    public CanvasOverlayScene BuildScene(int width, int height, OperationArguments args) =>
        new(_points.Select(h => (OverlayShape)new OverlaySwatch(h.Position, h.R, h.G, h.B)).ToList());

    private void Clear()
    {
        _dragIndex = -1;
        if (_points.Count > 0)
        {
            _points.Clear();
            OnPointsChanged();
        }
    }

    private int FindAt(PointD p, double scale)
    {
        double radius = HitRadiusDip * Math.Max(scale, 1e-3);
        return _points.FindLastIndex(h => Math.Abs(h.Position.X - p.X) <= radius && Math.Abs(h.Position.Y - p.Y) <= radius);
    }

    private void OnPointsChanged()
    {
        OnPropertyChanged(nameof(StatusText));
        CommandManager.InvalidateRequerySuggested();
        OverlayChanged?.Invoke(this, EventArgs.Empty);
        RaiseValueChanged();
    }
}

public sealed class ColorSwatchViewModel(string name, Rgb color, Action<Rgb> onSelect)
{
    public string Name { get; } = name;
    public Rgb Color { get; } = color;
    public Brush Brush { get; } = ColorParameterViewModel.ToBrush(color);
    public ICommand Command { get; } = new RelayCommand(() => onSelect(color));
}
