using Telegram.Bot.Types;
using TelegramBot.Caching;

namespace TelegramBot.Services;

internal class NewMemberChallengeService
{
    private readonly record struct Key
    {
        public long ChatId { get; init; }
        public long UserId { get; init; }
    }

    public class Record
    {
        private readonly TaskCompletionSource<bool> _challengeSource = new();
        private readonly TaskCompletionSource<string?> _answerSource = new();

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

    private readonly ISlidingCache<Key, Record> _cache;

    public NewMemberChallengeService(ISlidingCacheFactory cacheFactory)
    {
        _cache = cacheFactory.Create<Key, Record>();
    }

    public Record GetRecord(Chat chat, User user) => GetRecord(chat.Id, user.Id);

    public Record GetRecord(long chatId, long userId)
    {
        var key = new Key()
        {
            ChatId = chatId,
            UserId = userId
        };

        return _cache.GetOrCreate(key, static _ => new Record());
    }
}
