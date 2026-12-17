namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Tek bir RGB renk kanalı.</summary>
public enum ColorChannel
{
    Red,
    Green,
    Blue,
}

/// <summary>
/// Kanal sırası değiştirme kombinasyonları. Ad, çıktının (R, G, B) kanallarına sırasıyla
/// hangi girdi kanalının yazılacağını belirtir. Örn. <see cref="GRB"/>: (R', G', B') = (G, R, B).
/// </summary>
public enum ChannelOrder
{
    GRB,
    RBG,
    GBR,
    BRG,
    BGR,
}

/// <summary>Örnekleme / mozaik çıktısının boyutu.</summary>
public enum SamplingOutput
{
    /// <summary>Her blok, orijinal boyutta blok kadar alanı kaplayacak şekilde ölçeklenir.</summary>
    OriginalSize,

    /// <summary>Her blok tek bir piksel olur (gerçek, küçültülmüş piksel boyutu).</summary>
    Reduced,
}

/// <summary>Bit derinliği azaltmanın ve bit düzlemi işlemlerinin uygulanacağı renk uzayı.</summary>
public enum BitDepthMode
{
    Grayscale,
    Rgb,
}

/// <summary>Aralık eşikleme modu.</summary>
public enum ThresholdMode
{
    /// <summary>Gri değer aralıktaysa korunur, değilse 0 (çıktı gri tonludur).</summary>
    Grayscale,

    /// <summary>Her kanal kendi [Min, Max] aralığıyla ayrı ayrı eşiklenir.</summary>
    PerChannel,
}

/// <summary>Kontrast germe modu.</summary>
public enum ContrastMode
{
    /// <summary>Önce gri tona çevrilir, gri değer gerilir.</summary>
    Grayscale,

    /// <summary>R, G, B kanallarına aynı [X1, X2] sınırı uygulanır.</summary>
    RgbCommon,

    /// <summary>R, G, B kanallarının her biri kendi [X1, X2] sınırıyla gerilir.</summary>
    PerChannel,
}

/// <summary>Bir kanal için [Low, High] değer aralığı (0–255).</summary>
public readonly record struct ChannelBounds(int Low, int High)
{
    /// <summary>Sınırları 0–255'e sıkıştırır ve Low ≤ High olacak şekilde sıralar.</summary>
    public (int Low, int High) Normalized()
    {
        int low = Math.Clamp(Math.Min(Low, High), 0, 255);
        int high = Math.Clamp(Math.Max(Low, High), 0, 255);
        return (low, high);
    }

    public override string ToString() => $"[{Low}, {High}]";
}

/// <summary>Poligon (ROI) içine uygulanacak ayarlar.</summary>
/// <param name="Brightness">Tüm kanallara eklenen sabit (−255…+255).</param>
/// <param name="Contrast">Kontrast çarpanı: yeni = (eski − 128) × k + 128 (1 = değişiklik yok).</param>
public sealed record RegionAdjustment(int Brightness, double Contrast, int RedShift, int GreenShift, int BlueShift);
