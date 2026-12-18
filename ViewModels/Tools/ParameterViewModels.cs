using System.Globalization;
using System.Windows.Input;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>Bir araç parametresinin arayüz durumu.</summary>
public abstract class ParameterViewModel(OperationParameter definition) : ViewModelBase
{
    private bool _isVisible = true;

    public OperationParameter Definition { get; } = definition;
    public string Key => Definition.Key;
    public string Label => Definition.Label;

    /// <summary>Algoritmaya iletilecek, kutulanmış mevcut değer.</summary>
    public abstract object? CurrentValue { get; }

    /// <summary>false ise aracın aksiyonları çalıştırılamaz (ör. henüz poligon seçilmedi).</summary>
    public virtual bool IsReady => true;

    /// <summary><see cref="OperationParameter.VisibleWhen"/> koşuluna göre aracın ayarladığı görünürlük.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    /// <summary>Kullanıcı değeri değiştirdiğinde (canlı önizleme ve görünürlük güncellemesi için).</summary>
    public event EventHandler? ValueChanged;

    protected void RaiseValueChanged() => ValueChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Değeri programla ayarlar (ör. fareyle yapılan seçimden dx/dy veya açı yazılırken).
    /// Tür uyumsuzsa false döner.
    /// </summary>
    public virtual bool TrySetValue(object value) => false;

    /// <summary>
    /// Aracın herhangi bir parametresi değiştiğinde tüm değerlerin anlık görüntüsüyle çağrılır
    /// (ör. nokta seçimi, "4 / 8 nokta" moduna göre gereken nokta sayısını günceller).
    /// </summary>
    public virtual void OnArgumentsChanged(OperationArguments args)
    {
    }

    public static ParameterViewModel Create(OperationParameter parameter, RoiSelectionViewModel roi) => parameter switch
    {
        IntRangeParameter range => new IntRangeParameterViewModel(range),
        DoubleRangeParameter range => new DoubleRangeParameterViewModel(range),
        ChoiceParameter choice => new ChoiceParameterViewModel(choice),
        RegionParameter region => new RegionParameterViewModel(region, roi),
        BoolParameter flag => new BoolParameterViewModel(flag),
        BitMaskParameter mask => new BitMaskParameterViewModel(mask),
        CanvasPickParameter pick => new CanvasPickParameterViewModel(pick),
        PointSetParameter points => new PointSetParameterViewModel(points),
        InfoParameter info => new InfoParameterViewModel(info),
        BrushParameter brush => new BrushParameterViewModel(brush),
        ButtonParameter button => new ButtonParameterViewModel(button),
        LegendParameter legend => new LegendParameterViewModel(legend),
        AnalysisParameter analysis => new AnalysisParameterViewModel(analysis),
        ResultParameter result => new ResultParameterViewModel(result, result.Hint),
        ColorPickParameter color => new ColorPickParameterViewModel(color),
        ImageFileParameter file => new ImageFileParameterViewModel(file),
        TextParameter text => new TextParameterViewModel(text),
        ColorParameter color => new ColorParameterViewModel(color),
        ColorHintsParameter hints => new ColorHintsParameterViewModel(hints),
        _ => throw new NotSupportedException($"Desteklenmeyen parametre türü: {parameter.GetType().Name}"),
    };
}

/// <summary>Seçilebilir küçük buton (hazır değer veya seçenek).</summary>
public sealed class SelectableItemViewModel : ViewModelBase
{
    private bool _isSelected;

    public SelectableItemViewModel(string label, object value, Action<SelectableItemViewModel> onSelect, string? toolTip = null)
    {
        Label = label;
        ToolTip = toolTip;
        Value = value;
        Command = new RelayCommand(() => onSelect(this));
    }

