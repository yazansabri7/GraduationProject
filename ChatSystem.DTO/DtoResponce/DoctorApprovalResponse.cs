namespace ChatSystem.DTO.DtoResponce
{
    public class DoctorApprovalResponse
    {
        public int DoctorId { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public string Specialization { get; set; } = string.Empty;
        public string? ProfilePicture { get; set; }
        public DateTime? RegisteredAt { get; set; }
        public string ApprovalStatus { get; set; } = string.Empty;
        public bool HasCertificate { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? ReviewedByName { get; set; }
    }
}
