namespace ChatSystem.DAL.Models
{
    // Append-only: rows are never updated or deleted. No foreign keys, so the log outlives the users.
    public class AuditLog
    {
        public long Id { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string ActorUserId { get; set; } = string.Empty;
        public string ActorName { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string? TargetUserId { get; set; }
        public string? TargetName { get; set; }
        public string? EntityType { get; set; }
        public string? EntityId { get; set; }
        public string? Reason { get; set; }
        public string? ChangesJson { get; set; }
        public string? IpAddress { get; set; }
    }
}
