using System.Windows.Input;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>
/// Görüntü üzerinde sırayla N nokta seçimi (perspektif düzeltme köşeleri).
/// Sol tık: sıradaki noktayı ekler · mevcut bir noktanın üzerinde sol tık + sürükle: o noktayı taşır ·
/// sağ tık: son noktayı siler · Esc: seçim modunu kapatır.
/// </summary>
public sealed class PointSetParameterViewModel : ParameterViewModel, ICanvasInteraction
{
    /// <summary>Var olan bir noktayı yakalamak için imlecin ona en fazla uzaklığı (ekran birimi, DIP).</summary>
    private const double HitRadiusDip = 9;

    private readonly PointSetParameter _definition;
    private readonly List<PointD> _points = [];
    private int _required;
    private int _dragIndex = -1;
    private PointD? _hover;
    private bool _isArmed;
    private string _hint;
    private string? _details;

    public PointSetParameterViewModel(PointSetParameter definition) : base(definition)
    {
        _definition = definition;
        _required = definition.PointLabels.Count;
        _hint = string.Empty;
        ClearCommand = new RelayCommand(Clear, () => _points.Count > 0);
    }

    public string ArmLabel => _definition.ArmLabel;
    public string ClearLabel => _definition.ClearLabel;
    public ICommand ClearCommand { get; }

    public string Hint
    {
        get => _hint;
        private set => SetProperty(ref _hint, value);
    }

    /// <summary>Noktalar tamamlanınca gösterilen bilgi (ör. homografi matrisi); yoksa null.</summary>
    public string? DetailText
    {
        get => _details;
        private set
        {
            if (SetProperty(ref _details, value))
            {
                OnPropertyChanged(nameof(HasDetails));
            }
        }
    }

    public bool HasDetails => !string.IsNullOrEmpty(_details);

    public override object? CurrentValue => _points.ToArray();

    public override bool IsReady => _points.Count >= _required;

    public bool IsArmed
    {
        get => _isArmed;
        set
        {
            if (SetProperty(ref _isArmed, value))
            {
                if (!value)
                {
                    _dragIndex = -1;
                    _hover = null;
                }
                OnStateChanged();
            }
        }
    }

    public string StatusText
    {
        get
        {
            if (IsReady)
            {
                return $"Hazır · {_required} nokta";
            }

            int next = _points.Count;
            string label = _definition.PointLabels[next];
            string? name = _definition.PointNames is { } names && next < names.Count ? names[next] : null;
            return name is null
                ? $"{next} / {_required} · sıradaki: {label}"
                : $"{next} / {_required} · sıradaki: {label} ({name})";
        }
    }

    public event EventHandler? OverlayChanged;

    public override void OnArgumentsChanged(OperationArguments args)
    {
        int required = Math.Clamp(
            _definition.RequiredCount?.Invoke(args) ?? _definition.PointLabels.Count, 1, _definition.PointLabels.Count);
        if (required != _required)
        {
            _required = required;
            if (_points.Count > required)
            {
                _points.RemoveRange(required, _points.Count - required); // ör. 8 → 4 nokta moduna geçildi
            }
            _dragIndex = -1;
            OnStateChanged();
        }

        Hint = _definition.Hint?.Invoke(args) ?? string.Empty;
        DetailText = IsReady ? _definition.Details?.Invoke(_points, args) : null;
    }

    public bool HandlePointer(ImagePointerInfo info, int width, int height, OperationArguments args)
    {
        if (!_isArmed)
        {
            return false;
        }

        var p = new PointD(Math.Clamp(info.X, 0, width), Math.Clamp(info.Y, 0, height));
        double hitRadius = HitRadiusDip * Math.Max(info.Scale, 1e-3);

        switch (info.Action)
        {
            case ImagePointerAction.Move:
                _hover = p;
                if (_dragIndex >= 0)
                {
                    _points[_dragIndex] = p;
                    RaiseValueChanged(); // matris ve önizleme sürüklerken güncellenir
                }
                break;

            case ImagePointerAction.Leave:
                _hover = null;
                break;

            case ImagePointerAction.LeftDown:
            case ImagePointerAction.DoubleClick:
                int hit = FindNearest(p, hitRadius);
                if (hit >= 0)
                {
                    _dragIndex = hit;
                }
                else if (_points.Count < _required)
                {
                    _points.Add(p);
                    _dragIndex = _points.Count - 1; // basılı tutarak hemen konumu düzeltebilsin
                    RaiseValueChanged();
                }
                break;

            case ImagePointerAction.LeftUp:
                if (_dragIndex >= 0)
                {
                    _dragIndex = -1;
                    RaiseValueChanged();
                }
                break;

            case ImagePointerAction.RightDown:
                if (_points.Count > 0)
                {
                    _points.RemoveAt(_points.Count - 1);
                    _dragIndex = -1;
                    RaiseValueChanged();
                }
                break;
        }

        // Yalnızca imleç gezindiyse (lastik çizgi) komutları yeniden sorgulamaya gerek yok.
        bool hoverOnly = info.Action is ImagePointerAction.Move or ImagePointerAction.Leave && _dragIndex < 0;
        OnStateChanged(!hoverOnly);
        return true;
    }

