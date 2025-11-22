namespace TelegramBot;

internal static partial class Log
{
    [LoggerMessage(LogLevel.Information, "Deleting message '{MessageId}'.")]
    public static partial void DeletingMessage(ILogger logger, int messageId);

    [LoggerMessage(LogLevel.Error, "Handle message '{MessageId}' failed.")]
    public static partial void HandlerMessageFailed(ILogger logger, Exception exception, int messageId);
}
