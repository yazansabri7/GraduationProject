using ChatSystem.DAL.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DAL.Repository.Interfaces
{
    public interface IAlertRepository
    {
        // Adds the alert to the DbContext only (no SaveChanges) - save through IUnitOfWork
        Task<Alert> AddAsync(Alert alert);
        Task<Alert?> GetLatestByPatientIdAsync(int patientId);
        Task<List<Alert>> GetHistoryByPatientIdAsync(int patientId, int take);
    }
}
