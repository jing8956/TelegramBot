namespace TelegramBot.Handlers;

internal partial class NewMemberHandler
{
    internal class ChallangeSettings
    {
        public required List<Question> Questions { get; init; }

        public required string NewMemberMessage { get; init; }

        public required TimeSpan BanMemberDuration { get; init; }

        public required string BanMemberMessage { get; init; }
    }
}
