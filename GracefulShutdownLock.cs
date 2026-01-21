namespace TelegramBot;

internal class GracefulShutdownLock
{
    private SpinLock _stoppingLock = new();

    // [API Proposal]: Interlocked operation should allow for nint
    // https://github.com/dotnet/runtime/issues/67808
    private long _remainingToComplete;
    private bool _stopping;

    public bool Enter()
    {
        var lockTaken = false;
        try
        {
            _stoppingLock.Enter(ref lockTaken);
            if (_stopping) return false;
            Interlocked.Increment(ref _remainingToComplete);
        }
        finally
        {
            if (lockTaken) _stoppingLock.Exit();
        }

        return true;
    }

    public void Exit()
    {
        Interlocked.Decrement(ref _remainingToComplete);
    }

    public async ValueTask GracefulShutdown<T>(T progress, CancellationToken cancellationToken = default)
        where T : IProgress<long>
    {
        var lockTaken = false;
        try
        {
            _stoppingLock.Enter(ref lockTaken);
            _stopping = true;
        }
        finally
        {
            if (lockTaken) _stoppingLock.Exit();
        }

        var remainingToComplete = _remainingToComplete;
        while (remainingToComplete > 0)
        {
            progress.Report(remainingToComplete);
            await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
            remainingToComplete = _remainingToComplete;
        }
    }
}
