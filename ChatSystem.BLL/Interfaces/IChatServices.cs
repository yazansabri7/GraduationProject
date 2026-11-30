using ChatSystem.DAL.Models;
using ChatSystem.DAL.QueryModels;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Interfaces
{
    public interface IChatServices
    {
        Task<ApiResponce<ChatResponce>> CreateAsync(ChatRequest request);
        Task<ApiResponce<ChatResponce>> GetByIdAsync(int chatId);
        Task<ApiResponce<ChatResponce>> GetByDoctorPatientAsync(int doctorId, int patientId);

        Task<ApiResponce<List<ChatQueryModel>>> GetByDoctorIdAsync(
        int doctorId, string userId);

        Task<ApiResponce<List<ChatQueryModel>>> GetByPatientIdAsync(
            int patientId,
            string userId);
    }
}
