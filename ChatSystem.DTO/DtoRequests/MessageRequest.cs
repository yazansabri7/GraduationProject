using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ChatSystem.DTO.DtoRequests
{
    public class MessageRequest
    {
        // Empty and too long messages are answered by the message service (trimmed, max 2000)
        [MaxLength(10000, ErrorMessage = "Message is too long.")]
        public string Content { get; set; } = string.Empty;
    }
}
