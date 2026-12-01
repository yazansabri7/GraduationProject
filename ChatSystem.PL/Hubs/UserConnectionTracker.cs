using Microsoft.AspNetCore.SignalR;

namespace ChatSystem.PL.Hubs
{
    // Open SignalR connections per user (both hubs), thread-safe
    public class UserConnectionTracker
    {
        private readonly object _lock = new();
        private readonly Dictionary<string, HashSet<string>> _connections = new();
        private readonly Dictionary<string, HubCallerContext> _contexts = new();

        public void Add(HubCallerContext context)
        {
            var userId = context.UserIdentifier;
            if (string.IsNullOrEmpty(userId))
            {
                return;
            }
            lock (_lock)
            {
                if (!_connections.ContainsKey(userId))
                {
                    _connections.Add(userId, new HashSet<string>());
                }
                _connections[userId].Add(context.ConnectionId);
                _contexts[context.ConnectionId] = context;
            }
        }

        // Returns true when this was the user's last connection
        public bool Remove(HubCallerContext context)
        {
            var userId = context.UserIdentifier;
            if (string.IsNullOrEmpty(userId))
            {
                return false;
            }
            lock (_lock)
            {
                _contexts.Remove(context.ConnectionId);
                if (_connections.TryGetValue(userId, out var ids))
                {
                    ids.Remove(context.ConnectionId);
                    if (ids.Count == 0)
                    {
                        _connections.Remove(userId);
                        return true;
                    }
                }
                return false;
            }
        }

        public List<HubCallerContext> GetContexts(string userId)
        {
            lock (_lock)
            {
                if (!_connections.TryGetValue(userId, out var ids))
                {
                    return new List<HubCallerContext>();
                }
                return ids.Where(_contexts.ContainsKey).Select(id => _contexts[id]).ToList();
            }
        }
    }
}
