using ChatSystem.DAL.Data;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.QueryModels;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DAL.Utils;
using Microsoft.EntityFrameworkCore;

namespace ChatSystem.DAL.Repository.Classes
{
    public class AdminRepository : IAdminRepository
    {
        private readonly ApplicationDbContext _context;

        public AdminRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<AdminStatsQueryModel> GetStatsAsync()
        {
            var today = DateTime.UtcNow.Date;
            var weekAgo = DateTime.UtcNow.AddDays(-7);

            // Deleted users are excluded from the totals
            var doctors = _context.Doctors.AsNoTracking().Where(d => !d.User.IsDeleted);

            return new AdminStatsQueryModel
            {
                TotalPatients = await _context.Patients.CountAsync(p => !p.User.IsDeleted),
                TotalDoctors = await doctors.CountAsync(),
                DoctorsPending = await doctors.CountAsync(d => d.ApprovalStatus == DoctorApprovalStatus.Pending),
                DoctorsApproved = await doctors.CountAsync(d => d.ApprovalStatus == DoctorApprovalStatus.Approved),
                DoctorsRejected = await doctors.CountAsync(d => d.ApprovalStatus == DoctorApprovalStatus.Rejected),
                BlockedUsers = await _context.Users.CountAsync(u => u.IsBlocked && !u.IsDeleted),
                DeletedUsers = await _context.Users.CountAsync(u => u.IsDeleted),
                ActiveLinks = await _context.DoctorPatients.CountAsync(dp =>
                    dp.IsActive && !dp.Doctor.User.IsDeleted && !dp.Patient.User.IsDeleted),
                MessagesToday = await _context.Messages.CountAsync(m => m.CreatedAt >= today),
                HighRiskAnalysesLast7Days = await _context.Alerts.CountAsync(a =>
                    a.RiskLevel == RiskLevel.High && a.CreatedAt >= weekAgo && !a.Patient.User.IsDeleted)
            };
        }

