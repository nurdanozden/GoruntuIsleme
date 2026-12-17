using System.Diagnostics;

namespace GoruntuIsleme.ViewModels.Infrastructure;

/// <summary>
/// Asenkron işleri sırayla çalıştırır; bir iş sürerken gelen isteklerden yalnızca EN SONUNCUSU saklanır.
/// Sürgü sürüklenirken saniyede onlarca istek gelse de aynı anda tek hesaplama yapılır ve
/// her hesaplama bitince en güncel değerle devam edilir (canlı önizleme ve histogram için).
/// UI iş parçacığından çağrılmalıdır.
/// </summary>
public sealed class LatestOnlyRunner
{
    private Func<Task>? _pending;
    private bool _isRunning;

    public async void Post(Func<Task> job)
    {
        _pending = job;
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        try
        {
            while (_pending is { } next)
            {
                _pending = null;
                try
                {
                    await next();
                }
                catch (Exception ex)
                {
                    // İşler kendi hatalarını yönetir; buraya düşen beklenmeyen hata döngüyü durdurmamalı.
                    Debug.WriteLine(ex);
                }
            }
        }
        finally
        {
            _isRunning = false;
        }
    }

    /// <summary>Bekleyen (henüz başlamamış) işi iptal eder; çalışan iş tamamlanır.</summary>
    public void CancelPending() => _pending = null;
}
