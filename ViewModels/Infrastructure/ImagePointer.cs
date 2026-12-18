namespace GoruntuIsleme.ViewModels.Infrastructure;

public enum ImagePointerAction
{
    Move,
    Leave,
    LeftDown,
    LeftUp,
    RightDown,
    DoubleClick,
}

public sealed record ImagePointerInfo(ImagePointerAction Action, double X, double Y, double Scale = 1);
