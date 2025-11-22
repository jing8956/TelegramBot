using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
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

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<Worker>();
builder.Services.AddHostedService(static provider => provider.GetRequiredService<Worker>());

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

app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/bot", OnUpdate)
    .RequireAuthorization(builder => builder.AddAuthenticationSchemes("Telegram").RequireAuthenticatedUser());

app.Run();

static IResult OnUpdate([FromServices] Worker worker, [FromBody] Update update)
{
    if(!worker.OnUpdate(update))
    {
        // Worker is stopping
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    return Results.Ok();
}