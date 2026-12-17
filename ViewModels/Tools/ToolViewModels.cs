using System.Windows.Input;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>Parametreleri sabitlenmiş, uygulanmaya hazır işlem.</summary>
/// <param name="Name">Geçmiş ve durum çubuğu adı.</param>
/// <param name="Apply">Algoritma; arka plan iş parçacığında çağrılır.</param>
/// <param name="ShowResult">
/// Çıktı ekrana geldikten sonra UI iş parçacığında, süre metniyle çağrılır: işlemin sayısal sonucunu karta yazar.
/// </param>
public sealed record ToolOperation(string Name, Func<ImageData, ImageData> Apply, Action<string>? ShowResult = null);

/// <summary>Araç kartlarının ana ViewModel'den ihtiyaç duyduğu hizmetler.</summary>
public interface IToolHost
{
    /// <summary>Poligon seçimi (ROI) parametreleri için paylaşılan seçim.</summary>
    RoiSelectionViewModel Roi { get; }

    /// <summary>Görsel yüklü ve meşgul değilken true.</summary>
    bool CanApply { get; }

    /// <summary>İşlemi uygular, geçmişe ekler, durum çubuğunu günceller.</summary>
    Task ApplyAsync(ToolOperation operation);

    void OnToolExpansionChanged(ToolViewModel tool);

    void OnToolParametersChanged(ToolViewModel tool);

    /// <summary>Kartın görüntü üzerindeki etkileşim önizlemesi (fare seçimi) değişti.</summary>
    void OnToolOverlayChanged(ToolViewModel tool);

    /// <summary>Evet/Hayır onayı ister.</summary>
    bool Confirm(string title, string message);

    /// <summary>
    /// Parametre arayüz nesnesini oluşturur. <see cref="OperationParameter.IsShared"/> olanlar araçlar arasında
    /// tek bir örnek olarak paylaşılır.
    /// </summary>
    ParameterViewModel CreateParameter(OperationParameter parameter);

    /// <summary>Mevcut görüntü üzerinde bir fırça darbesi başlatır (meşgulse veya görsel yoksa false).</summary>
    bool BeginBrushStroke(BrushOptions options, string historyName, PointD start);

    /// <param name="straightLine">true: darbe ilk noktadan bu noktaya tek doğru parçası olarak yeniden çizilir.</param>
    void ContinueBrushStroke(PointD point, bool straightLine);

    /// <summary>Darbeyi bitirir ve tek bir işlem olarak geçmişe yazar.</summary>
    void EndBrushStroke();

    /// <summary>
    /// Görüntüyü değiştirmeyen bir ölçümü mevcut görüntü üzerinde arka planda çalıştırır; süreyi durum çubuğuna
    /// yazar, geçmişe kayıt eklemez. Görsel yoksa, meşgulse veya hata olursa null döner.
    /// </summary>
    Task<(T Result, TimeSpan Elapsed, string Size)?> AnalyzeAsync<T>(string name, Func<ImageData, T> work) where T : class;

    /// <summary>
    /// Geçmişteki mevcut görüntüden (önizlemeden değil) noktanın 3×3 ortalama rengi; nokta dışarıdaysa veya
    /// saydamsa null.
    /// </summary>
    (byte R, byte G, byte B)? SampleColor(PointD point);

    /// <summary>Dosya seçtirip ikinci bir görüntü yükler; vazgeçilirse veya okunamazsa null.</summary>
    Task<LoadedImage?> LoadImageFileAsync(string title);
}

public sealed class ToolCategoryViewModel(string title, IReadOnlyList<ToolViewModel> tools)
{
    public string Title { get; } = title;
    public IReadOnlyList<ToolViewModel> Tools { get; } = tools;
}

/// <summary>Sol paneldeki açılır araç kartı.</summary>
public sealed class ToolViewModel : ViewModelBase
{
    private readonly ImageTool _tool;
    private readonly IToolHost _host;
    private readonly Dictionary<string, ParameterViewModel> _parametersByKey;
    private readonly CanvasPickParameterViewModel? _canvasPick;
    private bool _isExpanded;