    public string Label { get; }
    public string? ToolTip { get; }
    public object Value { get; }
    public ICommand Command { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>
/// Slider + hazır değerler + (isteğe bağlı) sayısal kutu ile ayarlanan parametrelerin ortak tabanı.
/// Arayüz şablonu bu tür için tanımlıdır ve tamsayı/ondalık türevlerin ikisine de uygulanır.
/// </summary>
public abstract class RangeParameterViewModel(OperationParameter definition) : ParameterViewModel(definition)
{
    public abstract double Minimum { get; }
    public abstract double Maximum { get; }
    public abstract double Step { get; }
    public double LargeChange => Math.Max(Step, (Maximum - Minimum) / 10);

    public abstract double SliderValue { get; set; }
    public abstract string DisplayValue { get; }
    public abstract bool AllowTextInput { get; }

    /// <summary>Sayısal kutunun metni. Geçersiz giriş yok sayılır, değer aralığa kırpılır.</summary>
    public abstract string InputText { get; set; }

    public IReadOnlyList<SelectableItemViewModel> Presets { get; protected set; } = [];
    public bool HasPresets => Presets.Count > 0;

    protected abstract bool IsPresetSelected(SelectableItemViewModel preset);

    protected void RefreshPresets()
    {
        foreach (var preset in Presets)
        {
            preset.IsSelected = IsPresetSelected(preset);
        }
    }

    protected void OnValueUpdated()
    {
        OnPropertiesChanged(nameof(SliderValue), nameof(DisplayValue), nameof(InputText));
        RefreshPresets();
        RaiseValueChanged();
    }

    /// <summary>Hem "1,5" hem "1.5" kabul edilir (Türkçe ve İngilizce ondalık ayırıcı).</summary>
    protected static bool TryParse(string? text, out double value) =>
        double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}

public sealed class IntRangeParameterViewModel : RangeParameterViewModel
{
    private readonly IntRangeParameter _parameter;
    private int _value;

    public IntRangeParameterViewModel(IntRangeParameter parameter) : base(parameter)
    {
        _parameter = parameter;
        _value = Math.Clamp(parameter.Default, parameter.Minimum, parameter.Maximum);
        Presets = (parameter.Presets ?? Array.Empty<int>())
            .Select(v => new SelectableItemViewModel(v.ToString(CultureInfo.CurrentCulture), v, item => Value = (int)item.Value))
            .ToList();
        RefreshPresets();
    }

    public int Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, Math.Clamp(value, _parameter.Minimum, _parameter.Maximum)))
            {
                OnValueUpdated();
            }
        }
    }

    public override double Minimum => _parameter.Minimum;
    public override double Maximum => _parameter.Maximum;
    public override double Step => 1;

    public override double SliderValue
    {
        get => _value;
        set => Value = (int)Math.Round(value);
    }

    public override string DisplayValue => _parameter.Format?.Invoke(_value) ?? _value.ToString(CultureInfo.CurrentCulture);
    public override bool AllowTextInput => _parameter.AllowTextInput;

    public override string InputText
    {
        get => _value.ToString(CultureInfo.CurrentCulture);
        set
        {
            if (TryParse(value, out var parsed))
            {
                Value = (int)Math.Round(parsed);
            }
            OnPropertyChanged(); // kırpılan / geçersiz girişte kutuyu gerçek değere geri döndür
        }
    }

    public override object? CurrentValue => _value;

    protected override bool IsPresetSelected(SelectableItemViewModel preset) => (int)preset.Value == _value;

    public override bool TrySetValue(object value)
    {
        if (value is not IConvertible)
        {
            return false;
        }
        Value = (int)Math.Round(Convert.ToDouble(value, CultureInfo.InvariantCulture));
        return true;
    }
}

public sealed class DoubleRangeParameterViewModel : RangeParameterViewModel
{
    private readonly DoubleRangeParameter _parameter;
    private double _value;

    public DoubleRangeParameterViewModel(DoubleRangeParameter parameter) : base(parameter)
    {
        _parameter = parameter;
        _value = Normalize(parameter.Default);
        Presets = (parameter.Presets ?? Array.Empty<double>())
            .Select(v => new SelectableItemViewModel(v.ToString("0.##", CultureInfo.CurrentCulture), v, item => Value = (double)item.Value))
            .ToList();
        RefreshPresets();
    }

    public double Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, Normalize(value)))
            {
                OnValueUpdated();
            }
        }
    }

    public override double Minimum => _parameter.Minimum;
    public override double Maximum => _parameter.Maximum;
    public override double Step => _parameter.Step;

    public override double SliderValue
    {
        get => _value;
        set => Value = value;
    }

    public override string DisplayValue => _parameter.Format?.Invoke(_value) ?? _value.ToString("0.00", CultureInfo.CurrentCulture);
    public override bool AllowTextInput => _parameter.AllowTextInput;

    public override string InputText
    {
        get => _value.ToString("0.00", CultureInfo.CurrentCulture);
        set
        {
            if (TryParse(value, out var parsed))
            {
                Value = parsed;
            }
            OnPropertyChanged();
        }
    }

    public override object? CurrentValue => _value;

    protected override bool IsPresetSelected(SelectableItemViewModel preset) => Math.Abs((double)preset.Value - _value) < 1e-9;

    public override bool TrySetValue(object value)
    {
        if (value is not IConvertible)
        {
            return false;
        }
        Value = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>Adıma yuvarlar (kayan nokta artıklarını temizleyerek) ve aralığa kırpar.</summary>
    private double Normalize(double value)
    {
        double snapped = _parameter.Minimum + Math.Round((value - _parameter.Minimum) / _parameter.Step) * _parameter.Step;
        return Math.Round(Math.Clamp(snapped, _parameter.Minimum, _parameter.Maximum), 6);
    }
}

