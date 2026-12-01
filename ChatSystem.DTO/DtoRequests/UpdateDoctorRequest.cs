using System.ComponentModel.DataAnnotations;

namespace ChatSystem.DTO.DtoRequests
{
    public class UpdateDoctorRequest
    {
        public bool? IsAvailable { get; set; }
        [Range(1, 200, ErrorMessage = "Max patients must be between 1 and 200.")]
        public int? MaxPatients { get; set; }
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Specialization must be between 2 and 100 characters.")]
        public string? Specialization { get; set; }
    }
}
