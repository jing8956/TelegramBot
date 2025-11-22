using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.ObjectPool;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBot;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

var builder = WebApplication.CreateSlimBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    var redisConnectionString = builder.Configuration.GetConnectionString("redis");
    if (redisConnectionString is not null)
    {
        var redis = StackExchange.Redis.ConnectionMultiplexer.Connect(redisConnectionString);
        builder.Services.AddDataProtection().SetApplicationName("TelegramBot")
            .PersistKeysToStackExchangeRedis(redis);
    }
}

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonSerializerContext.Default);
});

builder.Services.Configure<AppOptions>(builder.Configuration);
builder.Services.AddSingleton<IValidateOptions<AppOptions>, AppOptions>();

builder.Services.TryAddSingleton(ObjectPool.Create(new StringBuilderPooledObjectPolicy()));
builder.Services.AddTransient<HttpMessageTraceHandle>();

builder.Services.AddHttpClient(nameof(TelegramBotClient))
    .ConfigureHttpClient(client => client.Timeout = Timeout.InfiniteTimeSpan)
    .AddHttpMessageHandler<HttpMessageTraceHandle>()
    .AddTypedClient(static (httpClient, provider) =>
    {
        var token = provider.GetRequiredService<IOptions<AppOptions>>().Value.BotToken;
        return new TelegramBotClient(token, httpClient);
    })
    .AddStandardResilienceHandler();

builder.Services.ConfigureTelegramBot<JsonOptions>(options => options.SerializerOptions);

builder.Services.AddHostedService<AppHostedService>();

builder.Services.AddAuthentication()
   .AddScheme<HeaderAuthenticationSchemeOptions, HeaderAuthenticationHandler>("Telegram", static options =>
   {
       options.Header = "X-Telegram-Bot-Api-Secret-Token";
       options.Value = Environment.GetEnvironmentVariable(nameof(AppOptions.BotWebhookSecretToken))!;
       options.Name = "telegram";
       options.Role = "telegram";
   });
builder.Services.AddAuthorization();
builder.Services.AddMemoryCache();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/bot", OnUpdate)
    .RequireAuthorization(builder => builder.AddAuthenticationSchemes("Telegram").RequireAuthenticatedUser());

app.Run();

static void GetNotifyAutoDeleteDelay(out TimeSpan delay)
{
    var delayStr = Environment.GetEnvironmentVariable(nameof(AppOptions.NotifyAutoDeleteDelay));
    if (int.TryParse(delayStr, out var s))
    {
        delay = TimeSpan.FromSeconds(s);
        return;
    }
    if (TimeSpan.TryParse(delayStr, out delay)) return;
    delay = TimeSpan.FromSeconds(60);
}

async static ValueTask DeleteLeftMemberMessage(TelegramBotClient bot, long chatId, Message message, ILogger logger)
{
    Log.DeletingMessage(logger, message.Id);
    await bot.DeleteMessage(chatId, message.Id);

    GetNotifyAutoDeleteDelay(out var delay);

    if (delay == TimeSpan.Zero) return;
    var notify = await bot.SendMessage(chatId, "已删除一条非成员消息。");

    if (delay == Timeout.InfiniteTimeSpan) return;
    await Task.Delay(delay);
    await bot.DeleteMessage(chatId, notify.Id);
}

async static ValueTask ProcessUpdate(TelegramBotClient bot, ILogger logger, Update update)
{
    if (logger.IsEnabled(LogLevel.Debug))
    {
        var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Update));
        var updateJson = JsonSerializer.Serialize(update, typeInfo);
        logger.LogDebug("Recive update: '{Json}'.", updateJson);
    }

    if (update.Message is null) return;
    var message = update.Message;
    
    if (message.Chat.Username == "kancollekure")
    {
        if (message.ReplyToMessage != null) return;

        var chatId = message.Chat.Id;
        var fromUserId = message.From!.Id!;

        try
        {
            var member = await bot.GetChatMember(chatId, fromUserId);

            if (logger.IsEnabled(LogLevel.Debug))
            {
                var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(ChatMember));
                var memberJson = JsonSerializer.Serialize(member, typeInfo);
                logger.LogDebug("Get member result '{Json}'.", memberJson);
            }

            if (member.Status == Telegram.Bot.Types.Enums.ChatMemberStatus.Left)
            {
                await DeleteLeftMemberMessage(bot, chatId, message, logger);
            }
        }
        catch (Exception e)
        {
            Log.HandlerMessageFailed(logger, e, message.Id);
            await bot.SendMessage(chatId, $"报错ㄌ：\"{e.Message}\"。");
        }
    }

    if (message.Chat.Type == Telegram.Bot.Types.Enums.ChatType.Private)
    {
        if (message.Sticker is not null)
        {
            var chatId = message.Chat.Id;

            try
            {
                var fileId = message.Sticker.FileId;
                using var file = new MemoryStream();
                var fileInfo = await bot.GetInfoAndDownloadFile(fileId, file);

                file.Position = 0;
                var fileName = Path.GetFileName(fileInfo.FilePath);
                var inputFile = InputFile.FromStream(file, fileName);
                await bot.SendDocument(chatId, inputFile,
                    disableContentTypeDetection: true,
                    replyParameters: new ReplyParameters() { MessageId = message.Id });
            }
            catch (Exception e)
            {
                Log.HandlerMessageFailed(logger, e, message.Id);
                await bot.SendMessage(chatId, $"报错ㄌ：\"{e.Message}\"。");
            }
        }
    }
}

async static ValueTask<IResult> OnUpdate(
    [FromServices] TelegramBotClient bot,
    [FromServices] IMemoryCache cache,
    [FromServices] ILogger<App> logger,
    [FromBody] Update update)
{
    var key = $"TelegramUpdate_{update.Id}";
    var _ = cache.GetOrCreate(key, entity =>
    {
        entity.SetPriority(CacheItemPriority.Low);
        return ProcessUpdate(bot, logger, update);
    });

    return Results.Ok();
}
