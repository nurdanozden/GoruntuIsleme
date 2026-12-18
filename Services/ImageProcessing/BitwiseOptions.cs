namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>İki görüntü arasında piksel piksel uygulanan mantıksal operatör.</summary>
public enum BitwiseOperator
{
    /// <summary>P1 &amp; P2: maskenin beyaz (255) yeri korunur, siyah (0) yeri 0 olur.</summary>
    And,

    /// <summary>P1 | P2: maskenin beyaz yeri 255 olur, siyah yeri korunur.</summary>
    Or,

    /// <summary>P1 ^ P2: aynı olan bitler 0, farklı olanlar 1; maskenin beyaz yerinde negatif verir.</summary>
    Xor,

    /// <summary>~(P1 &amp; P2).</summary>
    Nand,

    /// <summary>~(P1 | P2).</summary>
    Nor,
}

public enum MaskShape
{
    Circle,
    Rectangle,
}

/// <summary>Otomatik oluşturulan siyah zeminli, beyaz şekilli maske. Tüm değerler 0–1 arası orandır.</summary>
/// <param name="Width">Dikdörtgende görüntü genişliğinin, dairede (çap olarak) kısa kenarın oranı.</param>
/// <param name="Height">Dikdörtgende görüntü yüksekliğinin oranı; dairede kullanılmaz.</param>
/// <param name="CenterX">Şeklin merkezi, görüntü genişliğinin oranı.</param>
/// <param name="CenterY">Şeklin merkezi, görüntü yüksekliğinin oranı.</param>
public sealed record MaskOptions(MaskShape Shape, double Width, double Height, double CenterX = 0.5, double CenterY = 0.5);

/// <summary>İki bit düzlemi arasındaki işlem.</summary>
public enum BitPlaneOperation
{
    /// <summary>A + B, 255'e kırpılır.</summary>
    Add,

    /// <summary>|A − B|.</summary>
    Subtract,
}

/// <summary>Bit düzlemi aritmetiğinde aktif (1) bitin değeri; 0 biti her zaman 0'dır.</summary>
public enum BitPlaneScale
{
    /// <summary>Aktif bit 255 olur; düşük bitler de görünür.</summary>
    Visible,

    /// <summary>Aktif bit gerçek ağırlığını (2ⁿ) taşır.</summary>
    Weighted,
}

public enum ShiftDirection
{
    /// <summary>v &lt;&lt; n (× 2ⁿ).</summary>
    Left,

    /// <summary>v &gt;&gt; n (÷ 2ⁿ).</summary>
    Right,
}
