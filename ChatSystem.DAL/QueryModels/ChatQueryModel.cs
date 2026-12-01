using ChatSystem.DAL.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DAL.QueryModels
{
    public class ChatQueryModel
    {
        public int Id { get; set; }
        public int DoctorId { get; set; }
        public int PatientId { get; set; }
        public string FullName { get; set; }
        public int UnreadMessagesCount { get; set; }
        public bool IsActive { get; set; }
        public string? OtherPartyProfilePicture { get; set; }
        public string? LastMessage { get; set; }
        public string? LastMessageSenderId { get; set; }
        public DateTime? LastMessageAt { get; set; }
        public DateTime LastActivityAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
