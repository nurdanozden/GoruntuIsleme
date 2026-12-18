using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.Dialogs;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.Services.IO;
using GoruntuIsleme.ViewModels.Infrastructure;
using GoruntuIsleme.ViewModels.Tools;

namespace GoruntuIsleme.ViewModels;

/// <summary>
/// Ana pencere. Görüntü durumu üç katmanlıdır:
/// <list type="bullet">
/// <item><b>Orijinal</b>: yüklenen görüntü.</item>
/// <item><b>Mevcut</b> (<c>_current</c>): geçmişe yazılmış son işlenmiş durum; Geri Al/Yinele bunun üzerinde çalışır.</item>
/// <item><b>Önizleme</b> (<c>_preview</c>): canlı önizlemeli bir kartta sürgü oynatılınca mevcut duruma
/// uygulanmış geçici sonuç. Geçmişe yazılmaz; "Uygula" ile kalıcı olur, kart kapanınca kaybolur.</item>
/// </list>
/// İşlenmiş panel, histogram ve piksel müfettişi "gösterilen" görüntüyü (önizleme ?? mevcut) kullanır.
/// </summary>
public sealed class MainViewModel : ViewModelBase, IToolHost
{
    private const string AppTitle = "Görüntü İşleme";
    private const string OriginalStateName = "Orijinal";
    private const string EmptyValue = "—";

    private readonly IImageFileService _fileService;
    private readonly IDialogService _dialogService;
    private readonly ImageHistory _history = new(capacity: 20);
    private readonly LatestOnlyRunner _previewRunner = new();
    private readonly IImageProcessorService _processor;
    private readonly Dictionary<string, ParameterViewModel> _sharedParameters = [];

    // Süren fırça darbesi: çalışma kopyası, ekrandaki yazılabilir bitmap ve geçmiş adı.
    private BrushStroke? _stroke;
    private WriteableBitmap? _strokeBitmap;
    private string _strokeName = string.Empty;

    private ImageData? _originalData;
    private HistoryEntry? _current;
    private HistoryEntry? _preview;
    private ToolViewModel? _previewTool;
    private int _previewEpoch;
    private string? _filePath;

    private BitmapSource? _originalImage;
    private BitmapSource? _processedImage;
    private bool _isBusy;
    private string _statusMessage = "Başlamak için bir görüntü açın.";
    private ToolCategoryViewModel? _selectedCategory;
    private string _searchText = string.Empty;
    private IReadOnlyList<ToolViewModel> _visibleTools = [];
    private bool _isHistogramVisible = true;
    private CanvasOverlayScene? _canvasOverlay;
    private bool _isCanvasPicking;
    private (int Width, int Height)? _currentSize;

