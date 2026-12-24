using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBot;
using TelegramBot.Authentication;
using TelegramBot.Caching;
using TelegramBot.Handlers;
using TelegramBot.Services;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

var builder = WebApplication.CreateSlimBuilder(args);

builder.Configuration.AddIniFile("/etc/jing8956/telegram_bot.ini", optional: true, reloadOnChange: false);

builder.Services.AddSystemd();

builder.Services.AddHealthChecks()
    .AddResourceUtilizationHealthCheck()
    .AddApplicationLifecycleHealthCheck();

if (!builder.Environment.IsDevelopment())
{
    var section = builder.Configuration.GetSection("DataProtection");
    if (section.Exists())
    {
        var dpBuilder = builder.Services.AddDataProtection();
        var applicationName = section["ApplicationName"];
        if (!string.IsNullOrEmpty(applicationName))
        {
            dpBuilder.SetApplicationName(applicationName);
        }

        var redis = section["Redis"];
        if (!string.IsNullOrEmpty(redis))
        {
            var connectionMultiplexer = StackExchange.Redis.ConnectionMultiplexer.Connect(redis);
            dpBuilder.PersistKeysToStackExchangeRedis(connectionMultiplexer);
        }

        var path = section["FileSystem"];
        if (!string.IsNullOrEmpty(path))
        {
            dpBuilder.PersistKeysToFileSystem(new DirectoryInfo(path));
        }
    }
}

if (!string.IsNullOrEmpty(builder.Configuration["OTEL_SERVICE_NAME"]))
{
    builder.Logging.AddOpenTelemetry(static logging =>
    {
        logging.IncludeFormattedMessage = true;
        logging.IncludeScopes = true;
    });

    builder.Services.AddOpenTelemetry()
        .WithMetrics(static builder =>
        {
            builder.AddMeter(nameof(TelegramBot));
            builder.AddAspNetCoreInstrumentation();
            builder.AddHttpClientInstrumentation();
            builder.AddRuntimeInstrumentation();
            builder.AddMeter("Microsoft.Extensions.Diagnostics.HealthChecks");
            builder.AddMeter("Microsoft.Extensions.Diagnostics.ResourceMonitoring");
        })
        .WithTracing(static builder =>
        {
            builder.AddHttpClientInstrumentation();
            builder.AddAspNetCoreInstrumentation(static options =>
            {
                options.Filter = static context => context.Request.Path != "/healthz";
            });
        })
        .UseOtlpExporter();
}

builder.Services.ConfigureHttpJsonOptions(static options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonSerializerContext.Default);
});

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection("App"));
builder.Services.AddSingleton<IValidateOptions<AppOptions>, AppValidateOptions>();

builder.Services.AddHttpClient(nameof(ITelegramBotClient))
    .AddTypedClient<ITelegramBotClient>(static (httpClient, provider) =>
    {
        var options = provider.GetRequiredService<IOptions<AppOptions>>();
        var token = options.Value.BotToken;
        return new TelegramBotClient(token, httpClient);
    })
    .AddStandardResilienceHandler();

builder.Services.ConfigureTelegramBot<JsonOptions>(static options => options.SerializerOptions);

builder.Services.AddSingleton<ISlidingCacheFactory, SlidingCacheFactory>();

builder.Services.AddSingleton<MessageTemplateService>();
builder.Services.AddHostedService(static provider => provider.GetRequiredService<MessageTemplateService>());

builder.Services.AddSingleton<MemberStatusCacheService>();
builder.Services.AddSingleton<ChannelCommentChallengeService>();
builder.Services.AddSingleton<NewMemberChallengeService>();

builder.Services.AddScoped<IMessageHandler, LeftMemberMessageHandler>();
builder.Services.AddScoped<IMessageHandler, NewMemberHandler>();
builder.Services.AddScoped<IMessageHandler, ReplayStickerFileMessageHandler>();
builder.Services.AddScoped<IMessageHandler, PingMessageHandler>();

builder.Services.AddScoped<IUpdateHandler, NewMemberHandler>();
builder.Services.AddScoped<IUpdateHandler, DownloadStickerSetMessageHandler>();
builder.Services.AddScoped<IUpdateHandler, MessageUpdateHandler>();

builder.Services.AddSingleton<Worker>();
builder.Services.AddHostedService(static provider => provider.GetRequiredService<Worker>());

builder.WebHost.UseShutdownTimeout(TimeSpan.FromMinutes(10));

builder.Services.AddAuthentication()
   .AddScheme<HeaderAuthenticationSchemeOptions, HeaderAuthenticationHandler>("Telegram", static options =>
   {
       options.Header = "X-Telegram-Bot-Api-Secret-Token";
       options.Value = Environment.GetEnvironmentVariable(nameof(AppOptions.BotWebhookSecretToken))!;
       options.Name = "telegram";
       options.Role = "telegram";
   });
builder.Services.AddAuthorization();

var app = builder.Build();

app.MapHealthChecks("/healthz");

app.UseForwardedHeaders();

app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/bot", static ([FromServices] Worker worker, [FromBody] Update update) =>
{
    return worker.OnUpdate(update);
}).RequireAuthorization(static builder => builder.AddAuthenticationSchemes("Telegram").RequireAuthenticatedUser());

app.Run();
