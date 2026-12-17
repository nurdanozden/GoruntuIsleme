using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.ViewModels.Tools;

/// <summary>
/// İşlenmiş görüntü üzerinde fareyle çalışan bir parametre (iki noktalı seçim, N noktalı seçim…).
/// Kart açıkken ana ViewModel fare olaylarını buna iletir ve ürettiği önizlemeyi görüntünün üzerine çizer.
/// </summary>
public interface ICanvasInteraction
{
    /// <summary>Fareyle seçim modu açık mı (açıkken imleç artı olur, tıklamalar bu parametreye gider).</summary>
    bool IsArmed { get; set; }

    /// <summary>
    /// true ise seçim modu açıkken kartın önizlemesi gizlenir: kullanıcı mevcut görüntüye tıklar
    /// (ör. kaldırılacak arka plan rengini seçerken arka plan görünmelidir).
    /// </summary>
    bool HidesPreviewWhileArmed => false;

    /// <summary>Fare olayını yorumlar; seçim modu kapalıysa false döner.</summary>
    bool HandlePointer(ImagePointerInfo info, int width, int height, OperationArguments args);

    /// <summary>Esc: süren hareketi, yoksa seçim modunu iptal eder. Hiçbir şey yapılmadıysa false.</summary>
    bool Cancel();

    /// <summary>Görüntü boyutu değişti: eski koordinatlara ait seçim temizlenir.</summary>
    void OnImageSizeChanged();

    /// <summary>Görüntü üzerine çizilecek önizleme.</summary>
    CanvasOverlayScene BuildScene(int width, int height, OperationArguments args);

    /// <summary>Önizleme çizimi değişti (fare hareketi dahil).</summary>
    event EventHandler? OverlayChanged;
}
