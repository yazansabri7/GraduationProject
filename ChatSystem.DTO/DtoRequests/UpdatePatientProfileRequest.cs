using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChatSystem.DTO.DtoRequests
{
    public class UpdatePatientProfileRequest : BaseProfileRequest
    {
        [Range(50, 250, ErrorMessage = "Height must be between 50 and 250 cm.")]
        public double? Height { get; set; }
        [Range(2, 400, ErrorMessage = "Weight must be between 2 and 400 kg.")]
        public double? Weight { get; set; }
    }
}
