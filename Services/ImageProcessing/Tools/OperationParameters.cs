namespace GoruntuIsleme.Services.ImageProcessing.Tools;

public abstract record OperationParameter(string Key, string Label)
{
    public Func<OperationArguments, bool>? VisibleWhen { get; init; }

    public bool IsShared { get; init; }

    public string? Tab { get; init; }

    public bool IsDisplayed { get; init; } = true;

    public bool IsAdvanced { get; init; }
}

public sealed record IntRangeParameter(
    string Key,
    string Label,
    int Minimum,
    int Maximum,
    int Default,
    IReadOnlyList<int>? Presets = null,
    Func<int, string>? Format = null) : OperationParameter(Key, Label)
{
    public bool AllowTextInput { get; init; }
}

public sealed record DoubleRangeParameter(
    string Key,
    string Label,
    double Minimum,
    double Maximum,
    double Default,
    double Step,
    IReadOnlyList<double>? Presets = null,
    Func<double, string>? Format = null) : OperationParameter(Key, Label)
{
    public bool AllowTextInput { get; init; }
}

public sealed record ChoiceParameter(
    string Key,
    string Label,
    IReadOnlyList<ChoiceOption> Options,
    int DefaultIndex = 0) : OperationParameter(Key, Label)
{
    public int Columns { get; init; }
}

public sealed record ChoiceOption(string Label, object Value, string? ToolTip = null);

public sealed record RegionParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public bool IsOptional { get; init; }
}

public sealed record InfoParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public Func<OperationArguments, string?>? Text { get; init; }
}

public sealed record BrushParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ArmLabel { get; init; } = "Fırçayı Etkinleştir";

    public string Hint { get; init; } = string.Empty;

    public required Func<OperationArguments, BrushOptions> Options { get; init; }

    public required Func<OperationArguments, string> HistoryName { get; init; }

    public Func<OperationArguments, bool>? StraightLine { get; init; }
}

public sealed record LegendParameter(string Key, string Label, IReadOnlyList<LegendEntry> Entries) : OperationParameter(Key, Label)
{
    public int Columns { get; init; } = 6;

    public string? Caption { get; init; }
}

public sealed record LegendEntry(byte R, byte G, byte B, string Text, string? ToolTip = null);

public sealed record AnalysisParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ButtonLabel { get; init; } = "Hesapla";

    public string Hint { get; init; } = string.Empty;

    public required Func<OperationArguments, string> OperationName { get; init; }

    public required Func<Models.ImageData, OperationArguments, AnalysisResult> Compute { get; init; }
}

public sealed record ResultParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string Hint { get; init; } = string.Empty;
}

public sealed record ColorPickParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ArmLabel { get; init; } = "Renk Seç";

    public string Hint { get; init; } = string.Empty;
}

public sealed record ColorParameter(string Key, string Label, Rgb Default) : OperationParameter(Key, Label);

public readonly record struct Rgb(byte R, byte G, byte B);

public sealed record ColorHintsParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string Hint { get; init; } = string.Empty;

    public IReadOnlyList<(string Name, Rgb Color)> Swatches { get; init; } = [];
}

public sealed record PickedColor(byte R, byte G, byte B, Models.PointD Position);

public sealed record ImageFileParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ButtonLabel { get; init; } = "Görsel Yükle";

    public string Hint { get; init; } = string.Empty;
}

public sealed record TextParameter(string Key, string Label, string Default = "") : OperationParameter(Key, Label)
{
    public int MaxLength { get; init; } = 200;
}

public sealed record LoadedImage(string FileName, Models.ImageData Image);

public sealed record AnalysisResult(IReadOnlyList<AnalysisCell> Cells, string? Details = null);

public sealed record AnalysisCell(string Title, string Value, string? Caption = null);

public sealed record ButtonParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string? ToolTip { get; init; }

    public required Func<OperationArguments, IReadOnlyDictionary<string, object>> Click { get; init; }
}

public sealed record BoolParameter(string Key, string Label, bool Default = false) : OperationParameter(Key, Label)
{
    public string? ToolTip { get; init; }
}

public sealed record BitMaskParameter(string Key, string Label, int Default = 0xFF) : OperationParameter(Key, Label);

public enum CanvasPickMode
{
    Vector,

    Axis,

    Rectangle,

    Center,

    ShearEdges,

    ScaleHandles,
}

public sealed record CanvasPickParameter(string Key, string Label, CanvasPickMode Mode) : OperationParameter(Key, Label)
{
    public bool IsRequired { get; init; }

    public string Hint { get; init; } = string.Empty;

    public string ArmLabel { get; init; } = "Fareyle Seç";

    public Func<CanvasPick, IReadOnlyDictionary<string, object>>? WriteBack { get; init; }

    public Func<double, double, IReadOnlyDictionary<string, object>>? FactorWriteBack { get; init; }

    public IReadOnlyDictionary<string, object>? ResetAfterDrag { get; init; }

    public string? DragAngleKey { get; init; }

    public string? ConfirmApplyKey { get; init; }
}

public sealed record PointSetParameter(string Key, string Label, IReadOnlyList<string> PointLabels) : OperationParameter(Key, Label)
{
    public Func<OperationArguments, int>? RequiredCount { get; init; }

    public IReadOnlyList<string>? PointNames { get; init; }

    public int GroupSize { get; init; } = 4;

    public Func<OperationArguments, string>? Hint { get; init; }

    public string ArmLabel { get; init; } = "Nokta Seç";

    public string ClearLabel { get; init; } = "Noktaları Temizle";

    public Func<IReadOnlyList<Models.PointD>, OperationArguments, string?>? Details { get; init; }

    public Func<IReadOnlyList<Models.PointD>, OperationArguments, string?>? SceneLabel { get; init; }
}

public sealed record CanvasPick(Models.PointD Start, Models.PointD End)
{
    public Models.PointD Center => Start;

    public (int X, int Y, int Width, int Height) ToPixelRect()
    {
        int x0 = (int)Math.Round(Math.Min(Start.X, End.X));
        int y0 = (int)Math.Round(Math.Min(Start.Y, End.Y));
        int x1 = (int)Math.Round(Math.Max(Start.X, End.X));
        int y1 = (int)Math.Round(Math.Max(Start.Y, End.Y));
        return (x0, y0, x1 - x0, y1 - y0);
    }
}

public sealed class OperationArguments(IReadOnlyDictionary<string, object?> values)
{
    public T Get<T>(string key) =>
        values.TryGetValue(key, out var value) && value is T typed
            ? typed
            : throw new KeyNotFoundException($"'{key}' parametresi bulunamadı veya {typeof(T).Name} türünde değil.");

    public T? Find<T>(string key) where T : class =>
        values.TryGetValue(key, out var value) ? value as T : null;

    public int GetInt(string key) => Get<int>(key);

    public double GetDouble(string key) => Get<double>(key);

    public bool GetBool(string key) => Get<bool>(key);
}
