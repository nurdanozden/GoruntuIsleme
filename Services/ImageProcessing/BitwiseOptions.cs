namespace GoruntuIsleme.Services.ImageProcessing;

public enum BitwiseOperator
{
    And,

    Or,

    Xor,

    Nand,

    Nor,
}

public enum MaskShape
{
    Circle,
    Rectangle,
}

public sealed record MaskOptions(MaskShape Shape, double Width, double Height, double CenterX = 0.5, double CenterY = 0.5);

public enum BitPlaneOperation
{
    Add,

    Subtract,
}

public enum BitPlaneScale
{
    Visible,

    Weighted,
}

public enum ShiftDirection
{
    Left,

    Right,
}
