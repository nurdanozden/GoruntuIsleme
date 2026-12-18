using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Sol menüde listelenecek araçların tek kaynağı. Yeni bir algoritma eklemek için:
/// 1) <see cref="IImageProcessorService"/> / <see cref="ImageProcessorService"/>'e metodu ekleyin,
/// 2) burada uygun kategoriye bir <see cref="ImageTool"/> ekleyin. Arayüz (kart, sürgü, butonlar) otomatik oluşur.
/// </summary>
public static partial class OperationCatalog
{
    public static IReadOnlyList<ToolCategory> Create(IImageProcessorService p)
    {
        ArgumentNullException.ThrowIfNull(p);

        return
        [
            new ToolCategory("Renk", "\uE790",
            [
                BasicTool(p),
                ChannelTool(p),
                ChannelSwapTool(p),
                QuantizationTool(p),
                SamplingTool(p),
                ColorizeTool(p),
                SyntheticTool(p),
            ]),
            new ToolCategory("Işık", "\uE706",
            [
                BrightnessGammaTool(p),
                ContrastTool(p),
                ContrastStretchTool(p),
                NormalizationTool(p),
                BandPassTool(p),
                NightVisionTool(p),
                ShadowTool(p),
            ]),
            new ToolCategory("Geometri", "\uE7AD",
            [
                TranslationTool(p),
                ReflectionTool(p),
                ShearTool(p),
                ScalingTool(p),
                CropTool(p),
                RotationTool(p),
                PerspectiveTool(p),
                SeamCarvingTool(p),
            ]),
            new ToolCategory("Filtre", "\uEB42",
            [
                SmoothingTool(p),
                SharpeningTool(p),
                BlurBrushTool(),
                SharpenBrushTool(),
                RegionTool(p),
            ]),
            new ToolCategory("Kenar", "\uE7F9",
            [
                EdgeDetectionTool(p),
                CompassTool(p),
                AngleMapTool(p),
                LineAngleTool(p),
                HoughLineTool(p),
                HoughCircleTool(p),
            ]),
            new ToolCategory("Nesne", "\uE7C1",
            [
                MorphologyTool(p),
                MotionTool(p),
                BackgroundTool(p),
            ]),
            new ToolCategory("Birleştir", "\uE8B8",
            [
                ArithmeticTool(p),
                BitwiseTool(p),
                ReflectionRemovalTool(p),
                ScalePixelsTool(p),
                WatermarkTool(p),
            ]),
            new ToolCategory("Bit", "\uE950",
            [
                BitDepthTool(p),
                BitPlaneTool(p),
                BitShiftTool(p),
            ]),
        ];
    }

    // =====================================================================
    // Yardımcılar
    // =====================================================================

    private static string Signed(int v) => v > 0 ? $"+{v}" : v.ToString();

    private static ChannelBounds Bounds(OperationArguments a, string lowKey, string highKey) =>
        new(a.GetInt(lowKey), a.GetInt(highKey));

    private static IntRangeParameter Bound(string key, string label, int defaultValue, Func<OperationArguments, bool> visibleWhen) =>
        new(key, label, 0, 255, defaultValue) { AllowTextInput = true, VisibleWhen = visibleWhen };

    /// <summary>
    /// R, G, B için alt/üst sınır parametreleri ve bunlara karşılık gelen histogram aralıkları üretir.
    /// Anahtarlar: {prefix}{R|G|B}{lowKey|highKey}, ör. "csRX1", "thrGMax".
    /// </summary>
    private static (IReadOnlyList<OperationParameter> Parameters, IReadOnlyList<HistogramRange> Ranges) PerChannelBounds(
        string prefix, string lowKey, string highKey, string lowName, string highName, int lowDefault, int highDefault,
        Func<OperationArguments, bool> visibleWhen)
    {
        var parameters = new List<OperationParameter>();
        var ranges = new List<HistogramRange>();
        foreach (var (letter, name, channel) in new[]
                 {
                     ("R", "Kırmızı", HistogramChannel.Red), ("G", "Yeşil", HistogramChannel.Green), ("B", "Mavi", HistogramChannel.Blue),
                 })
        {
            string low = $"{prefix}{letter}{lowKey}";
            string high = $"{prefix}{letter}{highKey}";
            parameters.Add(Bound(low, $"{name} {lowName} sınır", lowDefault, visibleWhen));
            parameters.Add(Bound(high, $"{name} {highName} sınır", highDefault, visibleWhen));
            ranges.Add(new HistogramRange(channel, low, high, $"{letter} {lowName}", $"{letter} {highName}"));
        }
        return (parameters, ranges);
    }
}