    public ToolViewModel(ImageTool tool, IToolHost host)
    {
        _tool = tool;
        _host = host;

        Parameters = tool.Parameters.Select(host.CreateParameter).ToList();
        _parametersByKey = Parameters.ToDictionary(p => p.Key);
        foreach (var parameter in Parameters)
        {
            parameter.ValueChanged += OnParameterValueChanged;
        }

        Actions = tool.Actions
            .Select(action => new ToolActionViewModel(
                action.Label,
                action.ToolTip,
                new AsyncRelayCommand(
                    () => host.ApplyAsync(CreateOperation(action)),
                    () => host.CanApply && CanRun(action))))
            .ToList();
        ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded);

        CanvasInteraction = Parameters.OfType<ICanvasInteraction>().FirstOrDefault();
        if (CanvasInteraction is { } interaction)
        {
            interaction.OverlayChanged += (_, _) => _host.OnToolOverlayChanged(this);
        }

        _canvasPick = CanvasInteraction as CanvasPickParameterViewModel;
        if (_canvasPick is { } pick)
        {
            pick.WriteBackRequested += (_, values) => ApplyWriteBack(values);
            pick.Completed += OnCanvasPickCompleted;
        }

        foreach (var button in Parameters.OfType<ButtonParameterViewModel>())
        {
            var definition = (ButtonParameter)button.Definition;
            button.Clicked += (_, _) => ApplyWriteBack(definition.Click(Snapshot()));
        }

        if (CanvasInteraction is BrushParameterViewModel brush)
        {
            var definition = (BrushParameter)brush.Definition;
            brush.StrokeStarted += (_, point) =>
            {
                var args = Snapshot();
                _host.BeginBrushStroke(definition.Options(args), definition.HistoryName(args), point);
            };
            brush.StrokeMoved += (_, point) => _host.ContinueBrushStroke(point, brush.IsStraightStroke);
            brush.StrokeEnded += async (_, _) =>
            {
                _host.EndBrushStroke();

                // Ölçüm daha önce yapıldıysa yeni çizimle birlikte güncellenir (düz çizginin referans açısı dahil;
                // o değer darbe bittikten sonra yazıldığından olay döngüsüne bir tur bırakılır).
                await Task.Yield();
                foreach (var analysis in Parameters.OfType<AnalysisParameterViewModel>().Where(a => a.HasResult))
                {
                    await RunAnalysisAsync(analysis);
                }
            };
        }

        foreach (var analysis in Parameters.OfType<AnalysisParameterViewModel>())
        {
            analysis.CanRun = () => _host.CanApply;
            analysis.Requested += async (_, _) => await RunAnalysisAsync(analysis);
        }

        if (CanvasInteraction is ColorPickParameterViewModel color)
        {
            color.Sampler = host.SampleColor;
        }

        foreach (var file in Parameters.OfType<ImageFileParameterViewModel>())
        {
            file.CanLoad = () => _host.CanApply;
            file.LoadRequested += async (_, _) =>
            {
                if (!IsExpanded)
                {
                    return; // paylaşılan parametre: isteği yalnızca butonun tıklandığı (açık) kart karşılar
                }
                if (await _host.LoadImageFileAsync(file.ButtonLabel) is { } loaded)
                {
                    file.Value = loaded;
                }
            };
        }

