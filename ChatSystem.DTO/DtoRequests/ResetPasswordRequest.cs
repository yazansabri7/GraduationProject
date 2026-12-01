using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChatSystem.DTO.DtoRequests
{
    public class ResetPasswordRequest
    {
        [Required(ErrorMessage = "New password is required.")]
        [StringLength(100, ErrorMessage = "New password must be at most 100 characters.")]
        public string NewPassword { get; set; }
        [Required(ErrorMessage = "Code is required.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "Code must be exactly 6 digits.")]
        public string Code { get; set; }
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Email is not valid.")]
        [StringLength(256, ErrorMessage = "Email must be at most 256 characters.")]
        public string Email { get; set; }
    }
}
