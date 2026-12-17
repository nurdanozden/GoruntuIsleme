using System.Windows;
using System.Windows.Input;
using GoruntuIsleme.Models;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels;

/// <summary>
/// İşlenmiş görüntü üzerinde fareyle çizilen poligon seçimi (ROI).
/// Sol tık: köşe ekle · Sağ tık / çift tık: kapat · Esc: iptal.
/// </summary>
public sealed class RoiSelectionViewModel : ViewModelBase
{
    private readonly List<PointD> _vertices = [];
    private bool _isDrawing;
    private Point? _hoverPoint;
    private PolygonRegion? _region;
    private IReadOnlyList<Point> _displayVertices = [];

    public RoiSelectionViewModel()
    {
        StartCommand = new RelayCommand(Start);
        CloseCommand = new RelayCommand(() => TryClose(), () => _isDrawing && _vertices.Count >= 3);
        ClearCommand = new RelayCommand(Clear, () => _isDrawing || _vertices.Count > 0);
        CancelCommand = new RelayCommand(Clear, () => _isDrawing);
    }

    public ICommand StartCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand CancelCommand { get; }

    /// <summary>Seçim tamamlandığında veya temizlendiğinde tetiklenir.</summary>
    public event EventHandler? RegionChanged;

    public bool IsDrawing
    {
        get => _isDrawing;
        private set => SetProperty(ref _isDrawing, value);
    }

    public bool IsClosed => _region is not null;

    /// <summary>Kapalı poligon; çizim sürerken veya seçim yokken null.</summary>
    public PolygonRegion? Region => _region;

    /// <summary>Çizim katmanı için köşeler (görüntü piksel koordinatları). Her değişiklikte yeni liste.</summary>
    public IReadOnlyList<Point> DisplayVertices
    {
        get => _displayVertices;
        private set => SetProperty(ref _displayVertices, value);
    }

    /// <summary>Çizim sırasında imlecin konumu (son köşeden imlece kesikli önizleme çizgisi için).</summary>
    public Point? HoverPoint
    {
        get => _hoverPoint;
        private set => SetProperty(ref _hoverPoint, value);
    }

    public string StatusText => _isDrawing
        ? $"Çiziliyor · {_vertices.Count} köşe"
        : _region is not null ? $"Seçili · {_vertices.Count} köşe" : "Seçim yok";

    public void Start()
    {
        bool hadRegion = _region is not null;
        _vertices.Clear();
        _region = null;
        HoverPoint = null;
        IsDrawing = true;
        Refresh();
        if (hadRegion)
        {
            RegionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void AddVertex(double x, double y)
    {
        if (!_isDrawing)
        {
            return;
        }

        _vertices.Add(new PointD(x, y));
        Refresh();
    }

    public void UpdateHover(double x, double y)
    {
        if (_isDrawing)
        {
            HoverPoint = new Point(x, y);
        }
    }

    public void ClearHover() => HoverPoint = null;

    /// <summary>Çokgeni kapatır. En az 3 köşe yoksa false döner.</summary>
    public bool TryClose()
    {
        if (!_isDrawing || _vertices.Count < 3)
        {
            return false;
        }

        _region = new PolygonRegion(_vertices);
        IsDrawing = false;
        HoverPoint = null;
        Refresh();
        RegionChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Clear()
    {
        bool hadRegion = _region is not null;
        _vertices.Clear();
        _region = null;
        IsDrawing = false;
        HoverPoint = null;
        Refresh();
        if (hadRegion)
        {
            RegionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Refresh()
    {
        DisplayVertices = _vertices.Select(v => new Point(v.X, v.Y)).ToList();
        OnPropertiesChanged(nameof(IsClosed), nameof(Region), nameof(StatusText));
        CommandManager.InvalidateRequerySuggested();
    }
}
