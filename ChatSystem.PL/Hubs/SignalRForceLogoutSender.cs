using ChatSystem.BLL.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace ChatSystem.PL.Hubs
{
    public class SignalRForceLogoutSender : IForceLogoutSender
    {
        private readonly IHubContext<ChatHub> _chatHub;
        private readonly IHubContext<NotificationHub> _notificationHub;
        private readonly UserConnectionTracker _tracker;

        public SignalRForceLogoutSender(
            IHubContext<ChatHub> chatHub,
            IHubContext<NotificationHub> notificationHub,
            UserConnectionTracker tracker)
        {
            _chatHub = chatHub;
            _notificationHub = notificationHub;
            _tracker = tracker;
        }

        public async Task ForceLogoutAsync(string userId, string reason)
        {
            var payload = new { reason };

            await _chatHub.Clients.User(userId).SendAsync("ForceLogout", payload);
            await _notificationHub.Clients.User(userId).SendAsync("ForceLogout", payload);

            // Let the message reach the client, then close every open connection of this user
            await Task.Delay(200);
            foreach (var context in _tracker.GetContexts(userId))
            {
                context.Abort();
            }
        }
    }
}
