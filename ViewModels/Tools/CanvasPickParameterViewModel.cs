using System.Globalization;
using System.Windows.Input;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>
/// Görüntü üzerinde fareyle yapılan geometrik seçim (taşıma vektörü, aynalama ekseni, kırpma dikdörtgeni,
/// döndürme merkezi, eğme ve ölçekleme tutamaçları). "Fareyle seç" düğmesi açıkken işlenmiş paneldeki fare olaylarını yorumlar ve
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
    private (int X, int Y) _handle;    // tutulan kenar / köşe: −1 sol-üst, +1 sağ-alt
    private (double X, double Y) _factors;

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

    /// <summary>Kenar / köşe tutamaçlarıyla sürükleme: seçim saklanmaz, fare bırakılınca doğrudan uygulanır.</summary>
    public bool UsesHandles => Mode is CanvasPickMode.ShearEdges or CanvasPickMode.ScaleHandles;

    public bool HasClear => !UsesHandles;

    /// <summary>Tutamaçlar mevcut görüntüye aittir; önizleme görünürken konumları tutmazdı.</summary>
    public bool HidesPreviewWhileArmed => UsesHandles;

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
            ? _current is null ? "2. noktaya tıklayın" : ""
            : "",
        CanvasPickMode.Axis => _first is not null
            ? "B noktasına tıklayın"
            : _pick is null ? "" : "Eksen seçildi",
        CanvasPickMode.Rectangle => _first is { } f && (_current ?? _hover) is { } b
            ? RectText(new CanvasPick(f, b))
            : _pick is { } p ? RectText(p) : "",
        CanvasPickMode.Center => _pick is { } p ? $"merkez ({Fmt(p.Center.X)}, {Fmt(p.Center.Y)})" : "",
        _ => string.Empty,
    };

    /// <summary>Önizleme çizimi değişti (fare hareketi dahil).</summary>
    public event EventHandler? OverlayChanged;

    /// <summary>Seçimden türetilen değerlerin diğer parametrelere yazılması isteği (ör. dx, dy, açı).</summary>
    public event EventHandler<IReadOnlyDictionary<string, object>>? WriteBackRequested;

    /// <summary>İki noktalı seçim kullanıcı tarafından tamamlandı.</summary>
    public event EventHandler? Completed;

    /// <summary>Tutamaç sürüklemesi bitti: yatay ve dikey çarpan.</summary>
    public event EventHandler<(double X, double Y)>? FactorsDragged;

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

                if (UsesHandles)
                {
                    _current = raw;
                    _factors = DragFactors(raw, width, height);
                }
                else if (Mode == CanvasPickMode.Center)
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
                if (UsesHandles)
                {
                    if (FindHandle(raw, width, height, Math.Max(info.Scale, 1e-3)) is { } handle)
                    {
                        _handle = handle;
                        _factors = DragFactors(raw, width, height, raw);
                        _downPoint = raw;
                        _isDragging = true;
                    }
                }
                else if (Mode == CanvasPickMode.Center)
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
                if (UsesHandles)
                {
                    bool moved = Distance(raw, _downPoint) > threshold;
                    var factors = DragFactors(raw, width, height);
                    ResetGesture();
                    if (moved)
                    {
                        FactorsDragged?.Invoke(this, factors);
                    }
                }
                else if (Mode == CanvasPickMode.Center)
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
                        shapes.Add(new OverlayLabel(c, $"{Fmt(c.X - f.X)}, {Fmt(c.Y - f.Y)} px"));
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
                    shapes.Add(new OverlayLabel(p.End, $"{Fmt(p.End.X - p.Start.X)}, {Fmt(p.End.Y - p.Start.Y)} px"));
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
                // Dönen çerçeve ve açı etiketi yalnızca sürüklerken görünür; aksi halde sürgüde kalan eski açı
                // (ör. 90°) görüntünün dışına taşan anlamsız bir kutu çizerdi.
                if (_isRotating && Math.Abs(angle) > 1e-6)
                {
                    shapes.Add(new OverlayPolygon(GeometryMath.RotatedFrame(width, height, center, angle)));
                    shapes.Add(new OverlayLabel(center, $"{angle.ToString("0.#", CultureInfo.CurrentCulture)}°"));
                }
                shapes.Add(new OverlayCross(center, Faint: _pick is null));
                break;

            case CanvasPickMode.ShearEdges or CanvasPickMode.ScaleHandles when _isArmed:
                AddHandleShapes(shapes, width, height);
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

    // =====================================================================
    // Kenar / köşe tutamaçları (eğme ve ölçekleme)
    // =====================================================================

    /// <summary>Tutulan kenar (eğmede en yakını) veya köşe / kenar (ölçeklemede yakınındaysa); yoksa null.</summary>
    private (int X, int Y)? FindHandle(PointD p, int width, int height, double scale)
    {
        double left = p.X, right = width - p.X, top = p.Y, bottom = height - p.Y;
        if (Mode == CanvasPickMode.ShearEdges)
        {
            // Kenara uzaklık, görüntünün o yöndeki boyutuna göre karşılaştırılır: ince uzun görüntüde de seçilebilir.
            var edges = new[] { (left / width, (-1, 0)), (right / width, (1, 0)), (top / height, (0, -1)), (bottom / height, (0, 1)) };
            return edges.MinBy(e => Math.Abs(e.Item1)).Item2;
        }

        const double GripDip = 16;
        double grip = GripDip * scale;
        int x = Math.Abs(left) <= grip ? -1 : Math.Abs(right) <= grip ? 1 : 0;
        int y = Math.Abs(top) <= grip ? -1 : Math.Abs(bottom) <= grip ? 1 : 0;
        return x == 0 && y == 0 ? null : (x, y);
    }

    private (double X, double Y) DragFactors(PointD p, int width, int height, PointD? start = null)
    {
        var from = start ?? _downPoint;
        double dx = p.X - from.X, dy = p.Y - from.Y;
        if (Mode == CanvasPickMode.ShearEdges)
        {
            // Karşı kenar sabittir: alt kenar dx kadar kayarsa eğme oranı dx / yükseklik olur.
            return (Math.Clamp(_handle.Y * dx / height, -2, 2), Math.Clamp(_handle.X * dy / width, -2, 2));
        }

        double x, y;
        if (_handle is { X: not 0, Y: not 0 })
        {
            // Köşe: imlecin köşegen üzerindeki izdüşümü, en-boy oranı korunur.
            x = y = 1 + (_handle.X * dx * width + _handle.Y * dy * height) / ((double)width * width + (double)height * height);
        }
        else
        {
            x = 1 + _handle.X * dx / width;
            y = 1 + _handle.Y * dy / height;
        }
        return (Math.Clamp(x, 0.1, 4), Math.Clamp(y, 0.1, 4));
    }

    private void AddHandleShapes(List<OverlayShape> shapes, int width, int height)
    {
        bool shear = Mode == CanvasPickMode.ShearEdges;
        if (!_isDragging || _current is null)
        {
            shapes.Add(new OverlayRect(new PointD(0, 0), new PointD(width, height)));
            foreach (int x in new[] { -1, 0, 1 })
            {
                foreach (int y in new[] { -1, 0, 1 })
                {
                    if ((x == 0) != (y == 0) || (!shear && x != 0 && y != 0))
                    {
                        shapes.Add(new OverlayMarker(new PointD((x + 1) * width / 2.0, (y + 1) * height / 2.0)));
                    }
                }
            }
            return;
        }

        if (shear)
        {
            // Sabit kalan kenarın koordinatı çıkarılır; böylece önizleme, tutulan kenarın imleci izlemesiyle aynıdır.
            double x0 = _handle.X < 0 ? width : 0, y0 = _handle.Y < 0 ? height : 0;
            PointD Map(double x, double y) => new(x + _factors.X * (y - y0), y + _factors.Y * (x - x0));
            shapes.Add(new OverlayPolygon([Map(0, 0), Map(width, 0), Map(width, height), Map(0, height)]));
            return;
        }

        double w = width * _factors.X, h = height * _factors.Y;
        double left = _handle.X < 0 ? width - w : 0, top = _handle.Y < 0 ? height - h : 0;
        shapes.Add(new OverlayRect(new PointD(left, top), new PointD(left + w, top + h)));
        shapes.Add(new OverlayLabel(new PointD(left + w / 2, top + h / 2), $"{Fmt(w)} × {Fmt(h)} px"));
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

    private static PointD BottomRight(PointD a, PointD b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    private static string RectText(CanvasPick pick)
    {
        var (_, _, w, h) = pick.ToPixelRect();
        return $"{w} × {h} px";
    }

    private static string Fmt(double value) => Math.Round(value).ToString("0", CultureInfo.CurrentCulture);
}
