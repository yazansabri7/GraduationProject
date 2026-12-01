using ChatSystem.DAL.Data;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.DAL.Repository.Classes
{
    public class ReadingRepository : Repository<Reading>, IReadingRepository
    {
        private readonly ApplicationDbContext _context;

        public ReadingRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }

       
        public async Task<Reading?> GetReadingByIdAsync(int patientId, int readingId)
        {
            return await _context.Readings
                .Include(r => r.GlucoseReading)
                .Include(r => r.BloodPressure)
                .FirstOrDefaultAsync(r => r.Id == readingId && r.PatientId == patientId);
        }

        public async Task<bool> DeleteReadingById(int readingId, int patientId)
        {
            var reading = await _context.Readings
                .FirstOrDefaultAsync(r =>
                    r.Id == readingId &&
                    r.PatientId == patientId);

            if (reading is null)
            {
                return false;
            }

            _context.Readings.Remove(reading);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<List<Reading>> GetReadingsByPatientIdAsync(int patientId, int page, int pageSize)
        {
            return await _context.Readings
                .Include(r => r.GlucoseReading)
                .Include(r => r.BloodPressure)
                .Where(r => r.PatientId == patientId)
                .OrderByDescending(r => r.Timestamp)
                .ThenByDescending(r => r.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }

        public async Task<List<Reading>> GetLatestReadingsAsync(int patientId, int count)
        {
            return await _context.Readings
                .AsNoTracking()
                .Include(r => r.BloodPressure)
                .Include(r => r.GlucoseReading)
                .Where(r => r.PatientId == patientId)
                .OrderByDescending(r => r.Timestamp)
                .ThenByDescending(r => r.Id)
                .Take(count)
                .ToListAsync();
        }


    }
}
