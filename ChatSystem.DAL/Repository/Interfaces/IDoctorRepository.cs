using ChatSystem.DAL.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DAL.Repository.Interfaces
{
    public interface IDoctorRepository : IRepository<Doctor>
    {
        Task<int?> getDoctorIdByUserId(string userId);
        Task<string?> getUserIdByDoctorId(int doctorId);
        Task<IEnumerable<Doctor>> GetAvailableDoctorsAsync();
        Task<Doctor?> GetByUserIdAsync(string userId);
        Task<List<Doctor>> GetByApprovalStatusAsync(DoctorApprovalStatus status);
        Task<bool> TryIncrementPatientCountAsync(int doctorId);
        Task DecrementPatientCountAsync(int doctorId);
        Task<Doctor?> GetDoctorProfileAsync(int doctorId);
        Task SaveChangesAsync();
    }
}
