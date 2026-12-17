using System.Globalization;
using System.Windows.Input;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>
/// Görüntü üzerinde fareyle yapılan geometrik seçim (taşıma vektörü, aynalama ekseni, kırpma dikdörtgeni,
/// döndürme merkezi). "Fareyle seç" düğmesi açıkken işlenmiş paneldeki fare olaylarını yorumlar ve
/// ekranda gösterilecek önizlemeyi (<see cref="CanvasOverlayScene"/>) üretir.
/// </summary>
/// <remarks>
/// İki noktalı modlarda hem tıkla-tıkla (1. nokta → 2. nokta) hem de sürükle-bırak desteklenir:
/// fare basılıp eşikten fazla hareket ettirilip bırakılırsa sürükleme, yerinde bırakılırsa ilk nokta
/// sayılır ve ikinci tıklama beklenir.
/// </remarks>
public sealed class CanvasPickParameterViewModel : ParameterViewModel, ICanvasInteraction
{
    /// <summary>Tıklama ile sürüklemeyi ayıran ekran mesafesi (DIP).</summary>
    private const double DragThresholdDip = 4;

    private readonly CanvasPickParameter _definition;
    private CanvasPick? _pick;
    private PointD? _first;     // devam eden seçimin ilk noktası
    private PointD? _current;   // sürüklenen ikinci nokta
    private PointD? _hover;     // imlecin konumu (lastik önizleme için)
    private bool _isArmed;
    private bool _isDragging;
    private bool _isRotating;
    private PointD _downPoint;
    private double _dragAngle;
    private double _lastScreenAngle;

    public CanvasPickParameterViewModel(CanvasPickParameter definition) : base(definition)
    {
        _definition = definition;
        ClearCommand = new RelayCommand(Clear, () => _pick is not null || IsInProgress);
    }

    public CanvasPickMode Mode => _definition.Mode;
    public string Hint => _definition.Hint;
    public string ArmLabel => _definition.ArmLabel;
    public string ClearLabel => Mode == CanvasPickMode.Center ? "Ortaya Al" : "Temizle";
    public ICommand ClearCommand { get; }

    /// <summary>Tamamlanmış seçim (yoksa null).</summary>
    public CanvasPick? Pick => _pick;

    public override object? CurrentValue => _pick;

    public override bool IsReady => !_definition.IsRequired || _pick is not null;

    /// <summary>Fareyle seçim modu açık mı (açıkken imleç artı olur, tıklamalar bu seçime gider).</summary>
    public bool IsArmed
    {
        get => _isArmed;
        set
        {
            if (SetProperty(ref _isArmed, value))
            {
                if (!value)
                {
                    ResetGesture();
                    _hover = null;
                }
                OnStateChanged();
            }
        }
    }

    /// <summary>İlk nokta seçilmiş ama seçim henüz tamamlanmamış veya sürükleme sürüyor.</summary>
    public bool IsInProgress => _first is not null || _isDragging;

    public string StatusText => Mode switch
    {
        CanvasPickMode.Vector => _first is { } f
            ? _current is { } c ? $"Δ ({Fmt(c.X - f.X)}, {Fmt(c.Y - f.Y)})" : "2. noktaya tıklayın"
            : _pick is { } p ? $"Δ ({Fmt(p.End.X - p.Start.X)}, {Fmt(p.End.Y - p.Start.Y)})" : "Seçim yok",
        CanvasPickMode.Axis => _first is not null
            ? "B noktasına tıklayın"
            : _pick is { } p ? $"θ = {AxisAngle(p.Start, p.End):0.#}°" : "Eksen yok",
        CanvasPickMode.Rectangle => _first is { } f && (_current ?? _hover) is { } b
            ? RectText(new CanvasPick(f, b))
            : _pick is { } p ? RectText(p) : "Seçim yok",
        CanvasPickMode.Center => _pick is { } p ? $"({Fmt(p.Center.X)}, {Fmt(p.Center.Y)})" : "Görüntü ortası",
        _ => string.Empty,
    };

