using ChatSystem.DAL.Models;
using ChatSystem.DAL.QueryModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DAL.Repository.Interfaces
{
    public interface IChatRepository
    {
            Task<Chat?> GetByIdAsync(int chatId);
            Task<Chat?> GetByDoctorPatientAsync(int doctorId, int patientId);
            Task<Chat> AddAsync(Chat chat);
            Task<List<ChatQueryModel>> GetByDoctorIdAsync(int doctorId, string userId);
           Task<List<ChatQueryModel>> GetByPatientIdAsync(int patientId, string userId);

    }
}
