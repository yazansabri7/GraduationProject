using ChatSystem.DAL.Models;
using Microsoft.AspNetCore.Http;

namespace ChatSystem.DTO.DtoRequests
{
    public class AddDoctorRequest
    {
        public string FullName { get; set; }
        public string UserName { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }
        public string? PhoneNumber { get; set; }
        public Gender Gender { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public string? City { get; set; }
        public string Specialization { get; set; }
        public IFormFile? CertificateFile { get; set; }
    }
}
