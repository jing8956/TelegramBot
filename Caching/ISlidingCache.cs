namespace TelegramBot.Caching;

internal interface ISlidingCache<Key, Value> where Key : notnull
{
    Value GetOrCreate(Key key, Func<Key, Value> createFactory);
}
