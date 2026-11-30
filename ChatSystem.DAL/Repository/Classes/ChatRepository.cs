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
            return await _context.Chats
        .AsNoTracking()
        .Where(c => c.DoctorId == doctorId)
        .Select(C => new ChatQueryModel
        {
            Id = C.Id,
            DoctorId = C.DoctorId,
            PatientId = C.PatientId,
            FullName = C.DoctorPatient.Patient.User.FullName,
            CreatedAt = C.CreatedAt,
            UnreadMessagesCount = _context.Messages
                .Where(m =>
                    m.ChatId == C.Id &&
                    m.SenderId != userId &&
                    !m.IsRead)
                .Take(10)
                .Count()
        }   )
        .ToListAsync();
        }

        public async Task<Chat?> GetByDoctorPatientAsync(int doctorId, int patientId)
        {
            return await _context.Chats.AsNoTracking().FirstOrDefaultAsync(c => c.DoctorId == doctorId && c.PatientId == patientId);
        }

        public async Task<Chat?> GetByIdAsync(int chatId)
        {
           return await _context.Chats.Include(c => c.Messages).FirstOrDefaultAsync(c => c.Id == chatId);
        }

        public async Task<List<ChatQueryModel>> GetByPatientIdAsync(
        int patientId, string userId)
        {
            return await _context.Chats
                .AsNoTracking()
                .Where(c => c.PatientId == patientId)
                .Select(c => new ChatQueryModel
                {
                    Id = c.Id,
                    DoctorId = c.DoctorId,
                    PatientId = c.PatientId,
                    FullName = c.DoctorPatient.Doctor.User.FullName,
                    CreatedAt = c.CreatedAt,

                    UnreadMessagesCount = _context.Messages
                        .Where(m =>
                            m.ChatId == c.Id &&
                            m.SenderId != userId &&
                            !m.IsRead)
                        .Take(10)
                        .Count()
                })
                .ToListAsync();
        }
    }
}
