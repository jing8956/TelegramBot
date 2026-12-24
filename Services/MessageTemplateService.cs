namespace TelegramBot.Services;

/// <summary>
/// Loads all configured message templates once when the application starts.
/// </summary>
internal sealed class MessageTemplateService
{
    private const string DefaultDirectory = "/etc/jing8956/telegram_bot.d";

    private static readonly IReadOnlyDictionary<string, string> DefaultPaths =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["NewMemberChallenge"] = "new-member-challenge.txt",
            ["NewMemberBanNotice"] = "new-member-ban-notice.txt",
            ["NewMemberSuccess"] = "new-member-success.txt",
            ["NewMemberError"] = "new-member-error.txt",
            ["LeftMemberChallenge"] = "left-member-challenge.txt",
            ["LeftMemberBanNotice"] = "left-member-ban-notice.txt",
            ["LeftMemberSuccess"] = "left-member-success.txt",
            ["LeftMemberNotMemberNotice"] = "left-member-not-member-notice.txt",
            ["LeftMemberError"] = "left-member-error.txt",
            ["PingReply"] = "ping-reply.txt",
            ["StickerSetNameError"] = "sticker-set-name-error.txt",
            ["StickerDownloadProgress"] = "sticker-download-progress.txt",
            ["StickerUploadProgress"] = "sticker-upload-progress.txt",
            ["StickerDownloadError"] = "sticker-download-error.txt",
            ["StickerReplayError"] = "sticker-replay-error.txt"
        };

    private readonly Dictionary<string, string?> _templates = new(StringComparer.Ordinal);

    public MessageTemplateService(IConfiguration configuration)
    {
        var directory = configuration["Paths:MessageTemplateDirectory"] ?? DefaultDirectory;

        foreach (var (name, defaultPath) in DefaultPaths)
        {
            // Environment-provided template contents take precedence over file-based templates.
            var configuredContent = configuration[$"MessageTemplateContents:{name}"];
            if (configuredContent is not null)
            {
                _templates.Add(name, configuredContent);
                continue;
            }

            var configuredPath = configuration[$"MessageTemplates:{name}"] ?? defaultPath;
            var path = Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(directory, configuredPath);

            _templates.Add(name, File.Exists(path) ? File.ReadAllText(path) : null);
        }
    }

    public string Get(string name, string defaultContent)
    {
        return _templates.TryGetValue(name, out var content) && content is not null
            ? content
            : defaultContent;
    }

    public string Format(string name, string defaultContent, params (string Key, string Value)[] values)
    {
        var content = Get(name, defaultContent);
        foreach (var (key, value) in values)
        {
            content = content.Replace($"{{{{{key}}}}}", value, StringComparison.Ordinal);
        }

        return content;
    }
}
