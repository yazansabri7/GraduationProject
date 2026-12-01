using System.ComponentModel.DataAnnotations;

namespace ChatSystem.DTO.DtoRequests
{
    public class ResendConfirmationEmailRequest
    {
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Email is not valid.")]
        [StringLength(256, ErrorMessage = "Email must be at most 256 characters.")]
        public string Email { get; set; }
    }
}
