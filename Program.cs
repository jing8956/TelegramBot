using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBot;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonSerializerContext.Default);
});

builder.Services.Configure<AppOptions>(builder.Configuration);
builder.Services.AddSingleton<IValidateOptions<AppOptions>, AppOptions>();

builder.Services.AddHttpClient(nameof(TelegramBotClient))
    .AddTypedClient(static (httpClient, provider) =>
    {
        var token = provider.GetRequiredService<IOptions<AppOptions>>().Value.BotToken;
        return new TelegramBotClient(token, httpClient);
    });
builder.Services.ConfigureTelegramBot<JsonOptions>(options => options.SerializerOptions);

builder.Services.AddHostedService<AppHostedService>();

builder.Services.AddAuthentication()
   .AddScheme<HeaderAuthenticationSchemeOptions, HeaderAuthenticationHandler>("Telegram", static options =>
   {
       options.Header = "X-Telegram-Bot-Secret-Token";
       options.Value = Environment.GetEnvironmentVariable(nameof(AppOptions.BotWebhookSecretToken))!;
   });
builder.Services.AddSingleton<HeaderAuthenticationHandler>();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/bot", OnUpdate)
    .RequireAuthorization(builder => builder.AddAuthenticationSchemes("Telegram").RequireAuthenticatedUser());

app.Run();

async static ValueTask<IResult> OnUpdate(
    [FromServices] TelegramBotClient bot,
    [FromServices] ILogger<App> logger,
    [FromBody] Update update,
    CancellationToken cancellationToken = default)
{
    if (logger.IsEnabled(LogLevel.Debug))
    {
        var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Update));
        var updateJson = JsonSerializer.Serialize(update, typeInfo);
        logger.LogDebug("Recive: '{Json}'.", updateJson);
    }

    if (update.Message is null) return Results.Ok();
    if (update.Message.Text is null) return Results.Ok();
    var message = update.Message;

    if (message.Chat.Username == "kancollekure")
    {
        if (message.ReplyToMessage != null) return Results.Ok();

        var chatId = message.Chat.Id;
        var fromUserId = message.From!.Id!;
        var member = await bot.GetChatMember(chatId, fromUserId, cancellationToken);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(ChatMember));
            var memberJson = JsonSerializer.Serialize(member, typeInfo);
            logger.LogDebug("Get member result '{Json}'.", memberJson);
        }

        if (member.Status == Telegram.Bot.Types.Enums.ChatMemberStatus.Left)
        {
            await bot.DeleteMessage(chatId, message.Id, cancellationToken);
            var notify = await bot.SendMessage(chatId, "已删除一条非成员消息。");
            await Task.Delay(TimeSpan.FromSeconds(60), cancellationToken);
            await bot.DeleteMessage(chatId, notify.Id, cancellationToken);
        }
    }

    return Results.Ok();
}
