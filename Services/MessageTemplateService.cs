using System.Collections.Concurrent;

namespace TelegramBot.Services;

/// <summary>
/// Loads message templates on first use and keeps their contents for the lifetime of the process.
/// </summary>
internal sealed class MessageTemplateService
{
    private const string DefaultDirectory = "/etc/jing8956/telegram_bot.d";
    private readonly string _directory;
    private readonly IConfiguration _configuration;
    private readonly ConcurrentDictionary<string, string> _templates = new(StringComparer.Ordinal);

    public MessageTemplateService(IConfiguration configuration)
    {
        _configuration = configuration;
        _directory = configuration["Paths:MessageTemplateDirectory"] ?? DefaultDirectory;
    }

    public string Get(string name, string defaultContent)
    {
        return _templates.GetOrAdd(name, _ =>
        {
            var configuredPath = _configuration[$"MessageTemplates:{name}"] ?? $"{name}.txt";
            var path = Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(_directory, configuredPath);

            return File.Exists(path) ? File.ReadAllText(path) : defaultContent;
        });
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
