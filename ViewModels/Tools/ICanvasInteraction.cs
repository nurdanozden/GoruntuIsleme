using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

public interface ICanvasInteraction
{
    bool IsArmed { get; set; }

    bool HidesPreviewWhileArmed => false;

    bool HandlePointer(ImagePointerInfo info, int width, int height, OperationArguments args);

    bool Cancel();

    void OnImageSizeChanged();

    CanvasOverlayScene BuildScene(int width, int height, OperationArguments args);

    event EventHandler? OverlayChanged;
}
