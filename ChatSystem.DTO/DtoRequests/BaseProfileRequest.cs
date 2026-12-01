using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChatSystem.DTO.DtoRequests
{
    public class BaseProfileRequest
    {
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
        public string? FullName { get; set; }
        [Phone(ErrorMessage = "Phone number is not valid.")]
        [StringLength(20, ErrorMessage = "Phone number must be at most 20 characters.")]
        public string? PhoneNumber { get; set; }
        [StringLength(100, ErrorMessage = "City must be at most 100 characters.")]
        public string? City { get; set; }
    }
}
