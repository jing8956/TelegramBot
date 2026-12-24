using System.Collections.Frozen;

namespace TelegramBot.Services;

/// <summary>
/// Loads all configured message templates once when the application starts.
/// </summary>
internal sealed class MessageTemplateService
{
    private const string DefaultDirectory = "/etc/jing8956/telegram_bot.d";

    private static readonly FrozenDictionary<string, string> DefaultPaths =
        FrozenDictionary.Create<string, string>(
            StringComparer.Ordinal,
            [
                new("NewMemberChallenge", "new-member-challenge.txt"),
                new("NewMemberBanNotice", "new-member-ban-notice.txt"),
                new("NewMemberSuccess", "new-member-success.txt"),
                new("NewMemberError", "new-member-error.txt"),
                new("LeftMemberChallenge", "left-member-challenge.txt"),
                new("LeftMemberBanNotice", "left-member-ban-notice.txt"),
                new("LeftMemberSuccess", "left-member-success.txt"),
                new("LeftMemberNotMemberNotice", "left-member-not-member-notice.txt"),
                new("LeftMemberError", "left-member-error.txt"),
                new("PingReply", "ping-reply.txt"),
                new("StickerSetNameError", "sticker-set-name-error.txt"),
                new("StickerDownloadProgress", "sticker-download-progress.txt"),
                new("StickerUploadProgress", "sticker-upload-progress.txt"),
                new("StickerDownloadError", "sticker-download-error.txt"),
                new("StickerReplayError", "sticker-replay-error.txt")
            ]);

    private readonly FrozenDictionary<string, string?> _templates;

    public MessageTemplateService(IConfiguration configuration)
    {
        var directory = configuration["Paths:MessageTemplateDirectory"] ?? DefaultDirectory;
        var templates = new Dictionary<string, string?>(DefaultPaths.Count, StringComparer.Ordinal);

        foreach (var (name, defaultPath) in DefaultPaths)
        {
            // Environment-provided template contents take precedence over file-based templates.
            var configuredContent = configuration[$"MessageTemplateContents:{name}"];
            if (configuredContent is not null)
            {
                templates.Add(name, configuredContent);
                continue;
            }

            var configuredPath = configuration[$"MessageTemplates:{name}"] ?? defaultPath;
            var path = Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(directory, configuredPath);

            templates.Add(name, File.Exists(path) ? File.ReadAllText(path) : null);
        }

        _templates = FrozenDictionary.Create<string, string?>(
            StringComparer.Ordinal,
            [.. templates]);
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