    public bool Cancel()
    {
        if (_dragIndex >= 0)
        {
            _dragIndex = -1;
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
        _dragIndex = -1;
        if (_points.Count > 0)
        {
            _points.Clear();
            RaiseValueChanged();
        }
        OnStateChanged();
    }

    public CanvasOverlayScene BuildScene(int width, int height, OperationArguments args)
    {
        var shapes = new List<OverlayShape>();
        int count = _points.Count;
        int group = Math.Max(1, _definition.GroupSize);

        // Her grup (1–4 kaynak, a–d hedef) kendi renginde: tamamlanınca kapalı çokgen, değilse açık çizgi.
        for (int start = 0; start < _required; start += group)
        {
            var tone = start == 0 ? OverlayTone.Accent : OverlayTone.Secondary;
            var pts = _points.Skip(start).Take(Math.Min(group, Math.Max(0, count - start))).ToList();
            int capacity = Math.Min(group, _required - start);

            if (pts.Count == capacity && capacity >= 3)
            {
                shapes.Add(new OverlayPolygon(pts, tone));
            }
            else
            {
                for (int i = 1; i < pts.Count; i++)
                {
                    shapes.Add(new OverlaySegment(pts[i - 1], pts[i], OverlayLineStyle.Dashed, tone));
                }

                // Sıradaki nokta bu gruba aitse imlece lastik çizgi (ve son köşede kapanış önizlemesi).
                if (_isArmed && _dragIndex < 0 && _hover is { } hover && pts.Count > 0 && count < _required && count < start + group)
                {
                    shapes.Add(new OverlaySegment(pts[^1], hover, OverlayLineStyle.Faint, tone));
                    if (pts.Count == capacity - 1 && capacity >= 3)
                    {
                        shapes.Add(new OverlaySegment(hover, pts[0], OverlayLineStyle.Faint, tone));
                    }
                }
            }
        }

        // Karşılık gelen noktalar arasında soluk çizgi (1 → a, 2 → b …).
        for (int i = 0; i + group < count && i < group; i++)
        {
            shapes.Add(new OverlaySegment(_points[i], _points[i + group], OverlayLineStyle.Faint, OverlayTone.Secondary));
        }

        for (int i = 0; i < count; i++)
        {
            shapes.Add(new OverlayMarker(_points[i], _definition.PointLabels[i], i < group ? OverlayTone.Accent : OverlayTone.Secondary));
        }

        if (IsReady && count >= group && _definition.SceneLabel?.Invoke(_points, args) is { } text)
        {
            var first = _points.Take(group).ToList();
            shapes.Add(new OverlayLabel(new PointD(first.Average(q => q.X), first.Average(q => q.Y)), text));
        }

        return new CanvasOverlayScene(shapes);
    }

    private void Clear()
    {
        _points.Clear();
        _dragIndex = -1;
        RaiseValueChanged();
        OnStateChanged();
    }

    private int FindNearest(PointD p, double radius)
    {
        int best = -1;
        double bestDistance = radius;
        for (int i = 0; i < _points.Count; i++)
        {
            double d = Math.Sqrt((_points[i].X - p.X) * (_points[i].X - p.X) + (_points[i].Y - p.Y) * (_points[i].Y - p.Y));
            if (d <= bestDistance)
            {
                best = i;
                bestDistance = d;
            }
        }
        return best;
    }

    private void OnStateChanged(bool stateChanged = true)
    {
        if (stateChanged)
        {
            OnPropertyChanged(nameof(StatusText));
            CommandManager.InvalidateRequerySuggested();
        }
        OverlayChanged?.Invoke(this, EventArgs.Empty);
    }
}
