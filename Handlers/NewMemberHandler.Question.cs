namespace TelegramBot.Handlers;

internal partial class NewMemberHandler
{
    internal class Question
    {
        public required string QuestionText { get; init; }

        public required TimeSpan Timeout { get; init; }

        public required Func<string, bool> ValidAnswer { get; init; }
    }
}
