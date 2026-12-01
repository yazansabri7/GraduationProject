using System.Threading.RateLimiting;

namespace ChatSystem.PL.Hubs
{
    // Per-user send-message limit for ChatHub (same numbers as the "messages" policy of the REST endpoints)
    public class MessageRateLimiter
    {
        private readonly PartitionedRateLimiter<string> _limiter;

        public MessageRateLimiter(IConfiguration configuration)
        {
            var permitLimit = configuration.GetValue("RateLimiting:Messages:PermitLimit", 30);
            var windowSeconds = configuration.GetValue("RateLimiting:Messages:WindowSeconds", 60);

            _limiter = PartitionedRateLimiter.Create<string, string>(userId =>
                RateLimitPartition.GetFixedWindowLimiter(userId, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromSeconds(windowSeconds),
                    QueueLimit = 0
                }));
        }

        public bool TryAcquire(string userId)
        {
            using var lease = _limiter.AttemptAcquire(userId);
            return lease.IsAcquired;
        }
    }
}