    /// <summary>Önizleme çizimi değişti (fare hareketi dahil).</summary>
    public event EventHandler? OverlayChanged;

    /// <summary>Seçimden türetilen değerlerin diğer parametrelere yazılması isteği (ör. dx, dy, açı).</summary>
    public event EventHandler<IReadOnlyDictionary<string, object>>? WriteBackRequested;

    /// <summary>İki noktalı seçim kullanıcı tarafından tamamlandı.</summary>
    public event EventHandler? Completed;

    /// <summary>
    /// İşlenmiş paneldeki fare olayını yorumlar. Seçim modu kapalıysa false döner (olay işlenmedi).
    /// </summary>
    public bool HandlePointer(ImagePointerInfo info, int width, int height, OperationArguments args)
    {
        if (!_isArmed)
        {
            return false;
        }

        var raw = new PointD(info.X, info.Y);
        var p = new PointD(Math.Clamp(info.X, 0, width), Math.Clamp(info.Y, 0, height));
        double threshold = DragThresholdDip * Math.Max(info.Scale, 1e-3);
        bool stateChanged = true;

        switch (info.Action)
        {
            case ImagePointerAction.Move:
                _hover = p;
                stateChanged = _isDragging;
                if (!_isDragging)
                {
                    break;
                }

                if (Mode == CanvasPickMode.Center)
                {
                    DragRotate(raw, width, height, threshold);
                }
                else
                {
                    _current = p;
                    if (Mode == CanvasPickMode.Vector && _first is { } start)
                    {
                        RequestWriteBack(new CanvasPick(start, p)); // sürüklerken canlı önizleme
                    }
                }
                break;

            case ImagePointerAction.Leave:
                _hover = null;
                stateChanged = false;
                break;

            case ImagePointerAction.LeftDown:
            case ImagePointerAction.DoubleClick:
                if (Mode == CanvasPickMode.Center)
                {
                    BeginRotateDrag(raw, width, height, args);
                }
                else if (_first is { } first && !_isDragging)
                {
                    Complete(first, p); // tıkla-tıkla: ikinci nokta
                }
                else
                {
                    _first = p;
                    _current = null;
                    _isDragging = true;
                    _downPoint = p;
                    if (Mode == CanvasPickMode.Vector)
                    {
                        RequestWriteBack(new CanvasPick(p, p)); // yeni vektör: önizleme mevcut görüntüye döner
                    }
                }
                break;

            case ImagePointerAction.LeftUp:
                if (!_isDragging)
                {
                    stateChanged = false;
                    break;
                }

                _isDragging = false;
                if (Mode == CanvasPickMode.Center)
                {
                    if (!_isRotating)
                    {
                        SetCenter(p);
                    }
                    _isRotating = false;
                }
                else if (_first is { } start && Distance(p, _downPoint) > threshold)
                {
                    Complete(start, p); // sürükle-bırak
                }
                else
                {
                    _current = null;    // yerinde bırakıldı: ikinci tıklama beklenir
                }
                break;

            case ImagePointerAction.RightDown:
                Cancel();
                break;
        }

        OnStateChanged(stateChanged);
        return true;
    }

