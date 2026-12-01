using ChatSystem.DAL.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChatSystem.DTO.DtoRequests
{
    public class DoctorPatientRequest
    {
        [Range(1, int.MaxValue, ErrorMessage = "Doctor id is not valid.")]
        public int DoctorId { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Patient id is not valid.")]
        public int PatientId { get; set; }
    }
}
