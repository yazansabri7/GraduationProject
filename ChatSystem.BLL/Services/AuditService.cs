using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using System.Text.Json;

namespace ChatSystem.BLL.Services
{
    public class AuditService : IAuditService
    {
        private readonly IAdminRepository _adminRepository;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AuditService(IAdminRepository adminRepository, UserManager<ApplicationUser> userManager, IHttpContextAccessor httpContextAccessor)
        {
            _adminRepository = adminRepository;
            _userManager = userManager;
            _httpContextAccessor = httpContextAccessor;
        }

        public void Discard() => _adminRepository.DiscardPendingAuditLogs();

        public async Task LogAsync(string action, string? targetUserId = null, string? entityType = null,
            string? entityId = null, string? reason = null, object? changes = null)
        {
            var http = _httpContextAccessor.HttpContext;
            var actorId = http?.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
            var actor = string.IsNullOrEmpty(actorId) ? null : await _userManager.FindByIdAsync(actorId);
            var target = targetUserId is null ? null : await _userManager.FindByIdAsync(targetUserId);

            _adminRepository.AddAuditLog(new AuditLog
            {
                ActorUserId = actorId,
                ActorName = actor?.FullName ?? string.Empty,
                Action = action,
                TargetUserId = targetUserId,
                TargetName = target?.FullName,
                EntityType = entityType,
                EntityId = entityId,
                Reason = reason,
                ChangesJson = changes is null ? null : JsonSerializer.Serialize(changes),
                IpAddress = http?.Connection.RemoteIpAddress?.ToString()
            });
        }
    }
}
