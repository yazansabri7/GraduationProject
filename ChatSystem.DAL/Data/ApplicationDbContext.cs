using ChatSystem.DAL.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Security.Claims;
using System.Text;

namespace ChatSystem.DAL.Data
{
    public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }

    public class NullableUtcDateTimeConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableUtcDateTimeConverter()
            : base(
                v => v,
                v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v)
        {
        }
    }

    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public readonly IHttpContextAccessor _httpContextAccessor;
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<Doctor> Doctors { get; set; }
        public DbSet<Chat> Chats { get; set; }
        public DbSet<Message> Messages { get; set; }
        public DbSet<Patient> Patients { get; set; }
        public DbSet<DoctorPatient> DoctorPatients { get; set; }
        public DbSet<Reading> Readings { get; set; }
        public DbSet<BloodPressure> BloodPressures { get; set; }
        public DbSet<GlucoseReading> GlucoseReadings { get; set; }
        public DbSet<Medication> Medications { get; set; }
        public DbSet<Alert> Alerts { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options , 
            IHttpContextAccessor httpContextAccessor) : base(options)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        // Mark every DateTime read from the database as UTC so JSON ends with "Z"
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<DateTime>()
                .HaveConversion<UtcDateTimeConverter>();
            configurationBuilder.Properties<DateTime?>()
                .HaveConversion<NullableUtcDateTimeConverter>();
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {

            base.OnModelCreating(builder);
            builder.Entity<ApplicationUser>().ToTable("Users");
            builder.Entity<IdentityRole>().ToTable("Roles");
            builder.Entity<IdentityUserRole<string>>().ToTable("UserRoles");
            builder.Entity<IdentityUserClaim<string>>().ToTable("UserClaims");
            builder.Entity<IdentityUserLogin<string>>().ToTable("UserLogins");
            builder.Entity<IdentityRoleClaim<string>>().ToTable("RoleClaims");
            builder.Entity<IdentityUserToken<string>>().ToTable("UserTokens");

            builder.Entity<Medication>()
    .HasOne(m => m.User)
    .WithMany()
    .HasForeignKey(m => m.CreatedBy)
    .OnDelete(DeleteBehavior.NoAction);
            builder.Entity<DoctorPatient>()
                .HasOne(dp => dp.Patient)
                .WithMany(p => p.DoctorPatients)
                .HasForeignKey(dp => dp.PatientId)
                .OnDelete(DeleteBehavior.Restrict); 

            builder.Entity<DoctorPatient>()
                .HasOne(dp => dp.Doctor)
                .WithMany(d => d.DoctorPatients)
                .HasForeignKey(dp => dp.DoctorId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Doctor>()
                .Property(d => d.MaxPatients)
                .HasDefaultValue(20);

            builder.Entity<ApplicationUser>(entity =>
            {
                entity.Property(u => u.BlockReason).HasMaxLength(500);
                entity.Property(u => u.BlockedByUserId).HasMaxLength(450);
                entity.Property(u => u.DeleteReason).HasMaxLength(500);
                entity.Property(u => u.DeletedByUserId).HasMaxLength(450);
            });

            builder.Entity<DoctorPatient>()
                .Property(dp => dp.IsActive)
                .HasDefaultValue(true);

            builder.Entity<DoctorPatient>()
                .Property(dp => dp.UnlinkedByUserId)
                .HasMaxLength(450);

            builder.Entity<Doctor>()
                .Property(d => d.ReviewedByUserId)
                .HasMaxLength(450);

            builder.Entity<Doctor>()
                .Property(d => d.RejectionReason)
                .HasMaxLength(500);

            builder.Entity<Chat>()
                .HasOne(c => c.DoctorPatient)
                .WithOne()
                .HasForeignKey<Chat>(c => new { c.DoctorId, c.PatientId })
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Message>()
                .HasOne(m => m.Chat)
                .WithMany(c => c.Messages)
                .HasForeignKey(m => m.ChatId)
                .OnDelete(DeleteBehavior.Cascade);
            builder.Entity<Notification>(entity =>
            {
                // Recipient relationship
                entity.HasOne(n => n.User)
                    .WithMany()
                    .HasForeignKey(n => n.UserId)
                    .OnDelete(DeleteBehavior.NoAction);

                // Actor relationship
                entity.HasOne(n => n.ActorUser)
                    .WithMany()
                    .HasForeignKey(n => n.ActorUserId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.Property(n => n.Title)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(n => n.Message)
                    .HasMaxLength(500)
                    .IsRequired();

                entity.HasIndex(n => new
                {
                    n.UserId,
                    n.CreatedAt,
                    n.Id
                })
                .IsDescending(false, true, true);
            });

            builder.Entity<Alert>(entity =>
            {
                entity.Property(a => a.Status).HasMaxLength(50);
                entity.Property(a => a.InputHash).HasMaxLength(64);
                entity.Property(a => a.ModelName).HasMaxLength(100);
                entity.Property(a => a.RequestedByUserId).HasMaxLength(450);
                entity.Property(a => a.DetailsJson).HasColumnType("nvarchar(max)");

                entity.HasIndex(a => new { a.PatientId, a.CreatedAt });
            });

            // Append-only, no foreign keys to Users
            builder.Entity<AuditLog>(entity =>
            {
                entity.ToTable("AuditLogs");
                entity.Property(a => a.ActorUserId).HasMaxLength(450).IsRequired();
                entity.Property(a => a.ActorName).HasMaxLength(200).IsRequired();
                entity.Property(a => a.Action).HasMaxLength(50).IsRequired();
                entity.Property(a => a.TargetUserId).HasMaxLength(450);
                entity.Property(a => a.TargetName).HasMaxLength(200);
                entity.Property(a => a.EntityType).HasMaxLength(50);
                entity.Property(a => a.EntityId).HasMaxLength(50);
                entity.Property(a => a.Reason).HasMaxLength(500);
                entity.Property(a => a.ChangesJson).HasColumnType("nvarchar(max)");
                entity.Property(a => a.IpAddress).HasMaxLength(64);

                entity.HasIndex(a => a.CreatedAt).IsDescending(true);
                entity.HasIndex(a => new { a.TargetUserId, a.CreatedAt });
                entity.HasIndex(a => new { a.ActorUserId, a.CreatedAt });
                entity.HasIndex(a => new { a.Action, a.CreatedAt });
            });

        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            var entries = ChangeTracker.Entries<Medication>();
            if (_httpContextAccessor.HttpContext != null)
            {

                var CurrentUserId = _httpContextAccessor.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
                foreach (var entry in entries)
                {
                    if (entry.State == EntityState.Added)
                    {
                        entry.Property(x => x.CreatedAt).CurrentValue = DateTime.UtcNow;
                        entry.Property(x => x.CreatedBy).CurrentValue = CurrentUserId;
                    }
                    else if (entry.State == EntityState.Modified)
                    {
                        entry.Property(x => x.UpdatedAt).CurrentValue = DateTime.UtcNow;
                        entry.Property(x => x.UpdatedBy).CurrentValue = CurrentUserId;
                    }

                }
            }
            return base.SaveChangesAsync(cancellationToken);
        }
        public override int SaveChanges()
        {
            var entires = ChangeTracker.Entries<Medication>();
            var userId = _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            foreach (var entry in entires)
            {
                if (entry.State == EntityState.Added)
                {
                    entry.Property(e => e.CreatedAt).CurrentValue = DateTime.UtcNow;
                    entry.Property(e => e.CreatedBy).CurrentValue = userId;
                }
                else if (entry.State == EntityState.Modified)
                {
                    entry.Property(e => e.UpdatedAt).CurrentValue = DateTime.UtcNow;
                    entry.Property(e => e.UpdatedBy).CurrentValue = userId;
                }
            }
            return base.SaveChanges();
        }
    }
}
