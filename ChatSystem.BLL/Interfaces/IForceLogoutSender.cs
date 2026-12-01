namespace ChatSystem.BLL.Interfaces
{
    public interface IForceLogoutSender
    {
        // Tells the user's open SignalR connections to log out, then closes them
        Task ForceLogoutAsync(string userId, string reason);
    }
}
