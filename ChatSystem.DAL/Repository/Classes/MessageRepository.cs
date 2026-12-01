using ChatSystem.DAL.Data;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Interfaces;
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace ChatSystem.DAL.Repository.Classes
{
    public class MessageRepository:Repository<Message>, IMessageRepository
    {
        private readonly ApplicationDbContext _context;
        public MessageRepository(ApplicationDbContext context):base(context) {
        _context = context;
        }

        public async Task<List<Message>> getByChatId(int chatId, int? before = null, int take = 50)
        {
            var query = _context.Messages.Where(c=>c.ChatId == chatId);

            if (before.HasValue)
            {
                var cursor = await _context.Messages
                    .AsNoTracking()
                    .Where(m => m.ChatId == chatId && m.Id == before.Value)
                    .Select(m => new { m.CreatedAt, m.Id })
                    .FirstOrDefaultAsync();

                if (cursor == null)
                {
                    return new List<Message>();
                }

                query = query.Where(m =>
                    m.CreatedAt < cursor.CreatedAt ||
                    (m.CreatedAt == cursor.CreatedAt && m.Id < cursor.Id));
            }

            // Latest messages first to apply Take, then return them in ascending order
            var messages = await query
                .OrderByDescending(m => m.CreatedAt)
                .ThenByDescending(m => m.Id)
                .Take(take)
                .ToListAsync();

            return messages.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToList();
        }

        public async Task<int> GetUnreadMessagesCountAsync(string userId)
        {
            return await _context.Messages
                .CountAsync(m =>
                    !m.IsRead &&
                    m.SenderId != userId &&
                    (m.Chat.DoctorPatient.Doctor.UserId == userId ||
                     m.Chat.DoctorPatient.Patient.UserId == userId)
                );
        }

        public async Task<int> GetUnreadMessagesCountByChatAsync(int chatId, string userId)
        {
            return await _context.Messages
                .CountAsync(m => m.ChatId == chatId && m.SenderId != userId && !m.IsRead);
        }

        public async Task<bool?> isReading(int messageId)
        {
            var status= await _context.Messages.FindAsync(messageId);
            if (status == null)
            {
                return null;
            }
            return status.IsRead;
        }

        public async Task<List<Message>?> MarkMessagesAsReadAsync(int chatId, string userId)
        {
            var result=await _context.Messages.Where(m=>m.ChatId== chatId && m.SenderId != userId && !m.IsRead).ToListAsync();
            if (result.Any()) {
                foreach (var item in result)
                {
                    item.IsRead = true;
                }
                await _context.SaveChangesAsync();
                return result;
            }
            return null;
        }
    }
}
