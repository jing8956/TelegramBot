namespace TelegramBot;

internal static partial class Log
{
    [LoggerMessage(LogLevel.Information, "Webhook set to '{Url}'.")]
    public static partial void SetWebhook(ILogger logger, string url);

    [LoggerMessage(LogLevel.Information, "Deleting message '{MessageId}' because the user '{UserId}' challenge failed.")]
    public static partial void DeletingMessageChallangeFailed(ILogger logger, long userId, int messageId);

    [LoggerMessage(LogLevel.Information, "Deleting message '{MessageId}' because the user '{UserId}' member status is 'left'.")]
    public static partial void DeletingMessageLeftMember(ILogger logger, long userId, int messageId);

    [LoggerMessage(LogLevel.Information, "Deleting message '{MessageId}' because the user '{UserId}' is a bot account that was not invited.")]
    public static partial void DeletingMessageNotInvitedBot(ILogger logger, long userId, int messageId);

    [LoggerMessage(LogLevel.Error, "Handle update '{UpdateId}' failed.")]
    public static partial void HandlerUpdateFailed(ILogger logger, Exception exception, int updateId);

    [LoggerMessage(LogLevel.Error, "Handle message '{MessageId}' failed.")]
    public static partial void HandlerMessageFailed(ILogger logger, Exception exception, int messageId);

    [LoggerMessage(LogLevel.Information, "Wait '{Count}' process(es) to complete.")]
    public static partial void WaitProcessToComplete(ILogger logger, long count);
}
