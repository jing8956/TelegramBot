namespace TelegramBot.Caching;

internal class SlidingCacheFactory : ISlidingCacheFactory
{
    private readonly SlidingCacheOptions _defaultOptions = new();
    private readonly TimeProvider _timeProvider;

    public SlidingCacheFactory(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public ISlidingCache<Key, Value> Create<Key, Value>(SlidingCacheOptions? options = null) where Key : notnull
    {
        options ??= _defaultOptions;
        return new SlidingCache<Key, Value>(_timeProvider, options);
    }
}
