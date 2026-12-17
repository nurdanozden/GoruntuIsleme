using System.Windows.Input;
using System.Windows.Media;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>
/// Damlalık: seçim modu açıkken mevcut görüntüye tıklanır, noktanın rengi alınır ve mod kendiliğinden kapanır
/// (önizleme geri gelir).
/// </summary>
public sealed class ColorPickParameterViewModel : ParameterViewModel, ICanvasInteraction
{
    private const string EmptyStatus = "Seçilmedi";

    private PickedColor? _value;
    private bool _isArmed;
    private string _statusText = EmptyStatus;

    public ColorPickParameterViewModel(ColorPickParameter parameter) : base(parameter)
    {
        ArmLabel = parameter.ArmLabel;
        Hint = parameter.Hint;
        ClearCommand = new RelayCommand(() => SetValue(null), () => _value is not null);
    }

    public string ArmLabel { get; }
    public string Hint { get; }
    public ICommand ClearCommand { get; }

    /// <summary>Noktanın rengini okur; saydam veya görüntü dışındaysa null. Araç kartı atar.</summary>
    public Func<PointD, (byte R, byte G, byte B)?>? Sampler { get; set; }

    public bool HidesPreviewWhileArmed => true;

    public bool IsArmed
    {
        get => _isArmed;
        set
        {
            if (SetProperty(ref _isArmed, value))
            {
                OverlayChanged?.Invoke(this, EventArgs.Empty);
                if (!value)
                {
                    RaiseValueChanged(); // gizlenen önizleme geri gelsin
                }
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool HasColor => _value is not null;

    public Brush? Swatch
    {
        get
        {
            if (_value is not { } c)
            {
                return null;
            }
            var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
            brush.Freeze();
            return brush;
        }
    }

    public override object? CurrentValue => _value;

    public event EventHandler? OverlayChanged;

    public bool HandlePointer(ImagePointerInfo info, int width, int height, OperationArguments args)
    {
        if (!_isArmed)
        {
            return false;
        }

        switch (info.Action)
        {
            case ImagePointerAction.LeftDown:
            case ImagePointerAction.DoubleClick:
                var point = new PointD(info.X, info.Y);
                if (Sampler?.Invoke(point) is { } color)
                {
                    SetValue(new PickedColor(color.R, color.G, color.B, point));
                    IsArmed = false;
                }
                else
                {
                    StatusText = "Saydam nokta, başka yer seçin";
                }
                break;

            case ImagePointerAction.RightDown:
                Cancel();
                break;
        }
        return true;
    }

    public bool Cancel()
    {
        bool wasArmed = _isArmed;
        IsArmed = false;
        return wasArmed;
    }

    /// <summary>Yeni görsel veya yeni boyut: renk eski görüntüye aittir.</summary>
    public void OnImageSizeChanged() => SetValue(null);

    public CanvasOverlayScene BuildScene(int width, int height, OperationArguments args) =>
        _isArmed && _value is { } c
            ? new CanvasOverlayScene([new OverlayMarker(c.Position), new OverlayLabel(c.Position, RgbText(c))])
            : CanvasOverlayScene.Empty;

    private void SetValue(PickedColor? value)
    {
        StatusText = value is null ? EmptyStatus : RgbText(value);
        if (Equals(_value, value))
        {
            return;
        }

        _value = value;
        OnPropertiesChanged(nameof(HasColor), nameof(Swatch));
        OverlayChanged?.Invoke(this, EventArgs.Empty);
        RaiseValueChanged();
    }

    private static string RgbText(PickedColor c) => $"({c.R}, {c.G}, {c.B})";
}
