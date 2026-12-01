using ChatSystem.DAL.Models;

namespace ChatSystem.DAL.QueryModels
{
    public class AdminStatsQueryModel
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

    public class AdminUserQueryModel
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
        public DoctorApprovalStatus? ApprovalStatus { get; set; }
        public int? PatientId { get; set; }
    }

    public class AdminLinkedDoctorQueryModel
    {
        public int DoctorId { get; set; }
        public string FullName { get; set; } = string.Empty;
    }

    public class AdminUserDetailsQueryModel : AdminUserQueryModel
    {
        public string? City { get; set; }
        public Gender Gender { get; set; }
        public DateTime? DateOfBirth { get; set; }

        // Patient
        public int? Age { get; set; }
        public double? Height { get; set; }
        public double? Weight { get; set; }
        public List<AdminLinkedDoctorQueryModel> ActiveDoctors { get; set; } = new();
        public int? ReadingsCount { get; set; }
        public RiskLevel? LatestRiskLevel { get; set; }
        public DateTime? LatestAnalysisAt { get; set; }

        // Doctor
        public bool? IsAvailable { get; set; }
        public int? ActivePatientsCount { get; set; }
        public int? MaxPatients { get; set; }
        public string? Certificate { get; set; }
        public string? RejectionReason { get; set; }
        public string? ReviewedByName { get; set; }
        public List<AuditLog> RecentAuditLogs { get; set; } = new();
    }
}
