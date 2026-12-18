using System.Diagnostics;

namespace GoruntuIsleme.ViewModels.Infrastructure;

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
                    Debug.WriteLine(ex);
                }
            }
        }
        finally
        {
            _isRunning = false;
        }
    }

    public void CancelPending() => _pending = null;
}
