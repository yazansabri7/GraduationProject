using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChatSystem.DTO.DtoRequests
{
    public class MedicationRequest
    {
        [Range(1, int.MaxValue, ErrorMessage = "Patient id is not valid.")]
        public int PatientId { get; set; }
        [Required(ErrorMessage = "Medication name is required.")]
        [StringLength(100, MinimumLength = 1, ErrorMessage = "Medication name must be between 1 and 100 characters.")]
        public string Name { get; set; }
        [Required(ErrorMessage = "Dosage is required.")]
        [StringLength(50, MinimumLength = 1, ErrorMessage = "Dosage must be between 1 and 50 characters.")]
        public string Dosage { get; set; }
        [Required(ErrorMessage = "Frequency is required.")]
        [StringLength(100, MinimumLength = 1, ErrorMessage = "Frequency must be between 1 and 100 characters.")]
        public string Frequency { get; set; }
    }
}
