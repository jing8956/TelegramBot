using System.Diagnostics.CodeAnalysis;

namespace TelegramBot.Caching;

internal interface ISlidingCache<Key, Value> where Key : notnull
{
    Value GetOrCreate(Key key, Func<Key, Value> createFactory);
    bool Delete(Key key, [MaybeNullWhen(false)] out Value value);
}
