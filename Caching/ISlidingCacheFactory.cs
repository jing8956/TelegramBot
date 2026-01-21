namespace TelegramBot.Caching;

internal interface ISlidingCacheFactory
{
    ISlidingCache<Key, Value> Create<Key, Value>(SlidingCacheOptions? options = null) where Key : notnull;
}
