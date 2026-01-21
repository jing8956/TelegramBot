using Microsoft.Extensions.Options;

namespace TelegramBot.Caching;

internal class SlidingCacheOptions : IOptions<SlidingCacheOptions>
{
    public TimeSpan ExpirationScanFrequency { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan SlidingExpiration { get; init; } = TimeSpan.FromMinutes(10);

    SlidingCacheOptions IOptions<SlidingCacheOptions>.Value => this;
}
