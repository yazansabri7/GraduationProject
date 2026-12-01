namespace ChatSystem.DTO.DtoRequests
{
    public class UpdateDoctorRequest
    {
        public bool? IsAvailable { get; set; }
        public int? MaxPatients { get; set; }
        public string? Specialization { get; set; }
    }
}
