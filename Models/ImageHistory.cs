namespace GoruntuIsleme.Models;

/// <summary>
/// Geri Al / Yinele yığınlarını yöneten işlem geçmişi.
/// Bellek kullanımını sınırlamak için en fazla <see cref="Capacity"/> adet geri alma adımı tutar.
/// </summary>
public sealed class ImageHistory
{
    private readonly LinkedList<HistoryEntry> _undo = new();
    private readonly Stack<HistoryEntry> _redo = new();

    public ImageHistory(int capacity = 20)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        Capacity = capacity;
    }

    public int Capacity { get; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// Yeni bir işlem uygulanmadan hemen önceki durumu kaydeder. Yinele yığını temizlenir.
    /// </summary>
    public void Push(HistoryEntry previousState)
    {
        ArgumentNullException.ThrowIfNull(previousState);

        _undo.AddLast(previousState);
        if (_undo.Count > Capacity)
        {
            _undo.RemoveFirst();
        }
        _redo.Clear();
    }

    /// <summary>Bir önceki durumu döndürür; mevcut durum Yinele yığınına alınır.</summary>
    public HistoryEntry? Undo(HistoryEntry current)
    {
        if (_undo.Last is not { } node)
        {
            return null;
        }

        _undo.RemoveLast();
        _redo.Push(current);
        return node.Value;
    }

    /// <summary>Geri alınan durumu yeniden döndürür; mevcut durum Geri Al yığınına alınır.</summary>
    public HistoryEntry? Redo(HistoryEntry current)
    {
        if (!_redo.TryPop(out var next))
        {
            return null;
        }

        _undo.AddLast(current);
        return next;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}
