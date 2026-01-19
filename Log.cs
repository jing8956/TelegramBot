namespace TelegramBot;

internal static partial class Log
{
    [LoggerMessage(LogLevel.Information, "Webhook set to '{Url}'.")]
    public static partial void SetWebhook(ILogger logger, string url);

    [LoggerMessage(LogLevel.Information, "Deleting message '{MessageId}'.")]
    public static partial void DeletingMessage(ILogger logger, int messageId);

    [LoggerMessage(LogLevel.Error, "Handle update '{UpdateId}' failed.")]
    public static partial void HandlerUpdateFailed(ILogger logger, Exception exception, int updateId);

    [LoggerMessage(LogLevel.Error, "Handle message '{MessageId}' failed.")]
    public static partial void HandlerMessageFailed(ILogger logger, Exception exception, int messageId);

    [LoggerMessage(LogLevel.Information, "Wait '{Count}' process(es) to complete.")]
    public static partial void WaitProcessToComplete(ILogger logger, long count);
}
