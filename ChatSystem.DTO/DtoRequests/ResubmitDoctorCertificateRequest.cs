using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace ChatSystem.DTO.DtoRequests
{
    public class ResubmitDoctorCertificateRequest
    {
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Email is not valid.")]
        [StringLength(256, ErrorMessage = "Email must be at most 256 characters.")]
        public string Email { get; set; }
        [Required(ErrorMessage = "Password is required.")]
        [StringLength(100, ErrorMessage = "Password must be at most 100 characters.")]
        public string Password { get; set; }
        public IFormFile? CertificateFile { get; set; }
    }
}