        UpdateVisibility();
    }

    public string Name => _tool.Name;
    public string Description => _tool.Description;
    public string Glyph => _tool.Glyph;

    public IReadOnlyList<ParameterViewModel> Parameters { get; }
    public IReadOnlyList<ToolActionViewModel> Actions { get; }
    public ICommand ToggleCommand { get; }

    /// <summary>Aksiyon butonlarının ızgaradaki sütun sayısı.</summary>
    public int ActionColumns => _tool.ActionColumns ?? Actions.Count switch
    {
        <= 2 => Actions.Count,
        4 => 2,
        _ => 3,
    };

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                if (value)
                {
                    UpdateVisibility(); // paylaşılan parametrelerin görünürlüğü en son açık olan karta göredir
                }
                else if (CanvasInteraction is { } interaction)
                {
                    interaction.IsArmed = false; // kart kapanınca fare seçimi de biter
                }
                _host.OnToolExpansionChanged(this);
            }
        }
    }

    public bool SupportsLivePreview => _tool.LivePreview && _tool.Actions.Count > 0;

    /// <summary>Tüm parametreler hazır mı (ör. poligon seçildi mi).</summary>
    public bool IsReady => Parameters.All(p => p.IsReady);

    public bool HasHistogramRanges => _tool.HistogramRanges.Count > 0;

    /// <summary>Görüntü üzerinde fareyle seçim yapan parametre (yoksa null).</summary>
    public ICanvasInteraction? CanvasInteraction { get; }

    /// <summary>Fareyle seçim modu açık mı.</summary>
    public bool IsPicking => CanvasInteraction?.IsArmed == true;

    /// <summary>Seçim sürdüğü için önizleme şu an gizli olmalı mı.</summary>
    public bool IsPreviewHidden => CanvasInteraction is { IsArmed: true, HidesPreviewWhileArmed: true };

    /// <summary>İşlenmiş paneldeki fare olayını kartın seçim parametresine iletir; işlendiyse true.</summary>
    public bool HandlePointer(ImagePointerInfo info, int width, int height) =>
        CanvasInteraction?.HandlePointer(info, width, height, Snapshot()) == true;

    /// <summary>Görüntü üzerine çizilecek etkileşim önizlemesi; seçim parametresi yoksa null.</summary>
    public CanvasOverlayScene? GetOverlayScene(int width, int height) =>
        CanvasInteraction?.BuildScene(width, height, Snapshot());

    /// <summary>Parametrelerin bu anki değerleriyle uygulanacak işlemi (geçmiş adı + algoritma) oluşturur.</summary>
    public ToolOperation CreateOperation(ToolAction action)
    {
        // Değerler UI iş parçacığında, bu anda okunur; algoritma arka planda bu anlık görüntüyle çalışır.
        var args = Snapshot();
        string name = action.HistoryName(args);
        if (action is not { ApplyWithResult: { } run, ResultKey: { } key } ||
            _parametersByKey.GetValueOrDefault(key) is not ResultParameterViewModel panel)
        {
            return new ToolOperation(name, image => action.Apply(image, args));
        }

        AnalysisResult? result = null;
        return new ToolOperation(
            name,
            image =>
            {
                (var output, result) = run(image, args);
                return output;
            },
            elapsed => panel.SetResult(result!, elapsed));
    }

    /// <summary>Canlı önizlemede kullanılan işlem.</summary>
    public ToolOperation CreatePreviewOperation() => CreateOperation(PreviewAction);

    /// <summary>Önizleme aksiyonu şu anki parametrelerle çalıştırılabilir mi.</summary>
    public bool CanPreview => CanRun(PreviewAction);

    /// <summary>Aksiyonların yazdığı sonuçları siler (gösterilen görüntü değişti).</summary>
    public void ClearResults()
    {
        foreach (var panel in Parameters.OfType<ResultParameterViewModel>().Where(p => p is not AnalysisParameterViewModel))
        {
            panel.Clear();
        }
    }

    private ToolAction PreviewAction => _tool.Actions[_tool.PreviewAction?.Invoke(Snapshot()) ?? 0];

    private bool CanRun(ToolAction action) => IsReady && (action.EnabledWhen?.Invoke(Snapshot()) ?? true);

    /// <summary>Şu an görünür olan sınır çiftleri için histogram çizgileri.</summary>
    public IReadOnlyList<HistogramMarker> GetHistogramMarkers()
    {
        var markers = new List<HistogramMarker>();
        foreach (var range in VisibleRanges())
        {
            markers.Add(new HistogramMarker(GetInt(range.LowKey), range.Channel, range.LowLabel, IsLow: true));
            markers.Add(new HistogramMarker(GetInt(range.HighKey), range.Channel, range.HighLabel, IsLow: false));
        }
        return markers;
    }

    /// <summary>
    /// Histogram grafiğine tıklanan değeri alt/üst sınıra yazar. Ortak (gri) sınır her zaman hedeflenir;
    /// kanal bazlı sınırlardan yalnızca histogramda görünen kanallarınki güncellenir
    /// (hiçbiri görünmüyorsa üçü birden). Uygun sınır yoksa false döner.
    /// </summary>
    public bool PickFromHistogram(int value, bool isLow, Func<HistogramChannel, bool> isChannelShown)
    {
        var visible = VisibleRanges().ToList();
        if (visible.Count == 0)
        {
            return false;
        }

        var targets = visible
            .Where(r => r.Channel == HistogramChannel.Luminance || isChannelShown(r.Channel))
            .ToList();
        if (targets.Count == 0)
        {
            targets = visible;
        }

        foreach (var range in targets)
        {
            if (_parametersByKey.GetValueOrDefault(isLow ? range.LowKey : range.HighKey) is IntRangeParameterViewModel parameter)
            {
                parameter.Value = value;
            }
        }
        return true;
    }

    private IEnumerable<HistogramRange> VisibleRanges() =>
        _tool.HistogramRanges.Where(r => _parametersByKey.GetValueOrDefault(r.LowKey)?.IsVisible == true);

    private int GetInt(string key) =>
        _parametersByKey.GetValueOrDefault(key) is IntRangeParameterViewModel p ? p.Value : 0;

    /// <summary>Fareyle yapılan seçimden türetilen değerleri (dx, dy, açı…) ilgili parametrelere yazar.</summary>
    private void ApplyWriteBack(IReadOnlyDictionary<string, object> values)
    {
        foreach (var (key, value) in values)
        {
            _parametersByKey.GetValueOrDefault(key)?.TrySetValue(value);
        }
    }

    /// <summary>
    /// Seçim tamamlandığında, araç bunu istiyorsa (ör. kırpma: "fare bırakılınca onay sor") onay alıp
    /// ilk aksiyonu uygular. Hayır denirse seçim korunur, buton ile sonra uygulanabilir.
    /// </summary>
    private async void OnCanvasPickCompleted(object? sender, EventArgs e)
    {
        if (_canvasPick?.Definition is not CanvasPickParameter { ConfirmApplyKey: { } confirmKey } ||
            _parametersByKey.GetValueOrDefault(confirmKey) is not BoolParameterViewModel { Value: true } ||
            _tool.Actions.Count == 0)
        {
            return;
        }

        // Fare olayı işlenirken modal pencere açmamak için olay döngüsüne bir tur bırak.
        await Task.Yield();
        if (!IsExpanded || !IsReady || !_host.CanApply)
        {
            return;
        }

        var action = _tool.Actions[0];
        var operation = CreateOperation(action);
        if (_host.Confirm(Name, $"{operation.Name}\n\nBu işlem uygulansın mı?\n\nHayır derseniz seçim korunur; düzenleyip “{action.Label}” butonuyla uygulayabilirsiniz."))
        {
            await _host.ApplyAsync(operation);
        }
    }

    private async Task RunAnalysisAsync(AnalysisParameterViewModel analysis)
    {
        if (!_host.CanApply)
        {
            return;
        }

        var args = Snapshot();
        var definition = analysis.Analysis;
        analysis.SetRunning(true);
        try
        {
            var outcome = await _host.AnalyzeAsync(definition.OperationName(args), image => definition.Compute(image, args));
            if (outcome is { } o)
            {
                analysis.SetResult(o.Result, $"{o.Elapsed.TotalMilliseconds:0.0} ms");
            }
            else
            {
                analysis.SetFailed("Hesaplanamadı");
            }
        }
        finally
        {
            analysis.SetRunning(false);
        }
    }

    private OperationArguments Snapshot() =>
        new(Parameters.ToDictionary(p => p.Key, p => p.CurrentValue));

    private void OnParameterValueChanged(object? sender, EventArgs e)
    {
        UpdateVisibility();
        CommandManager.InvalidateRequerySuggested();
        _host.OnToolParametersChanged(this);
    }

    private void UpdateVisibility()
    {
        var args = Snapshot();
        foreach (var definition in _tool.Parameters)
        {
            // Paylaşılan parametrenin arayüz nesnesi tektir ama görünme koşulu karta özgüdür: yalnızca açık kart yazar.
            var parameter = _parametersByKey[definition.Key];
            if (!definition.IsShared || IsExpanded)
            {
                parameter.IsVisible = definition.VisibleWhen?.Invoke(args) ?? true;
            }
            parameter.OnArgumentsChanged(args);
        }
    }
}

public sealed class ToolActionViewModel(string label, string toolTip, ICommand command)
{
    public string Label { get; } = label;
    public string ToolTip { get; } = toolTip;
    public ICommand Command { get; } = command;
}
