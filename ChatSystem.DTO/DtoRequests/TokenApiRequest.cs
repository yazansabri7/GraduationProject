using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChatSystem.DTO.DtoRequests
{
    public class TokenApiRequest
    {
        [Required(ErrorMessage = "Token is required.")]
        [MaxLength(4000, ErrorMessage = "Token is too long.")]
        public string? Token { get; set; }
        [Required(ErrorMessage = "Refresh token is required.")]
        [MaxLength(500, ErrorMessage = "Refresh token is too long.")]
        public string? RefreshToken { get; set; }
    }
}
