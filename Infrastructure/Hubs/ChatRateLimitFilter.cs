using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using System.Threading.RateLimiting;

namespace Infrastructure.Hubs;

public sealed class ChatRateLimitFilter(IMemoryCache cache) : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocation, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var userId = invocation.Context.UserIdentifier ?? throw new HubException("Kimlik dogrulanamadi.");
        var key = $"chat-rate:{userId}";
        FixedWindowRateLimiter limiter;
        lock (cache)
        {
            limiter = cache.GetOrCreate(key, entry =>
            {
                entry.SlidingExpiration = TimeSpan.FromMinutes(5);
                var value = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true
                });
                entry.RegisterPostEvictionCallback((_, resource, _, _) => (resource as IDisposable)?.Dispose());
                return value;
            })!;
        }
        using var lease = limiter.AttemptAcquire();
        if (!lease.IsAcquired) throw new HubException("Cok fazla sohbet islemi. Biraz bekleyip tekrar deneyin.");
        return await next(invocation);
    }
}
