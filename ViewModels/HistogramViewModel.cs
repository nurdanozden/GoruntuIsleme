using System.Windows.Input;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels;

/// <summary>Histogram grafiğinde dikey çizgiyle gösterilen sınır.</summary>
public sealed record HistogramMarker(int Value, HistogramChannel Channel, string Label, bool IsLow);

/// <summary>Histogram grafiğine yapılan tıklama: sol tık alt sınır, sağ tık üst sınır.</summary>
public sealed record HistogramPick(int Value, bool IsLow);

/// <summary>
/// Histogram paneli: kaynak (işlenmiş/orijinal), görünür kanallar, sınır çizgileri.
/// Histogramlar arka planda hesaplanır; hızlı ardışık değişikliklerde yalnızca en güncel görüntü işlenir.
/// </summary>
public sealed class HistogramViewModel : ViewModelBase
{
    private readonly IImageProcessorService _processor;
    private readonly LatestOnlyRunner _processedRunner = new();
    private readonly LatestOnlyRunner _originalRunner = new();

    private ImageData? _processedImage;
    private ImageData? _originalImage;
    private HistogramData? _processed;
    private HistogramData? _original;

    private bool _isProcessedSource = true;
    private bool _showGray = true;
    private bool _showRed;
    private bool _showGreen;
    private bool _showBlue;
    private bool _useLogScale;
    private IReadOnlyList<HistogramMarker> _markers = [];
    private string _hintText = string.Empty;

    public HistogramViewModel(IImageProcessorService processor)
    {
        _processor = processor;
        PickCommand = new RelayCommand<HistogramPick>(pick => Picked?.Invoke(this, pick));
    }

    /// <summary>Grafiğe tıklanınca (sol: alt sınır, sağ: üst sınır).</summary>
    public event EventHandler<HistogramPick>? Picked;

    /// <summary>Görünür kanallar değişince (sınır seçiminin hedef kanalları buna bağlı).</summary>
    public event EventHandler? ChannelsChanged;

    public ICommand PickCommand { get; }

    public HistogramData? Data => _isProcessedSource ? _processed : _original;

    public bool IsProcessedSource
    {
        get => _isProcessedSource;
        set
        {
            if (value && SetProperty(ref _isProcessedSource, true))
            {
                OnSourceChanged();
            }
        }
    }

    public bool IsOriginalSource
    {
        get => !_isProcessedSource;
        set
        {
            if (value && _isProcessedSource)
            {
                _isProcessedSource = false;
                OnPropertyChanged(nameof(IsProcessedSource));
                OnSourceChanged();
            }
        }
    }

    public bool ShowGray { get => _showGray; set => SetChannel(ref _showGray, value); }
    public bool ShowRed { get => _showRed; set => SetChannel(ref _showRed, value); }
    public bool ShowGreen { get => _showGreen; set => SetChannel(ref _showGreen, value); }
    public bool ShowBlue { get => _showBlue; set => SetChannel(ref _showBlue, value); }

    public bool UseLogScale
    {
        get => _useLogScale;
        set => SetProperty(ref _useLogScale, value);
    }

    public IReadOnlyList<HistogramMarker> Markers
    {
        get => _markers;
        set => SetProperty(ref _markers, value);
    }

    public string HintText
    {
        get => _hintText;
        set => SetProperty(ref _hintText, value);
    }

    /// <summary>İlk görünür kanalın istatistikleri (görünür kanal yoksa gri).</summary>
    public string StatsText
    {
        get
        {
            if (Data is not { } data)
            {
                return string.Empty;
            }

            var channel = new[] { HistogramChannel.Luminance, HistogramChannel.Red, HistogramChannel.Green, HistogramChannel.Blue }
                .FirstOrDefault(IsChannelShown, HistogramChannel.Luminance);
            var stats = data.GetStats(channel);
            return $"{ChannelName(channel)} · min {stats.Min} · max {stats.Max} · ortalama {stats.Mean:0.0}";
        }
    }

    public bool IsChannelShown(HistogramChannel channel) => channel switch
    {
        HistogramChannel.Luminance => _showGray,
        HistogramChannel.Red => _showRed,
        HistogramChannel.Green => _showGreen,
        HistogramChannel.Blue => _showBlue,
        _ => false,
    };

    public static string ChannelName(HistogramChannel channel) => channel switch
    {
        HistogramChannel.Luminance => "Gri",
        HistogramChannel.Red => "R",
        HistogramChannel.Green => "G",
        HistogramChannel.Blue => "B",
        _ => channel.ToString(),
    };

    /// <summary>İşlenmiş panelde gösterilen görüntü (önizleme dahil) değiştiğinde çağrılır.</summary>
    public void SetProcessedImage(ImageData? image)
    {
        if (ReferenceEquals(image, _processedImage))
        {
            return;
        }

        _processedImage = image;
        if (image is null)
        {
            _processed = null;
            OnDataChanged(processed: true);
            return;
        }

        _processedRunner.Post(async () =>
        {
            var target = _processedImage;
            if (target is null)
            {
                return;
            }

            var data = await Task.Run(() => _processor.ComputeHistogram(target));
            if (ReferenceEquals(target, _processedImage))
            {
                _processed = data;
                OnDataChanged(processed: true);
            }
        });
    }

    public void SetOriginalImage(ImageData? image)
    {
        if (ReferenceEquals(image, _originalImage))
        {
            return;
        }

        _originalImage = image;
        if (image is null)
        {
            _original = null;
            OnDataChanged(processed: false);
            return;
        }

        _originalRunner.Post(async () =>
        {
            var target = _originalImage;
            if (target is null)
            {
                return;
            }

            var data = await Task.Run(() => _processor.ComputeHistogram(target));
            if (ReferenceEquals(target, _originalImage))
            {
                _original = data;
                OnDataChanged(processed: false);
            }
        });
    }

    private void SetChannel(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetProperty(ref field, value, name))
        {
            OnPropertyChanged(nameof(StatsText));
            ChannelsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnSourceChanged()
    {
        OnPropertiesChanged(nameof(IsOriginalSource), nameof(Data), nameof(StatsText));
    }

    private void OnDataChanged(bool processed)
    {
        if (processed == _isProcessedSource)
        {
            OnPropertiesChanged(nameof(Data), nameof(StatsText));
        }
    }
}
