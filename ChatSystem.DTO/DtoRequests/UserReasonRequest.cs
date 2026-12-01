using System.ComponentModel.DataAnnotations;

namespace ChatSystem.DTO.DtoRequests
{
    public class UserReasonRequest
    {
        [Required]
        [StringLength(500, MinimumLength = 5)]
        public string Reason { get; set; } = string.Empty;
    }
}
