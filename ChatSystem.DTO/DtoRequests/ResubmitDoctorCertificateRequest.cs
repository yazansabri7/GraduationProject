using Microsoft.AspNetCore.Http;

namespace ChatSystem.DTO.DtoRequests
{
    public class ResubmitDoctorCertificateRequest
    {
        public string Email { get; set; }
        public string Password { get; set; }
        public IFormFile? CertificateFile { get; set; }
    }
}
