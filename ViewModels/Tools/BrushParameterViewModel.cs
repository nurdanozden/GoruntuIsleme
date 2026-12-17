using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>
/// Blur fırçası: etkinken imlecin üzerinde fırça şekli (daire/kare, iç halka = tam bulanık bölge) gösterilir;
/// sol tuş basılı sürüklendikçe darbe ilerler, bırakılınca darbe tek işlem olarak geçmişe yazılır.
/// Boyamanın kendisi ana ViewModel'de yapılır (bu sınıf yalnızca darbe olaylarını üretir).
/// </summary>
public sealed class BrushParameterViewModel(BrushParameter definition) : ParameterViewModel(definition), ICanvasInteraction
{
    private bool _isArmed;
    private bool _isPainting;
    private PointD? _hover;
    private PointD _strokeStart;
    private CanvasPick? _lastLine;

    public string ArmLabel => definition.ArmLabel;
    public string Hint => definition.Hint;

    /// <summary>Süren darbe düz çizgi modunda mı (fare basıldığı anda belirlenir).</summary>
    public bool IsStraightStroke { get; private set; }

    /// <summary>Son çizilen düz çizgi (serbest darbeden veya görüntü boyutu değişince null).</summary>
    public override object? CurrentValue => _lastLine;

    public bool IsArmed
    {
        get => _isArmed;
        set
        {
            if (SetProperty(ref _isArmed, value))
            {
                if (!value)
                {
                    EndStroke();
                    _hover = null;
                }
                OnStateChanged();
            }
        }
    }

    public string StatusText => _isPainting ? "Boyanıyor…" : _isArmed ? "Etkin" : "Kapalı";

    /// <summary>Darbe başladı (görüntü piksel koordinatı).</summary>
    public event EventHandler<PointD>? StrokeStarted;

    /// <summary>Darbe sürerken fare hareket etti.</summary>
    public event EventHandler<PointD>? StrokeMoved;

    /// <summary>Fare bırakıldı: darbe tamamlandı.</summary>
    public event EventHandler? StrokeEnded;

    public event EventHandler? OverlayChanged;

    public bool HandlePointer(ImagePointerInfo info, int width, int height, OperationArguments args)
    {
        if (!_isArmed)
        {
            return false;
        }

        var p = new PointD(info.X, info.Y);
        switch (info.Action)
        {
            case ImagePointerAction.Move:
                _hover = p;
                if (_isPainting)
                {
                    StrokeMoved?.Invoke(this, p);
                }
                OverlayChanged?.Invoke(this, EventArgs.Empty);
                return true;

            case ImagePointerAction.Leave:
                _hover = null;
                break;

            case ImagePointerAction.LeftDown:
            case ImagePointerAction.DoubleClick:
                if (!_isPainting)
                {
                    _isPainting = true;
                    _hover = p;
                    _strokeStart = p;
                    IsStraightStroke = definition.StraightLine?.Invoke(args) == true;
                    StrokeStarted?.Invoke(this, p);
                }
                break;

            case ImagePointerAction.LeftUp:
                EndStroke();
                break;
        }

        OnStateChanged();
        return true;
    }

    public bool Cancel()
    {
        if (_isPainting)
        {
            EndStroke(); // başlamış darbe yarıda kesilmez, o ana kadarki hâliyle kaydedilir
            OnStateChanged();
            return true;
        }

        if (_isArmed)
        {
            IsArmed = false;
            return true;
        }

        return false;
    }

    public void OnImageSizeChanged()
    {
        EndStroke();
        SetLastLine(null);
    }

    public CanvasOverlayScene BuildScene(int width, int height, OperationArguments args)
    {
        if (!_isArmed || _hover is not { } center)
        {
            return CanvasOverlayScene.Empty;
        }

        var options = definition.Options(args);
        double radius = options.Size / 2.0;
        double inner = radius * (1 - Math.Clamp(options.EdgePercent, 0, 100) / 100.0);
        return new CanvasOverlayScene([new OverlayBrush(center, radius, inner, options.Shape == BrushShape.Square)]);
    }

    private void EndStroke()
    {
        if (!_isPainting)
        {
            return;
        }

        _isPainting = false;
        var end = _hover ?? _strokeStart;
        bool isLine = IsStraightStroke && (end.X - _strokeStart.X) * (end.X - _strokeStart.X) + (end.Y - _strokeStart.Y) * (end.Y - _strokeStart.Y) >= 4;
        StrokeEnded?.Invoke(this, EventArgs.Empty);
        SetLastLine(isLine ? new CanvasPick(_strokeStart, end) : null);
    }

    private void SetLastLine(CanvasPick? line)
    {
        if (Equals(_lastLine, line))
        {
            return;
        }
        _lastLine = line;
        RaiseValueChanged();
    }

    private void OnStateChanged()
    {
        OnPropertyChanged(nameof(StatusText));
        OverlayChanged?.Invoke(this, EventArgs.Empty);
    }
}
