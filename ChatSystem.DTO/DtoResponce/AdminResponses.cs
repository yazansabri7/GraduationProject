namespace ChatSystem.DTO.DtoResponce
{
    public class AdminStatsResponse
    {
        public int TotalPatients { get; set; }
        public int TotalDoctors { get; set; }
        public int DoctorsPending { get; set; }
        public int DoctorsApproved { get; set; }
        public int DoctorsRejected { get; set; }
        public int BlockedUsers { get; set; }
        public int DeletedUsers { get; set; }
        public int ActiveLinks { get; set; }
        public int MessagesToday { get; set; }
        public int HighRiskAnalysesLast7Days { get; set; }
    }

    public class AdminUserResponse
    {
        public string UserId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Role { get; set; }
        public string? ProfilePicture { get; set; }
        public DateTime? CreatedAt { get; set; }
        public bool EmailConfirmed { get; set; }
        public bool IsBlocked { get; set; }
        public string? BlockReason { get; set; }
        public bool IsDeleted { get; set; }
        public string? DeleteReason { get; set; }
        public int? DoctorId { get; set; }
        public string? Specialization { get; set; }
        public string? ApprovalStatus { get; set; }
        public int? PatientId { get; set; }
    }

    public class AdminLinkedDoctorResponse
    {
        public int DoctorId { get; set; }
        public string FullName { get; set; } = string.Empty;
    }

    public class AdminLatestAnalysisResponse
    {
        public string RiskLevel { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class AdminUserDetailsResponse : AdminUserResponse
    {
        public string? City { get; set; }
        public string? Gender { get; set; }

        // Patient
        public int? Age { get; set; }
        public double? Height { get; set; }
        public double? Weight { get; set; }
        public List<AdminLinkedDoctorResponse>? ActiveDoctors { get; set; }
        public int? ReadingsCount { get; set; }
        public AdminLatestAnalysisResponse? LatestAnalysis { get; set; }

        // Doctor
        public bool? IsAvailable { get; set; }
        public int? ActivePatientsCount { get; set; }
        public int? MaxPatients { get; set; }
        public bool? HasCertificate { get; set; }
        public string? RejectionReason { get; set; }
        public string? ReviewedByName { get; set; }
        public List<AuditLogResponse> RecentAuditLogs { get; set; } = new();
    }

    public class AuditLogResponse
    {
        public long Id { get; set; }
        public DateTime CreatedAt { get; set; }
        public string ActorUserId { get; set; } = string.Empty;
        public string ActorName { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string? TargetUserId { get; set; }
        public string? TargetName { get; set; }
        public string? EntityType { get; set; }
        public string? EntityId { get; set; }
        public string? Reason { get; set; }
        public System.Text.Json.JsonElement? Changes { get; set; }
        public string? IpAddress { get; set; }
    }

    public class AuditLogPageResponse
    {
        public List<AuditLogResponse> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class AdminUserPageResponse
    {
        public List<AdminUserResponse> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }
}