/// <summary>Segment butonlarla seçilen sabit seçenekli parametre.</summary>
public sealed class ChoiceParameterViewModel : ParameterViewModel
{
    private SelectableItemViewModel _selected;

    public ChoiceParameterViewModel(ChoiceParameter parameter) : base(parameter)
    {
        Options = parameter.Options
            .Select(o => new SelectableItemViewModel(o.Label, o.Value, Select, o.ToolTip))
            .ToList();
        _selected = Options[Math.Clamp(parameter.DefaultIndex, 0, Options.Count - 1)];
        _selected.IsSelected = true;
    }

    public IReadOnlyList<SelectableItemViewModel> Options { get; }

    /// <summary>Seçenek ızgarasının sütun sayısı (fazla seçenek birden çok satıra yayılır).</summary>
    public int Columns => ((ChoiceParameter)Definition).Columns is > 0 and var c ? c : Options.Count;

    public override object? CurrentValue => _selected.Value;

    public override bool TrySetValue(object value)
    {
        if (Options.FirstOrDefault(o => Equals(o.Value, value)) is not { } option)
        {
            return false;
        }
        Select(option);
        return true;
    }

    private void Select(SelectableItemViewModel option)
    {
        if (ReferenceEquals(option, _selected))
        {
            return;
        }

        _selected.IsSelected = false;
        _selected = option;
        _selected.IsSelected = true;
        RaiseValueChanged();
    }
}

/// <summary>Poligon seçimi (ROI). Seçimin kendisi paylaşılan <see cref="RoiSelectionViewModel"/>'dadır.</summary>
public sealed class RegionParameterViewModel : ParameterViewModel
{
    public RegionParameterViewModel(RegionParameter parameter, RoiSelectionViewModel roi) : base(parameter)
    {
        Roi = roi;
        roi.RegionChanged += (_, _) => RaiseValueChanged();
    }

    public RoiSelectionViewModel Roi { get; }

    public override object? CurrentValue => Roi.Region;

    public override bool IsReady => Roi.Region is not null || ((RegionParameter)Definition).IsOptional;
}

/// <summary>Onay kutusu ile açılıp kapatılan seçenek.</summary>
public sealed class BoolParameterViewModel : ParameterViewModel
{
    private bool _value;

    public BoolParameterViewModel(BoolParameter parameter) : base(parameter)
    {
        _value = parameter.Default;
        ToolTip = parameter.ToolTip;
    }

    public string? ToolTip { get; }

    public bool Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, value))
            {
                RaiseValueChanged();
            }
        }
    }

    public override object? CurrentValue => _value;

    public override bool TrySetValue(object value)
    {
        if (value is not bool flag)
        {
            return false;
        }
        Value = flag;
        return true;
    }
}

/// <summary>8 onay kutusu (Bit 7 … Bit 0) ve hazır seçimlerle ayarlanan bit maskesi.</summary>
public sealed class BitMaskParameterViewModel : ParameterViewModel
{
    private int _value;

    public BitMaskParameterViewModel(BitMaskParameter parameter) : base(parameter)
    {
        _value = parameter.Default & 0xFF;
        Bits = Enumerable.Range(0, 8).Reverse().Select(bit => new BitViewModel(this, bit)).ToList();
        Presets = new (string Label, int Mask)[] { ("Tümü", 0xFF), ("Hiçbiri", 0x00), ("Üst 4 bit", 0xF0), ("Alt 4 bit", 0x0F) }
            .Select(o => new SelectableItemViewModel(o.Label, o.Mask, item => Value = (int)item.Value))
            .ToList();
        RefreshPresets();
    }

    /// <summary>İkili yazım sırasında: önce MSB (Bit 7), en son LSB (Bit 0).</summary>
    public IReadOnlyList<BitViewModel> Bits { get; }

    public IReadOnlyList<SelectableItemViewModel> Presets { get; }

