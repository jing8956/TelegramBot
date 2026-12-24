using System.Collections.Concurrent;

namespace TelegramBot.Services;

/// <summary>
/// Reads each message template at most once and keeps its content for the lifetime of the process.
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
            ["StickerDownloadError"] = "sticker-download-error.txt"
        };

    private readonly string _directory;
    private readonly IConfiguration _configuration;
    private readonly ConcurrentDictionary<string, Lazy<string>> _templates = new(StringComparer.Ordinal);

    public MessageTemplateService(IConfiguration configuration)
    {
        _configuration = configuration;
        _directory = configuration["Paths:MessageTemplateDirectory"] ?? DefaultDirectory;
    }

    public string Get(string name, string defaultContent)
    {
        return _templates.GetOrAdd(name, _ => new Lazy<string>(
            () => Load(name, defaultContent), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private string Load(string name, string defaultContent)
    {
        var configuredPath = _configuration[$"MessageTemplates:{name}"]
            ?? (DefaultPaths.TryGetValue(name, out var defaultPath) ? defaultPath : $"{name}.txt");
        var path = Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(_directory, configuredPath);

        return File.Exists(path) ? File.ReadAllText(path) : defaultContent;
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
