using ChatSystem.DAL.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json.Serialization;

namespace ChatSystem.DTO.DtoRequests
{
    public class RegisterPatientRequest
    {
        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
        public string FullName { get; set; }
        [Required(ErrorMessage = "User name is required.")]
        [StringLength(50, MinimumLength = 3, ErrorMessage = "User name must be between 3 and 50 characters.")]
        [RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "User name can only contain letters, digits and . _ -")]
        public string UserName { get; set; }
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Email is not valid.")]
        [StringLength(256, ErrorMessage = "Email must be at most 256 characters.")]
        public string Email { get; set; }
        [Required(ErrorMessage = "Password is required.")]
        [StringLength(100, ErrorMessage = "Password must be at most 100 characters.")]
        public string Password { get; set; }
        [Required(ErrorMessage = "Confirm password is required.")]
        [StringLength(100, ErrorMessage = "Confirm password must be at most 100 characters.")]
        public string ConfirmPassword { get; set; }
        [Phone(ErrorMessage = "Phone number is not valid.")]
        [StringLength(20, ErrorMessage = "Phone number must be at most 20 characters.")]
        public string? PhoneNumber { get; set; }
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public Gender Gender { get; set; }
        [Range(0, 120, ErrorMessage = "Age must be between 0 and 120.")]
        public int Age { get; set; }
        [Range(50, 250, ErrorMessage = "Height must be between 50 and 250 cm.")]
        public int Height { get; set; }
        [Range(2, 400, ErrorMessage = "Weight must be between 2 and 400 kg.")]
        public int Weight { get; set; }
        [DateOfBirth]
        public DateTime DateOfBirth { get; set; }
        [StringLength(100, ErrorMessage = "City must be at most 100 characters.")]
        public string? City { get; set; }
    }
}