    public int Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, value & 0xFF))
            {
                OnPropertyChanged(nameof(DisplayValue));
                foreach (var bit in Bits)
                {
                    bit.Refresh();
                }
                RefreshPresets();
                RaiseValueChanged();
            }
        }
    }

    /// <summary>Maskenin ikili yazımı (ör. "1111 1110").</summary>
    public string DisplayValue => $"{Nibble(_value >> 4)} {Nibble(_value & 0xF)}";

    public override object? CurrentValue => _value;

    public override bool TrySetValue(object value)
    {
        if (value is not int mask)
        {
            return false;
        }
        Value = mask;
        return true;
    }

    private static string Nibble(int value) => Convert.ToString(value, 2).PadLeft(4, '0');

    private void RefreshPresets()
    {
        foreach (var preset in Presets)
        {
            preset.IsSelected = (int)preset.Value == _value;
        }
    }
}

/// <summary>Maskedeki tek bitin onay kutusu.</summary>
public sealed class BitViewModel(BitMaskParameterViewModel owner, int bit) : ViewModelBase
{
    public string Label { get; } = $"Bit {bit}";

    public string ToolTip { get; } = $"Sayıdaki değeri {1 << bit}" + bit switch
    {
        0 => " (en önemsiz bit)",
        7 => " (en önemli bit)",
        _ => "",
    };

    public bool IsOn
    {
        get => (owner.Value >> bit & 1) == 1;
        set => owner.Value = value ? owner.Value | 1 << bit : owner.Value & ~(1 << bit);
    }

    public void Refresh() => OnPropertyChanged(nameof(IsOn));
}

/// <summary>Tek satırlık metin kutusu.</summary>
public sealed class TextParameterViewModel(TextParameter parameter) : ParameterViewModel(parameter)
{
    private string _value = parameter.Default;

    public int MaxLength => parameter.MaxLength;

    public string Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, value ?? string.Empty))
            {
                RaiseValueChanged();
            }
        }
    }

    public override object? CurrentValue => _value;

    public override bool TrySetValue(object value)
    {
        if (value is not string text)
        {
            return false;
        }
        Value = text;
        return true;
    }
}

/// <summary>Yalnızca bilgi gösteren satır (ör. kullanım ipucu); metin parametreler değiştikçe yenilenir.</summary>
public sealed class InfoParameterViewModel(InfoParameter parameter) : ParameterViewModel(parameter)
{
    private string? _text;

    public string? Text
    {
        get => _text;
        private set
        {
            if (SetProperty(ref _text, value))
            {
                OnPropertyChanged(nameof(HasText));
            }
        }
    }

    public bool HasText => !string.IsNullOrEmpty(_text);

    public override object? CurrentValue => null;

    public override void OnArgumentsChanged(OperationArguments args) => Text = parameter.Text?.Invoke(args);
}

/// <summary>Diğer parametreleri değiştiren buton (ör. iç / dış işlemlerini değiştir).</summary>
public sealed class ButtonParameterViewModel : ParameterViewModel
{
    public ButtonParameterViewModel(ButtonParameter parameter) : base(parameter)
    {
        ToolTip = parameter.ToolTip;
        Command = new RelayCommand(() => Clicked?.Invoke(this, EventArgs.Empty));
    }

    public string? ToolTip { get; }
    public ICommand Command { get; }

    public override object? CurrentValue => null;

    /// <summary>Araç kartı dinler ve tanımdaki yeni değerleri ilgili parametrelere yazar.</summary>
    public event EventHandler? Clicked;
}

/// <summary>Renk skalası (ör. açı → renk); değer taşımaz.</summary>
public sealed class LegendParameterViewModel(LegendParameter parameter) : ParameterViewModel(parameter)
{
    public IReadOnlyList<LegendItemViewModel> Items { get; } = parameter.Entries
        .Select(e => new LegendItemViewModel(e))
        .ToList();

    public int Columns => Math.Max(1, parameter.Columns);

    public string? Caption => parameter.Caption;

    public bool HasCaption => !string.IsNullOrEmpty(parameter.Caption);

    public override object? CurrentValue => null;
}

public sealed class LegendItemViewModel
{
    public LegendItemViewModel(LegendEntry entry)
    {
        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(entry.R, entry.G, entry.B));
        brush.Freeze();
        Brush = brush;
        Text = entry.Text;
        ToolTip = entry.ToolTip ?? entry.Text;
    }

    public System.Windows.Media.Brush Brush { get; }
    public string Text { get; }
    public string ToolTip { get; }
}

