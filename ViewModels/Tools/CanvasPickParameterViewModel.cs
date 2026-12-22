using System.Globalization;
using System.Windows.Input;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

public sealed class CanvasPickParameterViewModel : ParameterViewModel, ICanvasInteraction
{
    private const double DragThresholdDip = 4;

    private readonly CanvasPickParameter _definition;
    private CanvasPick? _pick;
    private PointD? _first;
    private PointD? _current;
    private PointD? _hover;
    private bool _isArmed;
    private bool _isDragging;
    private bool _isRotating;
    private PointD _downPoint;
    private double _dragAngle;
    private double _lastScreenAngle;
    private (int X, int Y) _handle;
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

    public bool UsesHandles => Mode is CanvasPickMode.ShearEdges or CanvasPickMode.ScaleHandles;

    public bool HasClear => !UsesHandles;

    public bool HidesPreviewWhileArmed => UsesHandles;

    public CanvasPick? Pick => _pick;

    public override object? CurrentValue => _pick;

    public override bool IsReady => !_definition.IsRequired || _pick is not null;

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

    public bool IsInProgress => _first is not null || _isDragging;

    public string StatusText => Mode switch
    {
        CanvasPickMode.Vector => _first is not null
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

    public event EventHandler? OverlayChanged;

    public event EventHandler<IReadOnlyDictionary<string, object>>? WriteBackRequested;

    public event EventHandler? Completed;

    public event EventHandler<(double X, double Y)>? FactorsDragged;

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
                        RequestWriteBack(new CanvasPick(start, p));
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
                    Complete(first, p);
                }
                else
                {
                    _first = p;
                    _current = null;
                    _isDragging = true;
                    _downPoint = p;
                    if (Mode == CanvasPickMode.Vector)
                    {
                        RequestWriteBack(new CanvasPick(p, p));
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
                    Complete(start, p);
                }
                else
                {
                    _current = null;
                }
                break;

            case ImagePointerAction.RightDown:
                Cancel();
                break;
        }

        OnStateChanged(stateChanged);
        return true;
    }

    public bool Cancel()
    {
        if (IsInProgress)
        {
            bool wasVectorDrag = Mode == CanvasPickMode.Vector;
            ResetGesture();
            if (wasVectorDrag)
            {
                RequestWriteBack(_pick ?? new CanvasPick(default, default));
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
            RequestWriteBack(new CanvasPick(default, default));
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

    private (int X, int Y)? FindHandle(PointD p, int width, int height, double scale)
    {
        double left = p.X, right = width - p.X, top = p.Y, bottom = height - p.Y;
        if (Mode == CanvasPickMode.ShearEdges)
        {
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
            return (Math.Clamp(_handle.Y * dx / height, -2, 2), Math.Clamp(_handle.X * dy / width, -2, 2));
        }

        double x, y;
        if (_handle is { X: not 0, Y: not 0 })
        {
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
            OnPropertyChanged(nameof(StatusText));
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
