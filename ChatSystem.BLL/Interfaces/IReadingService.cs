using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Interfaces
{
    public interface IReadingService
    {
        Task<ApiResponce<List<ReadingResponse>>> GetReadingsAsync(string userId, int page = 1, int pageSize = 50);
        Task<ApiResponce<bool>> AddReadingAsync(ReadingRequest request, string userId);
        Task<ApiResponce<bool>> UpdateReadingAsync(UpdateReadingRequest request, string userId , int readingId);
        Task<ApiResponce<bool>> DeleteReadingAsync(string userId, int readingId);
        Task<ApiResponce<List<ReadingResponse>>> GetReadingForDoctorAsync(int patientId, string doctorUserId, int page = 1, int pageSize = 50);
    }
}