    /// <summary>
    /// Esc: süren seçimi iptal eder; süren seçim yoksa seçim modunu kapatır.
    /// Hiçbir şey yapılmadıysa false döner.
    /// </summary>
    public bool Cancel()
    {
        if (IsInProgress)
        {
            bool wasVectorDrag = Mode == CanvasPickMode.Vector;
            ResetGesture();
            if (wasVectorDrag)
            {
                RequestWriteBack(_pick ?? new CanvasPick(default, default)); // önceki vektöre dön
            }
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

    /// <summary>
    /// Görüntü boyutu değişti (kırpma, ölçekleme, tuvali genişleten döndürme… veya geri alma): seçim eski
    /// görüntünün koordinatlarına ait olduğundan temizlenir; döndürme merkezi görüntü ortasına döner.
    /// </summary>
    public void OnImageSizeChanged()
    {
        ResetGesture();
        if (_pick is not null)
        {
            _pick = null;
            RaiseValueChanged();
        }
        OnStateChanged();
    }

    /// <summary>Görüntü üzerine çizilecek önizleme (kart açıkken gösterilir).</summary>
    public CanvasOverlayScene BuildScene(int width, int height, OperationArguments args)
    {
        var shapes = new List<OverlayShape>();
        switch (Mode)
        {
            case CanvasPickMode.Vector:
                if (_first is { } f)
                {
                    if (_current is { } c)
                    {
                        shapes.Add(new OverlaySegment(f, c, OverlayLineStyle.Arrow));
                        shapes.Add(new OverlayMarker(c, "2"));
                        shapes.Add(new OverlayLabel(c, $"Δ ({Fmt(c.X - f.X)}, {Fmt(c.Y - f.Y)})"));
                    }
                    else if (_hover is { } hover)
                    {
                        shapes.Add(new OverlaySegment(f, hover, OverlayLineStyle.Faint));
                    }
                    shapes.Add(new OverlayMarker(f, "1"));
                }
                else if (_pick is { } p)
                {
                    shapes.Add(new OverlaySegment(p.Start, p.End, OverlayLineStyle.Arrow));
                    shapes.Add(new OverlayMarker(p.Start, "1"));
                    shapes.Add(new OverlayMarker(p.End, "2"));
                    shapes.Add(new OverlayLabel(p.End, $"Δ ({Fmt(p.End.X - p.Start.X)}, {Fmt(p.End.Y - p.Start.Y)})"));
                }
                break;

            case CanvasPickMode.Axis:
                if (_first is { } a)
                {
                    if ((_current ?? _hover) is { } b && Distance(a, b) >= 1)
                    {
                        shapes.Add(new OverlayInfiniteLine(a, b, Faint: _current is null));
                        if (_current is { } c)
                        {
                            shapes.Add(new OverlayMarker(c, "B"));
                        }
                    }
                    shapes.Add(new OverlayMarker(a, "A"));
                }
                else if (_pick is { } p)
                {
                    shapes.Add(new OverlayInfiniteLine(p.Start, p.End));
                    shapes.Add(new OverlayMarker(p.Start, "A"));
                    shapes.Add(new OverlayMarker(p.End, "B"));
                    shapes.Add(new OverlayLabel(p.End, $"θ = {AxisAngle(p.Start, p.End):0.#}°"));
                }
                break;

            case CanvasPickMode.Rectangle:
                if (_first is { } r0)
                {
                    if ((_current ?? _hover) is { } r1)
                    {
                        shapes.Add(new OverlayRect(r0, r1));
                        shapes.Add(new OverlayLabel(BottomRight(r0, r1), RectText(new CanvasPick(r0, r1))));
                    }
                    else
                    {
                        shapes.Add(new OverlayMarker(r0));
                    }
                }
                else if (_pick is { } p)
                {
                    shapes.Add(new OverlayRect(p.Start, p.End));
                    shapes.Add(new OverlayLabel(BottomRight(p.Start, p.End), RectText(p)));
                }
                break;

            case CanvasPickMode.Center:
                var center = CenterOf(width, height);
                double angle = _definition.DragAngleKey is { } key ? args.GetDouble(key) : 0;
                if (Math.Abs(angle) > 1e-6)
                {
                    shapes.Add(new OverlayPolygon(GeometryMath.RotatedFrame(width, height, center, angle)));
                    shapes.Add(new OverlayLabel(center, $"θ = {angle.ToString("0.#", CultureInfo.CurrentCulture)}°"));
                }
                shapes.Add(new OverlayCross(center, Faint: _pick is null));
                break;
        }

        return new CanvasOverlayScene(shapes);
    }

    private void Clear()
    {
        ResetGesture();
        bool hadPick = _pick is not null;
        _pick = null;
        if (Mode == CanvasPickMode.Vector)
        {
            RequestWriteBack(new CanvasPick(default, default)); // dx = dy = 0
        }
        if (hadPick)
        {
            RaiseValueChanged();
        }
        OnStateChanged();
    }

    private void Complete(PointD a, PointD b)
    {
        ResetGesture();
        var pick = new CanvasPick(a, b);
        bool valid = Mode switch
        {
            CanvasPickMode.Axis => Distance(a, b) >= 1,
            CanvasPickMode.Rectangle => pick.ToPixelRect() is { Width: >= 1, Height: >= 1 },
            _ => true,
        };
        if (!valid)
        {
            return;
        }

        _pick = pick;
        RequestWriteBack(pick);
        RaiseValueChanged();
        Completed?.Invoke(this, EventArgs.Empty);
    }

    private void SetCenter(PointD center)
    {
        _pick = new CanvasPick(center, center);
        RaiseValueChanged();
    }

    private void BeginRotateDrag(PointD raw, int width, int height, OperationArguments args)
    {
        _isDragging = true;
        _isRotating = false;
        _downPoint = raw;
        _dragAngle = _definition.DragAngleKey is { } key ? args.GetDouble(key) : 0;
        _lastScreenAngle = GeometryMath.ScreenAngle(raw, CenterOf(width, height));
    }

    /// <summary>Merkez etrafında sürükleme: imlecin açısındaki değişim açı parametresine eklenir.</summary>
    private void DragRotate(PointD raw, int width, int height, double threshold)
    {
        if (_definition.DragAngleKey is not { } key)
        {
            return;
        }

        if (!_isRotating)
        {
            if (Distance(raw, _downPoint) <= threshold)
            {
                return;
            }
            _isRotating = true;
        }

        double screenAngle = GeometryMath.ScreenAngle(raw, CenterOf(width, height));
        _dragAngle = Math.Clamp(_dragAngle + GeometryMath.NormalizeDelta(screenAngle - _lastScreenAngle), -360, 360);
        _lastScreenAngle = screenAngle;
        WriteBackRequested?.Invoke(this, new Dictionary<string, object> { [key] = _dragAngle });
    }

    private void RequestWriteBack(CanvasPick pick)
    {
        if (_definition.WriteBack is { } writeBack)
        {
            WriteBackRequested?.Invoke(this, writeBack(pick));
        }
    }

    private void ResetGesture()
    {
        _first = null;
        _current = null;
        _isDragging = false;
        _isRotating = false;
    }

    private void OnStateChanged(bool stateChanged = true)
    {
        if (stateChanged)
        {
            OnPropertiesChanged(nameof(StatusText), nameof(IsInProgress), nameof(Pick));
            CommandManager.InvalidateRequerySuggested();
        }
        else if (Mode == CanvasPickMode.Rectangle && _first is not null)
        {
            OnPropertyChanged(nameof(StatusText)); // tıkla-tıkla modunda boyut imleçle güncellenir
        }
        OverlayChanged?.Invoke(this, EventArgs.Empty);
    }

    private PointD CenterOf(int width, int height) => _pick?.Center ?? new PointD(width / 2.0, height / 2.0);

    private static double Distance(PointD a, PointD b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static double AxisAngle(PointD a, PointD b) => Math.Atan2(b.Y - a.Y, b.X - a.X) * 180.0 / Math.PI;

    private static PointD BottomRight(PointD a, PointD b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    private static string RectText(CanvasPick pick)
    {
        var (_, _, w, h) = pick.ToPixelRect();
        return $"{w} × {h} px";
    }

    private static string Fmt(double value) => Math.Round(value).ToString("0", CultureInfo.CurrentCulture);
}
