using ChatSystem.DAL.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DAL.Repository.Interfaces
{
    public interface IDoctorPatientRepository
    {
        Task<DoctorPatient?> GetByDoctorPatientAsync(int doctorId, int patientId, bool activeOnly = true);
        Task<List<DoctorPatient>> GetActiveLinksForUserAsync(string userId);
        Task<bool> DeactivateAsync(int doctorId, int patientId, string unlinkedByUserId);
        Task<DoctorPatient> AddAsync(DoctorPatient doctorPatient);
        Task<bool> IsDoctorAssignedToPatientAsync(string doctorUserId, int patientId);
        Task<List<Patient>> GetMyPatientsAsync(int doctorId);
        Task<List<string>> GetDoctorUserIdsForPatientAsync(int patientId);
    }
}