/// <summary>Sonuç kutucukları ve ayrıntı metni. Sonucu araç kartı <see cref="SetResult"/> ile yazar.</summary>
public class ResultParameterViewModel(OperationParameter parameter, string hint) : ParameterViewModel(parameter)
{
    private const string EmptyStatus = "";

    private IReadOnlyList<AnalysisCell> _cells = [];
    private string? _details;
    private string _statusText = EmptyStatus;

    public string Hint => hint;
    public bool HasHint => !string.IsNullOrEmpty(hint);

    public IReadOnlyList<AnalysisCell> Cells
    {
        get => _cells;
        private set => SetProperty(ref _cells, value);
    }

    public int CellColumns => _cells.Count == 4 ? 2 : Math.Clamp(_cells.Count, 1, 3);

    public string? Details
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

    public bool HasResult => _cells.Count > 0;

    public string StatusText
    {
        get => _statusText;
        protected set => SetProperty(ref _statusText, value);
    }

    public override object? CurrentValue => null;

    public void SetResult(AnalysisResult result, string status)
    {
        Cells = result.Cells;
        Details = result.Details;
        StatusText = status;
        OnPropertiesChanged(nameof(CellColumns), nameof(HasResult));
    }

    /// <summary>Sonuç artık gösterilen görüntüye ait değil.</summary>
    public void Clear()
    {
        if (HasResult)
        {
            SetResult(new AnalysisResult([]), EmptyStatus);
        }
    }
}

/// <summary>
/// Görüntüyü değiştirmeyen ölçüm: buton + sonuç kutucukları. Hesabı araç kartı (ana ViewModel üzerinden)
/// çalıştırır.
/// </summary>
public sealed class AnalysisParameterViewModel : ResultParameterViewModel
{
    private bool _isRunning;

    public AnalysisParameterViewModel(AnalysisParameter parameter) : base(parameter, parameter.Hint)
    {
        Command = new RelayCommand(() => Requested?.Invoke(this, EventArgs.Empty), () => !_isRunning && (CanRun?.Invoke() ?? true));
    }

    public AnalysisParameter Analysis => (AnalysisParameter)Definition;
    public string ButtonLabel => Analysis.ButtonLabel;
    public ICommand Command { get; }

    /// <summary>Araç kartının belirlediği çalıştırma koşulu (görsel yüklü, meşgul değil).</summary>
    public Func<bool>? CanRun { get; set; }

    /// <summary>Buton tıklandı; araç kartı hesabı başlatır.</summary>
    public event EventHandler? Requested;

    public void SetRunning(bool running)
    {
        _isRunning = running;
        if (running)
        {
            StatusText = "Hesaplanıyor…";
        }
        CommandManager.InvalidateRequerySuggested();
    }

    public void SetFailed(string message)
    {
        StatusText = message;
    }
}

/// <summary>Dosyadan yüklenen ikinci görüntü. Dosya seçme ve okuma ana ViewModel'de yapılır.</summary>
public sealed class ImageFileParameterViewModel : ParameterViewModel
{
    private LoadedImage? _value;

    public ImageFileParameterViewModel(ImageFileParameter parameter) : base(parameter)
    {
        ButtonLabel = parameter.ButtonLabel;
        Hint = parameter.Hint;
        LoadCommand = new RelayCommand(() => LoadRequested?.Invoke(this, EventArgs.Empty), () => CanLoad?.Invoke() ?? true);
        ClearCommand = new RelayCommand(() => Value = null, () => _value is not null);
    }

    public string ButtonLabel { get; }
    public string Hint { get; }
    public ICommand LoadCommand { get; }
    public ICommand ClearCommand { get; }

    /// <summary>Araç kartının belirlediği koşul (görsel yüklü, meşgul değil).</summary>
    public Func<bool>? CanLoad { get; set; }

    public LoadedImage? Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, value))
            {
                OnPropertiesChanged(nameof(StatusText), nameof(FileName));
                RaiseValueChanged();
            }
        }
    }

    public string? FileName => _value?.FileName;

    public string StatusText => _value is { } v ? $"{v.Image.Width} × {v.Image.Height} px" : "Yüklenmedi";

    public override object? CurrentValue => _value;

    /// <summary>Buton tıklandı; araç kartı dosya seçtirip <see cref="Value"/>'yu yazar.</summary>
    public event EventHandler? LoadRequested;
}
