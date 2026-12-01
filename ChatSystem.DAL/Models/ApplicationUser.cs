using Microsoft.AspNetCore.Identity;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;

namespace ChatSystem.DAL.Models
{
    public enum Gender
    {
        Male=1,
        Female=2,
    }
    public class ApplicationUser : IdentityUser
    {
        
        public string FullName { get; set; }
        public string? ProfilePicture { get; set; }
        public string? City { get; set; }
        public DateTime? CreatedAt { get; set; } = DateTime.UtcNow; 
        public DateTime?  DateOfBirth { get; set; }
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public Gender Gender { get; set; }

        public string? CodeResetPassword { get; set; } 
        public DateTime? CodeResetPasswordExpiration { get; set; }
        public int ResetPasswordAttempts { get; set; } = 0;
        public DateTime? ResetCodeLastSentAt { get; set; }
        public int ResetCodesSentInWindow { get; set; } = 0;
        public DateTime? ResetCodeWindowStart { get; set; }
        public DateTime? ConfirmationEmailLastSentAt { get; set; }
        public bool IsBlocked { get; set; }
        public string? BlockReason { get; set; }
        public DateTime? BlockedAt { get; set; }
        public string? BlockedByUserId { get; set; }
        public bool IsDeleted { get; set; }
        public string? DeleteReason { get; set; }
        public DateTime? DeletedAt { get; set; }
        public string? DeletedByUserId { get; set; }
        public string? RefreshToken { get; set; }
        public DateTime? RefreshTokenExpiration { get; set; }





    }
}