    public MainViewModel(
        IImageProcessorService imageProcessor,
        IImageFileService fileService,
        IDialogService dialogService)
    {
        _processor = imageProcessor ?? throw new ArgumentNullException(nameof(imageProcessor));
        _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));

        Roi = new RoiSelectionViewModel();
        Roi.RegionChanged += OnRoiRegionChanged;
        Inspector = new PixelInspectorViewModel();
        Histogram = new HistogramViewModel(imageProcessor);
        Histogram.Picked += OnHistogramPicked;
        Histogram.ChannelsChanged += (_, _) => UpdateHistogramMarkers();

        LoadImageCommand = new AsyncRelayCommand(LoadImageAsync, () => !IsBusy);
        SaveImageCommand = new AsyncRelayCommand(SaveImageAsync, () => CanProcess);
        HomeCommand = new RelayCommand(GoHome, () => HasImage && !IsBusy && _stroke is null);
        ResetCommand = new RelayCommand(Reset, () => CanProcess && !IsShowingOriginal);
        UndoCommand = new RelayCommand(Undo, () => CanProcess && _history.CanUndo);
        RedoCommand = new RelayCommand(Redo, () => CanProcess && _history.CanRedo);
        OriginalPointerCommand = new RelayCommand<ImagePointerInfo>(info => OnPointer(info, isProcessedPanel: false));
        ProcessedPointerCommand = new RelayCommand<ImagePointerInfo>(info => OnPointer(info, isProcessedPanel: true));
        CancelInteractionCommand = new RelayCommand(CancelInteraction);

        OpenPaletteCommand = new RelayCommand(() => _dialogService.ShowPalette());
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);
        Samples = SampleImages.Find().Select(s => new SampleViewModel(s.Name, new AsyncRelayCommand(
            () => LoadImageFromPathAsync(s.Path), () => !IsBusy))).ToList();

        Categories = OperationCatalog.Create(imageProcessor)
            .Select(category => new ToolCategoryViewModel(
                category.Title,
                category.Glyph,
                category.Tools.Select(tool => new ToolViewModel(tool, this)).ToList(),
                SelectCategory))
            .ToList();
        Categories[0].IsSelected = true;

        UpdateHistogramMarkers();
    }

    #region Komutlar ve alt ViewModel'ler

    public ICommand LoadImageCommand { get; }
    public ICommand SaveImageCommand { get; }

    /// <summary>Görüntüyü kapatıp açılış (karşılama) ekranına döner; yeni görüntü seçilebilir.</summary>
    public ICommand HomeCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }

    public ICommand OpenPaletteCommand { get; }
    public ICommand ClearSearchCommand { get; }

    /// <summary>Programla gelen örnek görüntüler.</summary>
    public IReadOnlyList<SampleViewModel> Samples { get; }
    public bool HasSamples => Samples.Count > 0;

    /// <summary>Panellerdeki fare hareketi/tıklaması (piksel müfettişi ve poligon çizimi).</summary>
    public ICommand OriginalPointerCommand { get; }
    public ICommand ProcessedPointerCommand { get; }

    /// <summary>Esc: poligon çizimini veya görüntü üzerindeki fare seçimini iptal eder.</summary>
    public ICommand CancelInteractionCommand { get; }

    public IReadOnlyList<ToolCategoryViewModel> Categories { get; } = [];

    public RoiSelectionViewModel Roi { get; }
    public PixelInspectorViewModel Inspector { get; }
    public HistogramViewModel Histogram { get; }

    #endregion

    #region Araç menüsü

    /// <summary>Seçili kategorinin araçları; arama yapılıyorsa tüm kategorilerden eşleşenler.</summary>
    public IReadOnlyList<ToolViewModel> VisibleTools
    {
        get => _visibleTools;
        private set
        {
            _visibleTools = value;
            if (ExpandedTool is { } open && !value.Contains(open))
            {
                open.IsExpanded = false; // görünmeyen kartın önizlemesi ekranda kalmasın
            }
            OnPropertiesChanged(nameof(VisibleTools), nameof(PanelTitle), nameof(IsSearchEmpty));
        }
    }

    public string PanelTitle => IsSearching ? "Arama sonuçları" : _selectedCategory?.Title ?? string.Empty;

    public bool IsSearching => !string.IsNullOrWhiteSpace(_searchText);

    public bool IsSearchEmpty => IsSearching && _visibleTools.Count == 0;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(IsSearching));
                RefreshVisibleTools();
            }
        }
    }

    private void SelectCategory(ToolCategoryViewModel category)
    {
        _selectedCategory = category;
        foreach (var other in Categories)
        {
            if (!ReferenceEquals(other, category))
            {
                other.IsSelected = false;
            }
        }

        if (IsSearching)
        {
            SearchText = string.Empty;
        }
        else
        {
            RefreshVisibleTools();
        }
    }

    private void RefreshVisibleTools()
    {
        string[] words = TurkishText.Fold(_searchText).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        VisibleTools = words.Length > 0
            ? Categories.SelectMany(c => c.Tools).Where(t => t.Matches(words)).ToList()
            : _selectedCategory?.Tools ?? [];
    }

    #endregion

    #region Bağlanabilir özellikler

    public bool IsHistogramVisible
    {
        get => _isHistogramVisible;
        set => SetProperty(ref _isHistogramVisible, value);
    }

    public BitmapSource? OriginalImage
    {
        get => _originalImage;
        private set => SetProperty(ref _originalImage, value);
    }

    /// <summary>İşlenmiş panelde gösterilen görüntü (önizleme varsa önizleme).</summary>
    public BitmapSource? ProcessedImage
    {
        get => _processedImage;
        private set => SetProperty(ref _processedImage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool HasImage => _originalData is not null;

    public string WindowTitle => _filePath is null ? AppTitle : $"{Path.GetFileName(_filePath)} — {AppTitle}";

    public string FileName => _filePath is null ? string.Empty : Path.GetFileName(_filePath);

    public string OriginalSizeText => FormatSize(_originalData);

    /// <summary>Durum çubuğunda gösterilen, işlenmiş görüntünün mevcut boyutu.</summary>
    public string ImageSizeText => DisplayedImage is { } image ? FormatSize(image) : EmptyValue;

    /// <summary>İşlenmiş panel başlığındaki rozet: son işlem veya önizleme.</summary>
    public string? CurrentStateName => _preview is not null
        ? $"Önizleme: {_preview.OperationName}"
        : _current?.OperationName;

    /// <summary>İşlenmiş görüntü üzerine çizilen geometrik etkileşim önizlemesi (açık kartın fare seçimi).</summary>
    public CanvasOverlayScene? CanvasOverlay
    {
        get => _canvasOverlay;
        private set => SetProperty(ref _canvasOverlay, value);
    }

    /// <summary>Açık kartta fareyle seçim modu etkin (imleç artı olur).</summary>
    public bool IsCanvasPicking
    {
        get => _isCanvasPicking;
        private set => SetProperty(ref _isCanvasPicking, value);
    }

    #endregion

    private bool CanProcess => !IsBusy && _current is not null && _stroke is null;

    private bool IsShowingOriginal => _current is not null && ReferenceEquals(_current.Image, _originalData);

    private ImageData? DisplayedImage => (_preview ?? _current)?.Image;

    private ToolViewModel? ExpandedTool => Categories.SelectMany(c => c.Tools).FirstOrDefault(t => t.IsExpanded);

    public bool CanOpenFile(string path) => _fileService.IsSupported(path);

    #region IToolHost

    bool IToolHost.CanApply => CanProcess;

    bool IToolHost.CanGenerate => !IsBusy && _stroke is null;

    Task IToolHost.ApplyAsync(ToolOperation operation) => ApplyOperationAsync(operation);

    void IToolHost.OnToolExpansionChanged(ToolViewModel tool)
    {
        // Bölge (poligon) seçimi yalnızca bölge kullanan kart açıkken anlamlıdır: o kart kapanınca
        // ya da bölge kullanmayan bir kart açılınca ekranda işaretli kalmasın.
        bool usesRegion = tool.Parameters.OfType<RegionParameterViewModel>().Any();
        if (tool.IsExpanded != usesRegion)
        {
            Roi.Clear();
        }

        if (tool.IsExpanded)
        {
            if (!_visibleTools.Contains(tool))
            {
                Categories.First(c => c.Tools.Contains(tool)).IsSelected = true;
            }

            // Akordeon: aynı anda tek kart açık (kapanan kartların önizlemesi de iptal olur).
            foreach (var other in Categories.SelectMany(c => c.Tools))
            {
                if (!ReferenceEquals(other, tool))
                {
                    other.IsExpanded = false;
                }
            }
        }
        else if (ReferenceEquals(tool, _previewTool))
        {
            CancelPreview();
        }

        UpdateHistogramMarkers();
        RefreshCanvasOverlay();
    }

    void IToolHost.OnToolParametersChanged(ToolViewModel tool)
    {
        if (tool.IsExpanded)
        {
            UpdateHistogramMarkers();
            RefreshCanvasOverlay();
        }
        RequestPreview(tool);
    }

    void IToolHost.OnToolOverlayChanged(ToolViewModel tool)
    {
        if (tool.IsPicking && Roi.IsDrawing)
        {
            Roi.Clear(); // aynı anda tek fare etkileşimi
        }
        if (tool.IsPreviewHidden && ReferenceEquals(tool, _previewTool))
        {
            CancelPreview();
        }
        RefreshCanvasOverlay();
    }

    Rgb? IToolHost.PickColor(Rgb initial) => _dialogService.PickColor(initial);

    bool IToolHost.Confirm(string title, string message) => _dialogService.Confirm(title, message);

    (byte R, byte G, byte B)? IToolHost.SampleColor(PointD point)
    {
        int cx = (int)Math.Floor(point.X), cy = (int)Math.Floor(point.Y);
        if (_current?.Image is not { } image || cx < 0 || cy < 0 || cx >= image.Width || cy >= image.Height)
        {
            return null;
        }

        int r = 0, g = 0, b = 0, n = 0;
        for (int y = Math.Max(0, cy - 1); y <= Math.Min(image.Height - 1, cy + 1); y++)
        {
            for (int x = Math.Max(0, cx - 1); x <= Math.Min(image.Width - 1, cx + 1); x++)
            {
                int i = y * image.Stride + x * ImageData.BytesPerPixel;
                if (image.Pixels[i + 3] == 0) continue;
                b += image.Pixels[i];
                g += image.Pixels[i + 1];
                r += image.Pixels[i + 2];
                n++;
            }
        }
        return n == 0 ? null : ((byte)((r + n / 2) / n), (byte)((g + n / 2) / n), (byte)((b + n / 2) / n));
    }

    async Task<LoadedImage?> IToolHost.LoadImageFileAsync(string title)
    {
        if (IsBusy || _dialogService.ShowOpenFileDialog(title, _fileService.OpenFilter, Path.GetDirectoryName(_filePath)) is not { } path)
        {
            return null;
        }

        var fileName = Path.GetFileName(path);
        IsBusy = true;
        StatusMessage = $"{fileName} yükleniyor…";
        try
        {
            var (image, elapsed) = await Task.Run(() => Measure(() => _fileService.Load(path)));
            StatusMessage = $"{fileName} yüklendi · {FormatSize(image)} · {FormatDuration(elapsed)}";
            return new LoadedImage(fileName, image);
        }
        catch (Exception ex)
        {
            StatusMessage = "Görüntü açılamadı.";
            _dialogService.ShowError("Görüntü açılamadı", $"\"{fileName}\" açılamadı.\n\n{ex.Message}");
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    ParameterViewModel IToolHost.CreateParameter(OperationParameter parameter)
    {
        if (!parameter.IsShared)
        {
            return ParameterViewModel.Create(parameter, Roi);
        }

        if (!_sharedParameters.TryGetValue(parameter.Key, out var shared))
        {
            shared = ParameterViewModel.Create(parameter, Roi);
            _sharedParameters[parameter.Key] = shared;
        }
        return shared;
    }

    #endregion

    #region Blur fırçası

    bool IToolHost.BeginBrushStroke(BrushOptions options, string historyName, PointD start)
    {
        if (_current is null || IsBusy || _stroke is not null)
        {
            return false;
        }

        // Darbe süresince önizleme olmaz: fırça daima geçmişteki mevcut görüntünün üzerine boyar.
        InvalidatePreviewJobs();
        _preview = null;
        _previewTool = null;

        try
        {
            _stroke = _processor.BeginBrush(_current.Image, options);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Fırça başlatılamadı: {ex.Message}";
            return false;
        }

        _strokeName = historyName;
        var image = _current.Image;
        _strokeBitmap = new WriteableBitmap(image.Width, image.Height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null);
        _strokeBitmap.WritePixels(new System.Windows.Int32Rect(0, 0, image.Width, image.Height), image.Pixels, image.Stride, 0);
        ProcessedImage = _strokeBitmap;
        OnPropertiesChanged(nameof(CurrentStateName));
        CommandManager.InvalidateRequerySuggested();

        PaintStroke(start);
        return true;
    }

    void IToolHost.ContinueBrushStroke(PointD point, bool straightLine)
    {
        if (_stroke is not null)
        {
            PaintStroke(point, straightLine);
        }
    }

    async Task<(T Result, TimeSpan Elapsed, string Size)?> IToolHost.AnalyzeAsync<T>(string name, Func<ImageData, T> work)
    {
        if (!CanProcess || _current is null)
        {
            return null;
        }

        var input = _current.Image;
        IsBusy = true;
        StatusMessage = $"{name} hesaplanıyor…";
        try
        {
            var (result, elapsed) = await Task.Run(() => Measure(() => work(input)));
            StatusMessage = $"{name} hesaplandı · {FormatDuration(elapsed)}";
            return (result, elapsed, FormatSize(input));
        }
        catch (Exception ex)
        {
            StatusMessage = $"{name} başarısız oldu.";
            _dialogService.ShowError("Ölçüm başarısız", $"{name} hesaplanırken hata oluştu.\n\n{ex.Message}");
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    void IToolHost.EndBrushStroke()
    {
        if (_stroke is not { } stroke || _current is null)
        {
            return;
        }

        _stroke = null;
        _strokeBitmap = null;

        if (stroke.DabCount == 0)
        {
            ShowDisplayedImage();
            CommandManager.InvalidateRequerySuggested();
            return;
        }

        var before = _current;
        _history.Push(before);
        SetCurrent(new HistoryEntry(_strokeName, stroke.Result));
        StatusMessage = $"{_strokeName} uygulandı · {FormatDuration(stroke.Elapsed)}";
    }

    /// <summary>Fırçayı noktaya götürür ve yalnızca değişen dikdörtgeni ekrandaki bitmap'e yazar.</summary>
    private void PaintStroke(PointD point, bool straightLine = false)
    {
        if (_stroke is not { } stroke || _strokeBitmap is null)
        {
            return;
        }

        PixelRect dirty;
        try
        {
            dirty = straightLine ? stroke.LineTo(point) : stroke.StrokeTo(point);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Fırça uygulanamadı: {ex.Message}";
            return;
        }

        if (dirty.IsEmpty)
        {
            return;
        }

        var result = stroke.Result;
        _strokeBitmap.WritePixels(
            new System.Windows.Int32Rect(dirty.X, dirty.Y, dirty.Width, dirty.Height),
            result.Pixels, result.Stride, dirty.Y * result.Stride + dirty.X * ImageData.BytesPerPixel);
        StatusMessage = "Boyanıyor… Fareyi bırakınca kaydedilir.";
    }

    #endregion

    #region Görsel yükleme / kaydetme

    private async Task LoadImageAsync()
    {
        var path = _dialogService.ShowOpenFileDialog("Görüntü Aç", _fileService.OpenFilter);
        if (path is not null)
        {
            await LoadImageFromPathAsync(path);
        }
    }

    /// <summary>Dosya iletişim kutusu, sürükle-bırak veya komut satırı argümanından görsel yükler.</summary>
    public async Task LoadImageFromPathAsync(string path)
    {
        if (IsBusy)
        {
            return;
        }

        var fileName = Path.GetFileName(path);
        IsBusy = true;
        StatusMessage = $"{fileName} yükleniyor…";

        try
        {
            var (data, elapsed) = await Task.Run(() => Measure(() => _fileService.Load(path)));

            _originalData = data;
            _filePath = path;
            _history.Clear();
            _currentSize = null; // yeni görsel: tüm fare seçimleri sıfırlanır
            Roi.Clear();
            Inspector.Clear();
            OriginalImage = BitmapConverter.ToBitmapSource(data);
            Histogram.SetOriginalImage(data);
            SetCurrent(new HistoryEntry(OriginalStateName, data));

            StatusMessage = $"{fileName} yüklendi · {FormatDuration(elapsed)}";
            OnPropertiesChanged(nameof(HasImage), nameof(WindowTitle), nameof(FileName), nameof(OriginalSizeText));
        }
        catch (Exception ex)
        {
            StatusMessage = "Görüntü açılamadı.";
            _dialogService.ShowError("Görüntü açılamadı", $"\"{fileName}\" açılamadı.\n\n{ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SaveImageAsync()
    {
        if (_current is null)
        {
            return;
        }

        var baseName = _filePath is null ? "goruntu" : Path.GetFileNameWithoutExtension(_filePath);
        var path = _dialogService.ShowSaveFileDialog("Görüntüyü Kaydet", _fileService.SaveFilter, $"{baseName}_islenmis.png");
        if (path is null)
        {
            return;
        }

        // Önizleme geçicidir; kaydedilen her zaman geçmişteki mevcut durumdur.
        var image = _current.Image;
        IsBusy = true;
        StatusMessage = "Kaydediliyor…";

        try
        {
            await Task.Run(() => _fileService.Save(image, path));
            StatusMessage = _preview is null
                ? $"Kaydedildi: {path}"
                : $"Kaydedildi. Ekrandaki önizleme uygulanmadığı için dosyaya girmedi: {path}";
        }
        catch (Exception ex)
        {
            StatusMessage = "Görüntü kaydedilemedi.";
            _dialogService.ShowError("Görüntü kaydedilemedi", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    #endregion

    #region İşlemler, geçmiş ve canlı önizleme

    /// <summary>
    /// Algoritmayı mevcut görüntüye arka planda uygular, süresini ölçer, önceki durumu Geri Al
    /// geçmişine ekler ve durum çubuğunu (boyut, son işlem, süre) günceller.
    /// </summary>
    private async Task ApplyOperationAsync(ToolOperation operation)
    {
        var (historyName, apply, showResult) = operation;
        if (IsBusy || (_current is null && !operation.WorksWithoutImage))
        {
            return;
        }

        // Yarıda kalan önizleme hesaplarını geçersiz kıl; ekrandaki önizleme sonuç gelene kadar kalır.
        InvalidatePreviewJobs();

        // Görüntü yokken (matristen üretme) algoritma 1×1 yer tutucu girdiyle çağrılır; girdiyi kullanmaz.
        bool generating = _current is null;
        var input = _current?.Image ?? new ImageData(1, 1, new byte[ImageData.BytesPerPixel]);
        IsBusy = true;
        StatusMessage = $"{historyName} uygulanıyor…";

        try
        {
            var (output, elapsed) = await Task.Run(() => Measure(() => apply(input)));

            if (generating)
            {
                // Üretilen görüntü yeni "orijinal" olur.
                _originalData = output;
                _filePath = null;
                _history.Clear();
                _currentSize = null;
                Roi.Clear();
                Inspector.Clear();
                OriginalImage = BitmapConverter.ToBitmapSource(output);
                Histogram.SetOriginalImage(output);
                SetCurrent(new HistoryEntry(OriginalStateName, output));
                OnPropertiesChanged(nameof(HasImage), nameof(WindowTitle), nameof(FileName), nameof(OriginalSizeText));
                showResult?.Invoke(FormatDuration(elapsed));
                StatusMessage = $"{historyName} oluşturuldu · {FormatSize(output)} · {FormatDuration(elapsed)}";
                return;
            }

            _history.Push(_current!);
            SetCurrent(new HistoryEntry(historyName, output));
            showResult?.Invoke(FormatDuration(elapsed));
            StatusMessage = input.Width == output.Width && input.Height == output.Height
                ? $"{historyName} uygulandı · {FormatDuration(elapsed)}"
                : $"{historyName} uygulandı · {FormatSize(input)} → {FormatSize(output)} · {FormatDuration(elapsed)}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"{historyName} başarısız oldu.";
            _dialogService.ShowError("İşlem başarısız", $"{historyName} uygulanırken hata oluştu.\n\n{ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Canlı önizleme: kart açıksa ve parametreler hazırsa, kartın işlemini mevcut görüntüye uygular
    /// ve sonucu geçmişe yazmadan gösterir. Sürgü sürüklenirken yalnızca en güncel değer hesaplanır.
    /// </summary>
    private void RequestPreview(ToolViewModel tool)
    {
        if (!tool.SupportsLivePreview || !tool.IsExpanded || tool.IsPreviewHidden || _current is null || _stroke is not null)
        {
            return;
        }

        if (!tool.CanPreview)
        {
            if (ReferenceEquals(tool, _previewTool))
            {
                CancelPreview();
            }
            return;
        }

        _previewTool = tool;
        int epoch = _previewEpoch;

        _previewRunner.Post(async () =>
        {
            if (epoch != _previewEpoch || _current is null || IsBusy || !tool.CanPreview)
            {
                return;
            }

            var input = _current.Image;
            var (name, apply, showResult) = tool.CreatePreviewOperation();
            try
            {
                var (output, elapsed) = await Task.Run(() => Measure(() => apply(input)));
                if (epoch != _previewEpoch || !ReferenceEquals(input, _current?.Image))
                {
                    return; // bu arada iptal edildi veya mevcut görüntü değişti
                }

                _preview = new HistoryEntry(name, output);
                ShowDisplayedImage();
                showResult?.Invoke(FormatDuration(elapsed));
                StatusMessage = $"Önizleme · {FormatDuration(elapsed)}. Kalıcı olması için karttaki renkli butona basın.";
            }
            catch (Exception ex) when (epoch == _previewEpoch)
            {
                StatusMessage = $"Önizleme hesaplanamadı: {ex.Message}";
            }
        });
    }

    private void InvalidatePreviewJobs()
    {
        _previewEpoch++;
        _previewRunner.CancelPending();
    }

    private void CancelPreview()
    {
        InvalidatePreviewJobs();
        _previewTool?.ClearResults();
        _previewTool = null;
        if (_preview is not null)
        {
            _preview = null;
            ShowDisplayedImage();
            StatusMessage = "Önizleme kapatıldı (uygulanmadı).";
        }
    }

    /// <summary>Açık görüntüyü kapatır ve karşılama ekranına döner. İşlem yapılmışsa önce sorar.</summary>
    private void GoHome()
    {
        if (!HasImage || IsBusy)
        {
            return;
        }

        if (_history.CanUndo && !_dialogService.Confirm("Ana ekrana dön",
                "Bu görüntü üzerindeki işlemler kaydedilmedi ve kaybolacak.\n\nAna ekrana dönmek istiyor musunuz?"))
        {
            return;
        }

        CancelPreview();
        CancelInteraction();
        Roi.Clear();
        Inspector.Clear();
        _history.Clear();
        _current = null;
        _preview = null;
        _originalData = null;
        _filePath = null;
        _currentSize = null;
        OriginalImage = null;
        ProcessedImage = null;
        Histogram.SetOriginalImage(null);
        Histogram.SetProcessedImage(null);
        foreach (var tool in Categories.SelectMany(c => c.Tools))
        {
            tool.ClearResults();
        }

        RefreshCanvasOverlay();
        OnPropertiesChanged(nameof(HasImage), nameof(WindowTitle), nameof(FileName), nameof(OriginalSizeText),
            nameof(CurrentStateName), nameof(ImageSizeText));
        StatusMessage = "Ana ekran. Bir görüntü açın veya örnek seçin.";
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Orijinal görüntüye döner. Sıfırlama da geçmişe yazılır, yani Geri Al ile geri alınabilir.</summary>
    private void Reset()
    {
        if (_current is null || _originalData is null)
        {
            return;
        }

        _history.Push(_current);
        SetCurrent(new HistoryEntry(OriginalStateName, _originalData));
        StatusMessage = "Orijinal görüntüye dönüldü.";
    }

    private void Undo()
    {
        if (_current is null || _history.Undo(_current) is not { } previous)
        {
            return;
        }

        var undone = _current.OperationName;
        SetCurrent(previous);
        StatusMessage = $"Geri alındı: {undone}";
    }

    private void Redo()
    {
        if (_current is null || _history.Redo(_current) is not { } next)
        {
            return;
        }

        SetCurrent(next);
        StatusMessage = $"Yinelendi: {next.OperationName}";
    }

    /// <summary>Mevcut durumu değiştirir; varsa önizleme atılır.</summary>
    private void SetCurrent(HistoryEntry entry)
    {
        _current = entry;
        var size = (entry.Image.Width, entry.Image.Height);
        if (_currentSize != size)
        {
            // Boyut değişti (kırpma, ölçekleme, döndürme… veya geri alma): geçersiz kalan fare seçimleri temizlenir.
            _currentSize = size;
            foreach (var tool in Categories.SelectMany(c => c.Tools))
            {
                tool.CanvasInteraction?.OnImageSizeChanged();
            }
        }

        InvalidatePreviewJobs();
        _preview = null;
        _previewTool = null;
        foreach (var tool in Categories.SelectMany(c => c.Tools))
        {
            tool.ClearResults(); // sayım sonuçları önceki görüntüye aitti
        }
        ShowDisplayedImage();
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>İşlenmiş paneli, histogramı ve boyut bilgisini gösterilen görüntüye göre yeniler.</summary>
    private void ShowDisplayedImage()
    {
        var shown = DisplayedImage;
        ProcessedImage = shown is null
            ? null
            : ReferenceEquals(shown, _originalData) ? OriginalImage : BitmapConverter.ToBitmapSource(shown);

        Histogram.SetProcessedImage(shown);
        OnPropertiesChanged(nameof(CurrentStateName), nameof(ImageSizeText));
        RefreshCanvasOverlay();
    }

    /// <summary>Açık kartın fare seçimi önizlemesini gösterilen görüntünün boyutuyla yeniden üretir.</summary>
    private void RefreshCanvasOverlay()
    {
        var tool = ExpandedTool;
        var image = DisplayedImage;
        CanvasOverlay = tool is not null && image is not null ? tool.GetOverlayScene(image.Width, image.Height) : null;
        IsCanvasPicking = tool?.IsPicking == true && image is not null;
    }

    #endregion

    #region Piksel müfettişi, poligon çizimi, histogram etkileşimi

    private void OnPointer(ImagePointerInfo info, bool isProcessedPanel)
    {
        var image = isProcessedPanel ? DisplayedImage : _originalData;
        if (image is null)
        {
            return;
        }

        if (info.Action == ImagePointerAction.Leave)
        {
            Inspector.Clear();
            if (isProcessedPanel)
            {
                Roi.ClearHover();
                ExpandedTool?.HandlePointer(info, image.Width, image.Height);
            }
            return;
        }

        int px = (int)Math.Floor(info.X);
        int py = (int)Math.Floor(info.Y);
        if (px >= 0 && py >= 0 && px < image.Width && py < image.Height)
        {
            Inspector.Show(image, px, py);
        }
        else
        {
            Inspector.Clear();
        }

        if (!isProcessedPanel)
        {
            return;
        }

        // Geometrik araçların fare seçimi (taşıma, eksen, kırpma, döndürme merkezi).
        if (!Roi.IsDrawing)
        {
            ExpandedTool?.HandlePointer(info, image.Width, image.Height);
            return;
        }

        // Köşeler görüntü sınırları içine sıkıştırılır.
        double x = Math.Clamp(info.X, 0, image.Width);
        double y = Math.Clamp(info.Y, 0, image.Height);
        switch (info.Action)
        {
            case ImagePointerAction.Move:
                Roi.UpdateHover(x, y);
                break;
            case ImagePointerAction.LeftDown:
                Roi.AddVertex(x, y);
                StatusMessage = "Köşe eklendi. Bitirmek için sağ tıklayın veya çift tıklayın, vazgeçmek için Esc.";
                break;
            case ImagePointerAction.RightDown:
            case ImagePointerAction.DoubleClick:
                if (!Roi.TryClose())
                {
                    StatusMessage = "Bölgeyi tamamlamak için en az 3 köşe gerekli.";
                }
                break;
        }
    }

    private void CancelInteraction()
    {
        if (Roi.IsDrawing)
        {
            Roi.Clear();
            StatusMessage = "Bölge çizimi iptal edildi.";
        }
        else if (ExpandedTool?.CanvasInteraction is { } pick && pick.Cancel())
        {
            StatusMessage = pick.IsArmed ? "Seçim iptal edildi." : "Fareyle seçim modu kapatıldı.";
        }
    }

    private void OnRoiRegionChanged(object? sender, EventArgs e)
    {
        StatusMessage = Roi.Region is { } region
            ? $"Bölge seçildi ({region.Vertices.Count} köşe)."
            : "Bölge seçimi temizlendi.";
    }

    private void OnHistogramPicked(object? sender, HistogramPick pick)
    {
        if (ExpandedTool is { HasHistogramRanges: true } tool &&
            tool.PickFromHistogram(pick.Value, pick.IsLow, Histogram.IsChannelShown))
        {
            StatusMessage = $"{tool.Name}: {(pick.IsLow ? "alt" : "üst")} sınır = {pick.Value}";
        }
        else
        {
            StatusMessage = "Histogramdan sınır seçmek için Işık menüsündeki Kontrast Germe kartını açın.";
        }
    }

    private void UpdateHistogramMarkers()
    {
        var tool = ExpandedTool;
        Histogram.Markers = tool?.GetHistogramMarkers() ?? Array.Empty<HistogramMarker>();
        Histogram.HintText = tool is { HasHistogramRanges: true }
            ? "Sol tık: alt sınır · Sağ tık: üst sınır"
            : string.Empty;
    }

    #endregion

    #region Yardımcılar

    private static (T Result, TimeSpan Elapsed) Measure<T>(Func<T> work)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = work();
        stopwatch.Stop();
        return (result, stopwatch.Elapsed);
    }

    private static string FormatSize(ImageData? image) =>
        image is null ? EmptyValue : $"{image.Width} × {image.Height} px";

    private static string FormatDuration(TimeSpan duration)
    {
        double ms = duration.TotalMilliseconds;
        return ms.ToString(ms < 10 ? "0.00" : "0.0", CultureInfo.CurrentCulture) + " ms";
    }

    #endregion
}
