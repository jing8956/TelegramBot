using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;

namespace TelegramBot.Caching;

internal class SlidingCache<Key, Value> : ISlidingCache<Key, Value> where Key : notnull
{
    private long _lastExpirationScan;
    private readonly TimeProvider _timeProvider;
    private readonly SlidingCacheOptions _options;
    private readonly ConcurrentDictionary<Key, Record> _dictionary = new();

    private readonly struct Record
    {
        public Value Value { get; init; }

        public long LastAccessed { get; init; }
    }

    private readonly struct State
    {
        public Func<Key, Value> AddValueFactory { get; init; }

        public long Timestamp { get; init; }
    }

    public SlidingCache(TimeProvider timeProvider, IOptions<SlidingCacheOptions> options)
    {
        _timeProvider = timeProvider;
        _options = options.Value;
    }

    public Value GetOrCreate(Key key, Func<Key, Value> addValueFactory)
    {
        var state = new State()
        {
            AddValueFactory = addValueFactory,
            Timestamp = _timeProvider.GetTimestamp()
        };

        var record = _dictionary.AddOrUpdate(key,
            addValueFactory: static (key, state) =>
            {
                return new Record()
                {
                    Value = state.AddValueFactory(key),
                    LastAccessed = state.Timestamp
                };
            },
            updateValueFactory: static (_, record, state) =>
            {
                return new Record()
                {
                    Value = record.Value,
                    LastAccessed = state.Timestamp
                };
            }, state);

        StartScanForExpiredItemsIfNeeded();

        return record.Value;
    }

    public bool Delete(Key key, [MaybeNullWhen(false)] out Value value)
    {
        if (_dictionary.Remove(key, out var record))
        {
            value = record.Value;
            return true;
        }
        else
        {
            value = default;
            return false;
        }
    }

    // https://source.dot.net/#Microsoft.Extensions.Caching.Memory/MemoryCache.cs,387
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StartScanForExpiredItemsIfNeeded()
    {
        var now = _timeProvider.GetTimestamp();

        if (_options.ExpirationScanFrequency < _timeProvider.GetElapsedTime(_lastExpirationScan, now))
        {
            _lastExpirationScan = now;
            Task.Factory.StartNew(static state => ((SlidingCache<Key, Value>)state!).ScanForExpiredItems(), this,
                CancellationToken.None, TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
        }
    }

    // https://source.dot.net/#Microsoft.Extensions.Caching.Memory/MemoryCache.cs,464
    private void ScanForExpiredItems()
    {
        var now = _lastExpirationScan = _timeProvider.GetTimestamp();

        foreach (var item in _dictionary)
        {
            var value = item.Value;

            if (_timeProvider.GetElapsedTime(value.LastAccessed, now) > _options.SlidingExpiration)
            {
                _dictionary.TryRemove(item);
            }
        }
    }
}
