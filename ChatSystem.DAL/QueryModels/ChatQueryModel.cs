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
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
