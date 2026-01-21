using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Telegram.Bot.Types;

namespace TelegramBot.Services;

internal class NewMemberChallengeService
{
    private readonly record struct RecordKey
    {
        public long ChatId { get; init; }
        public long UserId { get; init; }
    }

    public class Record
    {
        private readonly TaskCompletionSource<bool> _challengeSource = new();
        private readonly TaskCompletionSource<string?> _answerSource = new();

        public long LastAccessed { get; set; }

        public bool TrySetChallengeResult(bool result) => _challengeSource.TrySetResult(result);

        public async ValueTask<string?> WaitAnswer(TimeSpan timeout)
        {
            var _answerTask = _answerSource.Task;

            if (_answerTask.IsCompletedSuccessfully)
            {
                return _answerTask.Result;
            }

            try
            {
                return await _answerSource.Task.WaitAsync(timeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return null;
            }
        }

        public async ValueTask<bool> WaitChallenge(string? answer, TimeSpan timeout)
        {
            _answerSource.TrySetResult(answer);

            var _challengeTask = _challengeSource.Task;
            if (_challengeTask.IsCompletedSuccessfully)
            {
                return _challengeTask.Result;
            }

            try
            {
                return await _challengeTask.WaitAsync(timeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                TrySetChallengeResult(true);
                return true;
            }
        }
    }

    private long _lastExpirationScan;
    private readonly ConcurrentDictionary<RecordKey, Record> _dictionary = new();
    private readonly TimeProvider _timeProvider;

    public NewMemberChallengeService(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public Record GetRecord(Chat chat, User user) => GetRecord(chat.Id, user.Id);

    public Record GetRecord(long chatId, long userId)
    {
        var key = new RecordKey()
        {
            ChatId = chatId,
            UserId = userId
        };

        var result = _dictionary.AddOrUpdate(key,
            addValueFactory: static (_, timeProvider) =>
            {
                return new Record()
                {
                    LastAccessed = timeProvider.GetTimestamp()
                };
            },
            updateValueFactory: static (_, record, timeProvider) =>
            {
                record.LastAccessed = timeProvider.GetTimestamp();
                return record;
            }, _timeProvider);

        StartScanForExpiredItemsIfNeeded();

        return result;
    }

    // https://source.dot.net/#Microsoft.Extensions.Caching.Memory/MemoryCache.cs,387
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StartScanForExpiredItemsIfNeeded()
    {
        var now = _timeProvider.GetTimestamp();

        if (TimeSpan.FromMinutes(1) < _timeProvider.GetElapsedTime(_lastExpirationScan, now))
        {
            _lastExpirationScan = now;
            Task.Factory.StartNew(static state => ((NewMemberChallengeService)state!).ScanForExpiredItems(), this,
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

            if (_timeProvider.GetElapsedTime(value.LastAccessed, now) > TimeSpan.FromMinutes(10))
            {
                _dictionary.TryRemove(item);
            }
        }
    }
}
