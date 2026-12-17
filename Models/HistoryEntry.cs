namespace GoruntuIsleme.Models;

/// <summary>
/// İşlem geçmişindeki bir durum: görüntü ve onu üreten işlemin adı.
/// </summary>
public sealed record HistoryEntry(string OperationName, ImageData Image);
