using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public interface IImageProcessorService
{

    ImageData ToGrayscale(ImageData source);

    ImageData Invert(ImageData source);

    ImageData NearestSample(ImageData source, int blockSize, SamplingOutput output);

    ImageData AverageMosaic(ImageData source, int blockSize, SamplingOutput output);

    ImageData Quantize(ImageData source, int step);

    ImageData IsolateChannel(ImageData source, ColorChannel channel);

    ImageData ChannelToGray(ImageData source, ColorChannel channel);

    ImageData SwapChannels(ImageData source, ChannelOrder order);

    ImageData ReduceBitDepth(ImageData source, int bits, BitDepthMode mode);

    HistogramData ComputeHistogram(ImageData source);

    ImageData AdjustBrightnessGamma(ImageData source, int brightness, double gamma);

    ImageData BandPassGray(ImageData source, ChannelBounds bounds);

    ImageData BandPassRgb(ImageData source, ChannelBounds red, ChannelBounds green, ChannelBounds blue);

    ImageData CompressHistogram(ImageData source, int targetMin, int targetMax);

    ImageData NormalizeRange(ImageData source, int targetMin, int targetMax);

    ImageData AutoContrast(ImageData source);

    ImageData AdjustContrast(ImageData source, int level);

    ImageData EnhanceNight(ImageData source, NightVisionOptions options);

    ImageData Colorize(ImageData source, IReadOnlyList<ColorHint> hints);

    ImageData ContrastStretchGray(ImageData source, ChannelBounds bounds);

    ImageData ContrastStretchRgb(ImageData source, ChannelBounds red, ChannelBounds green, ChannelBounds blue);

    ImageData AdjustRegion(ImageData source, PolygonRegion region, RegionAdjustment adjustment);

    ImageData Translate(ImageData source, int dx, int dy);

    ImageData FlipHorizontal(ImageData source);

    ImageData FlipVertical(ImageData source);

    ImageData ReflectAcrossLine(ImageData source, PointD a, PointD b);

    ImageData Shear(ImageData source, double shX, double shY, bool expandCanvas, Interpolation interpolation);

    ImageData Scale(ImageData source, double scaleX, double scaleY, Interpolation interpolation);

    ImageData Crop(ImageData source, int x, int y, int width, int height);

    ImageData Rotate(ImageData source, RotationOptions options);

    ImageData PerspectiveTransform(ImageData source, PerspectiveOptions options);

    ImageData Smooth(ImageData source, SmoothingOptions options);

    ImageData SmoothRegion(ImageData source, PolygonRegion region, SmoothingOptions options, bool inside);

    ImageData AddSaltPepperNoise(ImageData source, double density, int seed);

    BrushStroke BeginBrush(ImageData source, BrushOptions options);

    ImageData Sharpen(ImageData source, SharpeningOptions options);

    ImageData ProcessRegion(ImageData source, PolygonRegion region, LocalFilter? inside, LocalFilter? outside);

    ImageData DetectEdges(ImageData source, EdgeOptions options);

    ImageData CompassEdges(ImageData source, CompassOptions options);

    ImageData EdgeAngleMap(ImageData source, AngleMapOptions options);

    LineAngleResult MeasureLineAngle(ImageData source, CompassSet set, int threshold);

    ImageData SeamCarve(ImageData source, int seams);

    ImageData MarkSeams(ImageData source, int seams);

    ImageData SeamEnergyMap(ImageData source);

    ImageData CreateCanvas(int width, int height, byte gray);

    ImageData CreateGradient(int size, int maximum);

    ImageData CreateDisk(int size, int radius);

    HoughLineResult DetectLines(ImageData source, HoughOptions options);

    HoughCircleResult DetectCircles(ImageData source, HoughOptions options);

    ImageData HoughSpace(ImageData source, int threshold);

    ImageData Morphology(ImageData source, MorphologyOptions options);

    ObjectCountResult CountObjects(ImageData source, ObjectCountOptions options);

    ImageData RemoveBackground(ImageData source, BackgroundKey key);

    ImageData ReplaceBackground(ImageData source, BackgroundKey? key, ImageData background, CompositeFit fit);

    ImageData ResizeTo(ImageData source, int width, int height);

    AdditionResult AddImages(ImageData first, ImageData second, AdditionOptions options);

    ImageData CombineImages(ImageData first, ImageData second, ArithmeticOperation operation, OverflowMode overflow);

    ImageData ScalePixels(ImageData source, double factor, OverflowMode overflow);

    ImageData RemoveReflection(ImageData lit, ImageData dark, ReflectionOptions options);

    MotionResult DetectMotion(ImageData source, ImageData reference, MotionOptions options);

    (ImageData Image, double Zoom) ZoomToTarget(ImageData source, MotionTarget target, double margin);

    ImageData RemoveShadow(ImageData source, ShadowRemovalOptions options);

    ImageData AddWatermark(ImageData source, WatermarkOptions options);

    ImageData Bitwise(ImageData first, ImageData second, BitwiseOperator operation);

    ImageData BitwiseNot(ImageData source);

    ImageData CreateMask(int width, int height, MaskOptions options);

    ImageData FilterBits(ImageData source, int mask, bool normalize, BitDepthMode mode);

    ImageData CombineBitPlanes(
        ImageData source, int bitA, int bitB, BitPlaneOperation operation, BitPlaneScale scale, BitDepthMode mode);

    ImageData ShiftBits(ImageData source, ShiftDirection direction, int amount);
}
