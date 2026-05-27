using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TelegramBot.Extensions;

internal static class TelegramBotClientExtensions
{
    private static readonly TimeSpan _defaultBanDuration = TimeSpan.FromHours(12);
    private static readonly TimeSpan _defaultNotifyDelay = TimeSpan.FromSeconds(15);

    extension(ITelegramBotClient client)
    {
        /// <summary>
        /// 封禁成员。
        /// </summary>
        /// <remarks>
        /// 默认封禁时长为 12 小时，并阻止被封禁成员回看被封禁前的历史消息记录。
        /// </remarks>
        /// <param name="chatId">目标聊天的唯一标识符。</param>
        /// <param name="userId">要封禁的成员的唯一标识符。</param>
        /// <returns>表示异步操作的任务。</returns>
        public Task BanChatMemberDefault(long chatId, long userId)
        {
            var untilDate = DateTime.UtcNow.Add(_defaultBanDuration);
            // revokeMessages 参数，只是用来让**被移除的用户**无法让它保留被踢出前的历史消息记录（删除它的消息记录）。
            // 并非用来删除已经发送的消息，所以需要自行解决 SPAM 拼网速发送的消息。
            return client.BanChatMember(chatId, userId, untilDate, true);
        }

        /// <summary>
        /// 删除消息，如果消息不存在则忽略错误。
        /// </summary>
        /// <param name="chatId">目标聊天的唯一标识符。</param>
        /// <param name="messageId">要删除的消息的唯一标识符。</param>
        /// <returns>表示异步操作的任务。</returns>
        public async Task DeleteMessageIfExists(long chatId, int messageId)
        {
            try
            {
                await client.DeleteMessage(chatId, messageId).ConfigureAwait(false);
            }
            catch (ApiRequestException e) when (e.ErrorCode == 400
                 && e.Message.Equals("Bad Request: message to delete not found", StringComparison.Ordinal))
            {
                // 已经被删除了，忽略这个错误。
            }
        }

        /// <summary>
        /// 发送通知消息到指定聊天，并在延迟后将其删除。
        /// </summary>
        /// <param name="chatId">目标聊天的唯一标识符。</param>
        /// <param name="text">要发送的消息文本内容。</param>
        /// <param name="parseMode">用于解析消息文本的解析模式。</param>
        /// <param name="replyParameters">可选的回复参数。</param>
        /// <param name="delay">在删除消息前的延迟时间。</param>
        /// <returns>表示异步操作的任务。</returns>
        public async Task SendNotifyMessage(
            long chatId, string text, ParseMode parseMode = ParseMode.None,
            ReplyParameters? replyParameters = null, TimeSpan? delay = null)
        {
            var notify = await client.SendMessage(chatId, text, parseMode, replyParameters).ConfigureAwait(false);
            await Task.Delay(delay ?? _defaultNotifyDelay).ConfigureAwait(false);
            await client.DeleteMessage(chatId, notify.Id).ConfigureAwait(false);
        }
    }
}   