        public async Task<(List<AdminUserQueryModel> Items, int TotalCount)> GetUsersAsync(
            string? role, string? search, string status, int page, int pageSize)
        {
            var query = _context.Users.AsNoTracking();

            query = status switch
            {
                "blocked" => query.Where(u => u.IsBlocked && !u.IsDeleted),
                "deleted" => query.Where(u => u.IsDeleted),
                _ => query.Where(u => !u.IsBlocked && !u.IsDeleted)
            };

            if (!string.IsNullOrWhiteSpace(role))
            {
                query = query.Where(u => _context.UserRoles.Any(ur =>
                    ur.UserId == u.Id &&
                    _context.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(u =>
                    u.FullName.ToLower().Contains(term) ||
                    (u.Email != null && u.Email.ToLower().Contains(term)) ||
                    (u.UserName != null && u.UserName.ToLower().Contains(term)) ||
                    (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
            }

            var totalCount = await query.CountAsync();

            var items = await query
                .OrderByDescending(u => u.CreatedAt)
                .ThenBy(u => u.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(u => new AdminUserQueryModel
                {
                    UserId = u.Id,
                    FullName = u.FullName,
                    Email = u.Email,
                    PhoneNumber = u.PhoneNumber,
                    Role = (from ur in _context.UserRoles
                            join r in _context.Roles on ur.RoleId equals r.Id
                            where ur.UserId == u.Id
                            select r.Name).FirstOrDefault(),
                    ProfilePicture = u.ProfilePicture,
                    CreatedAt = u.CreatedAt,
                    EmailConfirmed = u.EmailConfirmed,
                    IsBlocked = u.IsBlocked,
                    BlockReason = u.BlockReason,
                    IsDeleted = u.IsDeleted,
                    DeleteReason = u.DeleteReason,
                    DoctorId = _context.Doctors.Where(d => d.UserId == u.Id).Select(d => (int?)d.Id).FirstOrDefault(),
                    Specialization = _context.Doctors.Where(d => d.UserId == u.Id).Select(d => d.Specialization).FirstOrDefault(),
                    ApprovalStatus = _context.Doctors.Where(d => d.UserId == u.Id).Select(d => (DoctorApprovalStatus?)d.ApprovalStatus).FirstOrDefault(),
                    PatientId = _context.Patients.Where(p => p.UserId == u.Id).Select(p => (int?)p.Id).FirstOrDefault()
                })
                .ToListAsync();

            return (items, totalCount);
        }

        public async Task<AdminUserDetailsQueryModel?> GetUserDetailsAsync(string userId)
        {
            var details = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new AdminUserDetailsQueryModel
                {
                    UserId = u.Id,
                    FullName = u.FullName,
                    Email = u.Email,
                    PhoneNumber = u.PhoneNumber,
                    Role = (from ur in _context.UserRoles
                            join r in _context.Roles on ur.RoleId equals r.Id
                            where ur.UserId == u.Id
                            select r.Name).FirstOrDefault(),
                    ProfilePicture = u.ProfilePicture,
                    CreatedAt = u.CreatedAt,
                    EmailConfirmed = u.EmailConfirmed,
                    IsBlocked = u.IsBlocked,
                    BlockReason = u.BlockReason,
                    IsDeleted = u.IsDeleted,
                    DeleteReason = u.DeleteReason,
                    City = u.City,
                    Gender = u.Gender,
                    DateOfBirth = u.DateOfBirth
                })
                .FirstOrDefaultAsync();

            if (details is null)
            {
                return null;
            }

            var doctor = await _context.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.UserId == userId);
            if (doctor != null)
            {
                details.DoctorId = doctor.Id;
                details.Specialization = doctor.Specialization;
                details.ApprovalStatus = doctor.ApprovalStatus;
                details.IsAvailable = doctor.IsAvailable;
                details.ActivePatientsCount = doctor.ActivePatientsCount;
                details.MaxPatients = doctor.MaxPatients;
                details.Certificate = doctor.Certificate;
                details.RejectionReason = doctor.RejectionReason;
                details.ReviewedByName = doctor.ReviewedByUserId == null ? null : await _context.Users
                    .Where(u => u.Id == doctor.ReviewedByUserId).Select(u => u.FullName).FirstOrDefaultAsync();
            }

            var patient = await _context.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId);
            if (patient != null)
            {
                details.PatientId = patient.Id;
                details.Age = AgeCalculator.FromDateOfBirth(details.DateOfBirth, patient.Age);
                details.Height = patient.Height;
                details.Weight = patient.Weight;
                details.ActiveDoctors = await _context.DoctorPatients
                    .AsNoTracking()
                    .Where(dp => dp.PatientId == patient.Id && dp.IsActive)
                    .Select(dp => new AdminLinkedDoctorQueryModel
                    {
                        DoctorId = dp.DoctorId,
                        FullName = dp.Doctor.User.FullName
                    })
                    .ToListAsync();
                details.ReadingsCount = await _context.Readings.CountAsync(r => r.PatientId == patient.Id);
                var latest = await _context.Alerts
                    .AsNoTracking()
                    .Where(a => a.PatientId == patient.Id)
                    .OrderByDescending(a => a.CreatedAt)
                    .ThenByDescending(a => a.Id)
                    .Select(a => new { a.RiskLevel, a.CreatedAt })
                    .FirstOrDefaultAsync();
                if (latest != null)
                {
                    details.LatestRiskLevel = latest.RiskLevel;
                    details.LatestAnalysisAt = latest.CreatedAt;
                }
            }

            details.RecentAuditLogs = await _context.AuditLogs
                .AsNoTracking()
                .Where(a => a.TargetUserId == userId)
                .OrderByDescending(a => a.CreatedAt)
                .ThenByDescending(a => a.Id)
                .Take(10)
                .ToListAsync();

            return details;
        }

        public void AddAuditLog(AuditLog log)
        {
            _context.AuditLogs.Add(log);
        }

        public void DiscardPendingAuditLogs()
        {
            foreach (var entry in _context.ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added).ToList())
            {
                entry.State = EntityState.Detached;
            }
        }

        public async Task<(List<AuditLog> Items, int TotalCount)> GetAuditLogsAsync(
            string? action, string? actorUserId, string? targetUserId, string? search,
            DateTime? from, DateTime? to, int page, int pageSize)
        {
            var query = _context.AuditLogs.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
            if (!string.IsNullOrWhiteSpace(actorUserId)) query = query.Where(a => a.ActorUserId == actorUserId);
            if (!string.IsNullOrWhiteSpace(targetUserId)) query = query.Where(a => a.TargetUserId == targetUserId);
            if (from.HasValue) query = query.Where(a => a.CreatedAt >= from.Value);
            if (to.HasValue) query = query.Where(a => a.CreatedAt <= to.Value);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(a => a.ActorName.ToLower().Contains(term) ||
                    (a.TargetName != null && a.TargetName.ToLower().Contains(term)));
            }

            var totalCount = await query.CountAsync();
            var items = await query
                .OrderByDescending(a => a.CreatedAt)
                .ThenByDescending(a => a.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
            return (items, totalCount);
        }

        public async Task<Dictionary<string, string>> GetFullNamesAsync(IEnumerable<string> userIds)
        {
            var ids = userIds.Distinct().ToList();
            return await _context.Users.AsNoTracking()
                .Where(u => ids.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName);
        }
    }
}
