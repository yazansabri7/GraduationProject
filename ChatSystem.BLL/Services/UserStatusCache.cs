namespace ChatSystem.BLL.Services
{
    // Cache entry used by the JWT check (blocked/deleted users). Admin actions remove it immediately.
    public static class UserStatusCache
    {
        public static readonly TimeSpan Duration = TimeSpan.FromSeconds(30);

        public static string Key(string userId) => $"user-status:{userId}";
    }
}
