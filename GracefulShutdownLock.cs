using System.Diagnostics.Metrics;

namespace TelegramBot;

internal class GracefulShutdownLock
{
    private readonly UpDownCounter<long> _counter;

    private SpinLock _stoppingLock = new();

    // [API Proposal]: Interlocked operation should allow for nint
    // https://github.com/dotnet/runtime/issues/67808
    private long _remainingToComplete;
    private bool _stopping;

    public GracefulShutdownLock(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(nameof(TelegramBot));
        _counter = meter.CreateUpDownCounter<long>(
            "telegram_bot.graceful_shutdown.work_item.count", unit: "work_item",
            description: "The number of work items that are currently queued to the graceful shutdown service.");
    }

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

        _counter.Add(1);

        return true;
    }

    public void Exit()
    {
        _counter.Add(-1);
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
            await Task.Delay(3000, cancellationToken).ConfigureAwait(false);
            remainingToComplete = _remainingToComplete;
        }
    }
}
