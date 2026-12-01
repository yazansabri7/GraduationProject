using ChatSystem.DAL.Data;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.QueryModels;
using ChatSystem.DAL.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DAL.Repository.Classes
{
    public class ChatRepository : IChatRepository
    {
        private readonly ApplicationDbContext _context;
        public ChatRepository(ApplicationDbContext context) 
        {
            _context = context;
        }

        public async Task<Chat> AddAsync(Chat chat)
        {
            await _context.Chats.AddAsync(chat);
            return chat;
        }

        public async Task<List<ChatQueryModel>> GetByDoctorIdAsync(int doctorId, string userId)
        {
            var chats = await _context.Chats
        .AsNoTracking()
        .Where(c => c.DoctorId == doctorId)
        .Select(C => new
        {
            C.Id,
            C.DoctorId,
            C.PatientId,
            FullName = C.DoctorPatient.Patient.User.FullName,
            IsActive = C.DoctorPatient.IsActive,
            OtherPartyProfilePicture = C.DoctorPatient.Patient.User.ProfilePicture,
            C.CreatedAt,
            UnreadMessagesCount = _context.Messages
                .Where(m =>
                    m.ChatId == C.Id &&
                    m.SenderId != userId &&
                    !m.IsRead)
                .Count(),
            Last = _context.Messages
                .Where(m => m.ChatId == C.Id)
                .OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id)
                .Select(m => new { m.Content, m.SenderId, m.CreatedAt })
                .FirstOrDefault()
        })
        .OrderByDescending(C => C.Last != null ? C.Last.CreatedAt : C.CreatedAt)
        .ThenByDescending(C => C.Id)
        .ToListAsync();

            return chats.Select(C => ToQueryModel(
                C.Id, C.DoctorId, C.PatientId, C.FullName, C.IsActive, C.OtherPartyProfilePicture, C.CreatedAt,
                C.UnreadMessagesCount, C.Last?.Content, C.Last?.SenderId, C.Last?.CreatedAt)).ToList();
        }

        private static ChatQueryModel ToQueryModel(
            int id, int doctorId, int patientId, string fullName, bool isActive, string? otherPartyProfilePicture, DateTime createdAt,
            int unreadMessagesCount, string? lastContent, string? lastSenderId, DateTime? lastAt)
        {
            return new ChatQueryModel
            {
                Id = id,
                DoctorId = doctorId,
                PatientId = patientId,
                FullName = fullName,
                IsActive = isActive,
                OtherPartyProfilePicture = otherPartyProfilePicture,
                CreatedAt = createdAt,
                UnreadMessagesCount = unreadMessagesCount,
                LastMessage = lastContent != null && lastContent.Length > 100
                    ? lastContent[..100]
                    : lastContent,
                LastMessageSenderId = lastSenderId,
                LastMessageAt = lastAt,
                LastActivityAt = lastAt ?? createdAt
            };
        }

        public async Task<Chat?> GetByDoctorPatientAsync(int doctorId, int patientId)
        {
            return await _context.Chats.AsNoTracking().FirstOrDefaultAsync(c => c.DoctorId == doctorId && c.PatientId == patientId);
        }

        public async Task<Chat?> GetByIdAsync(int chatId)
        {
           return await _context.Chats.FirstOrDefaultAsync(c => c.Id == chatId);
        }

        public async Task<List<ChatQueryModel>> GetByPatientIdAsync(
        int patientId, string userId)
        {
            var chats = await _context.Chats
                .AsNoTracking()
                .Where(c => c.PatientId == patientId)
                .Select(c => new
                {
                    c.Id,
                    c.DoctorId,
                    c.PatientId,
                    FullName = c.DoctorPatient.Doctor.User.FullName,
                    IsActive = c.DoctorPatient.IsActive,
                    OtherPartyProfilePicture = c.DoctorPatient.Doctor.User.ProfilePicture,
                    c.CreatedAt,
                    UnreadMessagesCount = _context.Messages
                        .Where(m =>
                            m.ChatId == c.Id &&
                            m.SenderId != userId &&
                            !m.IsRead)
                        .Count(),
                    Last = _context.Messages
                        .Where(m => m.ChatId == c.Id)
                        .OrderByDescending(m => m.CreatedAt)
                        .ThenByDescending(m => m.Id)
                        .Select(m => new { m.Content, m.SenderId, m.CreatedAt })
                        .FirstOrDefault()
                })
                .OrderByDescending(c => c.Last != null ? c.Last.CreatedAt : c.CreatedAt)
                .ThenByDescending(c => c.Id)
                .ToListAsync();

            return chats.Select(c => ToQueryModel(
                c.Id, c.DoctorId, c.PatientId, c.FullName, c.IsActive, c.OtherPartyProfilePicture, c.CreatedAt,
                c.UnreadMessagesCount, c.Last?.Content, c.Last?.SenderId, c.Last?.CreatedAt)).ToList();
        }
    }
}
