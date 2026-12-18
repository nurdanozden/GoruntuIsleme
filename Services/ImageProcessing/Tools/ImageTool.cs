using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing.Tools;

public sealed record ToolCategory(string Title, string Glyph, IReadOnlyList<ImageTool> Tools);

public sealed record ImageTool(
    string Name,
    string Description,
    string Glyph,
    IReadOnlyList<OperationParameter> Parameters,
    IReadOnlyList<ToolAction> Actions)
{
    public bool LivePreview { get; init; }

    public IReadOnlyList<HistogramRange> HistogramRanges { get; init; } = [];

    public bool WorksWithoutImage { get; init; }

    public int? ActionColumns { get; init; }

    public bool HasEqualActions { get; init; }

    public IReadOnlyList<string> Tabs { get; init; } = [];

    public Func<OperationArguments, int>? PreviewAction { get; init; }
}

public sealed record HistogramRange(
    HistogramChannel Channel,
    string LowKey,
    string HighKey,
    string LowLabel,
    string HighLabel);

public sealed record ToolAction(
    string Label,
    string ToolTip,
    Func<OperationArguments, string> HistoryName,
    Func<ImageData, OperationArguments, ImageData> Apply)
{
    public Func<OperationArguments, bool>? EnabledWhen { get; init; }

    public string? Tab { get; init; }

    public Func<ImageData, OperationArguments, (ImageData Image, AnalysisResult Result)>? ApplyWithResult { get; private init; }

    public string? ResultKey { get; private init; }

    public static ToolAction WithResult(
        string label,
        string toolTip,
        Func<OperationArguments, string> historyName,
        string resultKey,
        Func<ImageData, OperationArguments, (ImageData Image, AnalysisResult Result)> apply) =>
        new(label, toolTip, historyName, (image, args) => apply(image, args).Image)
        {
            ApplyWithResult = apply,
            ResultKey = resultKey,
        };
}
