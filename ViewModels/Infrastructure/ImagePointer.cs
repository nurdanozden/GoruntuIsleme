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

/// <summary>
/// Görüntü paneli üzerindeki fare olayı. X ve Y görüntünün PİKSEL koordinatlarındadır
/// (ekran ölçeklemesinden bağımsız, alt piksel hassasiyetinde).
/// </summary>
/// <param name="Scale">
/// Bir ekran biriminin (DIP) kaç görüntü pikseline karşılık geldiği. Sürükleme eşiği gibi ekran tabanlı
/// mesafeleri görüntü pikseline çevirmek için kullanılır (büyük görsel küçültülerek gösterildiğinde &gt; 1).
/// </param>
public sealed record ImagePointerInfo(ImagePointerAction Action, double X, double Y, double Scale = 1);
