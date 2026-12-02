using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class AdminTests
{
    private const string Base = "/api/Admin/Admin";

    private readonly ApiFixture _api;

    public AdminTests(ApiFixture api) => _api = api;

    private List<AuditLog> AuditOf(string targetUserId) =>
        _api.Query(db => db.AuditLogs.Where(a => a.TargetUserId == targetUserId).OrderBy(a => a.Id).ToList());

    // ---------------------------------------------------------------- access

    [Fact]
    public async Task AdminEndpoints_AreForbiddenForPatientsAndDoctors_AndNeedALogin()
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();

        foreach (var url in new[] { $"{Base}/stats", $"{Base}/users", $"{Base}/doctors" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().GetAsync(url)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsJsonAsync($"{Base}/users/{doctor.UserId}/block", new { reason = "not allowed" })).StatusCode);
    }

    // ---------------------------------------------------------------- stats and users

    [Fact]
    public async Task Stats_MatchTheDatabase()
    {
        await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();

        var json = await (await admin.GetAsync($"{Base}/stats")).ReadJsonAsync();

        var data = json.GetProperty("data");
        Assert.Equal(_api.Query(db => db.Patients.Count(p => !p.User.IsDeleted)), data.GetProperty("totalPatients").GetInt32());
        Assert.Equal(_api.Query(db => db.Doctors.Count(d => !d.User.IsDeleted)), data.GetProperty("totalDoctors").GetInt32());
        Assert.Equal(_api.Query(db => db.Doctors.Count(d => !d.User.IsDeleted && d.ApprovalStatus == DoctorApprovalStatus.Approved)), data.GetProperty("doctorsApproved").GetInt32());
        Assert.Equal(_api.Query(db => db.DoctorPatients.Count(dp => dp.IsActive)), data.GetProperty("activeLinks").GetInt32());
        Assert.Equal(_api.Query(db => db.Users.Count(u => u.IsBlocked && !u.IsDeleted)), data.GetProperty("blockedUsers").GetInt32());
        foreach (var name in new[] { "doctorsPending", "doctorsRejected", "deletedUsers", "messagesToday", "highRiskAnalysesLast7Days" })
        {
            Assert.True(data.GetProperty(name).GetInt32() >= 0);
        }
    }

    [Fact]
    public async Task Users_CanBeFilteredByRoleAndSearch_AndPaged()
    {
        var token = "Zed" + Guid.NewGuid().ToString("N")[..10];
        for (var i = 1; i <= 3; i++)
        {
            await _api.CreatePatientAsync(fullName: $"{token} Patient {i}", login: false);
        }
        var admin = await _api.AdminAsync();

        var all = await (await admin.GetAsync($"{Base}/users?role=Patient&search={token}&pageSize=2")).ReadJsonAsync();
        var page2 = await (await admin.GetAsync($"{Base}/users?role=Patient&search={token}&pageSize=2&page=2")).ReadJsonAsync();
        var asDoctors = await (await admin.GetAsync($"{Base}/users?role=Doctor&search={token}")).ReadJsonAsync();
        var bySearchLower = await (await admin.GetAsync($"{Base}/users?search={token.ToLower()}")).ReadJsonAsync();
        var badPageSize = await admin.GetAsync($"{Base}/users?pageSize=101");

        Assert.Equal(3, all.GetProperty("data").GetProperty("totalCount").GetInt32());
        Assert.Equal(2, all.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal(1, page2.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal("Patient", all.GetProperty("data").GetProperty("items")[0].GetProperty("role").GetString());
        Assert.Equal(0, asDoctors.GetProperty("data").GetProperty("totalCount").GetInt32());
        Assert.Equal(3, bySearchLower.GetProperty("data").GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, badPageSize.StatusCode);
    }

    // ---------------------------------------------------------------- block / unblock

    [Fact]
    public async Task Block_RejectsTheExistingToken_SendsForceLogout_AndEmailsTheUser()
    {
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();
        await using var hub = await _api.ConnectHubAsync("/hubs/chat", patient.Token);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).StatusCode);
        const string reason = "Spam messages";

        var block = await admin.PostAsJsonAsync($"{Base}/users/{patient.UserId}/block", new { reason });

        Assert.Equal(HttpStatusCode.OK, block.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).StatusCode);
        var logout = await hub.WaitForAsync("ForceLogout");
        Assert.NotNull(logout);
        Assert.Equal("blocked", logout!.Value.GetProperty("reason").GetString());
        Assert.True(await ApiFixture.WaitUntilAsync(() => hub.IsClosed));
        var login = await (await _api.LoginRawAsync(patient.Email, patient.Password)).ReadJsonAsync();
        Assert.Equal($"Your account has been blocked: {reason}", login.Message());
        var mail = _api.Emails.Find(patient.Email, "has been blocked");
        Assert.NotNull(mail);
        Assert.Contains(reason, mail!.Html);
    }

    [Fact]
    public async Task Unblock_LetsTheUserBackIn_AndEmailsThem()
    {
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();
        await admin.PostAsJsonAsync($"{Base}/users/{patient.UserId}/block", new { reason = "Temporary block" });

        var unblock = await admin.PostAsync($"{Base}/users/{patient.UserId}/unblock", null);

        Assert.Equal(HttpStatusCode.OK, unblock.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).StatusCode);
        Assert.True((await (await _api.LoginRawAsync(patient.Email, patient.Password)).ReadJsonAsync()).Success());
        Assert.NotNull(_api.Emails.Find(patient.Email, "account is active again"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync($"{Base}/users/{patient.UserId}/unblock", null)).StatusCode);
    }

    [Fact]
    public async Task ABlockedDoctor_IsHiddenAndCannotBeLinked()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();

        await admin.PostAsJsonAsync($"{Base}/users/{doctor.UserId}/block", new { reason = "Fake credentials" });

        var visible = await (await patient.Client.GetAsync("/api/Patient/Patient/AvailableDoctors")).ReadJsonAsync();
        Assert.DoesNotContain(visible.GetProperty("data").EnumerateArray(), d => d.GetProperty("id").GetInt32() == doctor.DoctorId);
        var link = await (await patient.Client.PostAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}", null)).ReadJsonAsync();
        Assert.False(link.Success());
        Assert.Equal("Doctor is not available.", link.Message());
    }

    // ---------------------------------------------------------------- delete / restore

    [Fact]
    public async Task Delete_BlocksLogin_UnlinksTheUsersConnections_AndRestoreBringsThemBack()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        var admin = await _api.AdminAsync();
        const string reason = "Policy violation";

        var noReason = await admin.DeleteWithBodyAsync($"{Base}/users/{patient.UserId}", new { reason = "" });
        var deleted = await admin.DeleteWithBodyAsync($"{Base}/users/{patient.UserId}", new { reason });

        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        var login = await (await _api.LoginRawAsync(patient.Email, patient.Password)).ReadJsonAsync();
        Assert.Equal("Invalid email or password", login.Message());
        Assert.Equal(HttpStatusCode.Unauthorized, (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).StatusCode);
        Assert.False(_api.Query(db => db.DoctorPatients.Single(dp => dp.PatientId == patient.PatientId).IsActive));
        Assert.Equal(0, _api.Query(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).ActivePatientsCount));
        Assert.True(_api.Query(db => db.Patients.Any(p => p.Id == patient.PatientId)));
        var notifications = await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.PatientUnlinked);
        Assert.Contains(notifications, n => n.GetProperty("message").GetString()!.StartsWith("An administrator ended the connection"));
        var mail = _api.Emails.Find(patient.Email, "has been deleted");
        Assert.NotNull(mail);
        Assert.Contains(reason, mail!.Html);

        var restore = await admin.PostAsync($"{Base}/users/{patient.UserId}/restore", null);

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.True((await (await _api.LoginRawAsync(patient.Email, patient.Password)).ReadJsonAsync()).Success());
        Assert.False(_api.Query(db => db.DoctorPatients.Single(dp => dp.PatientId == patient.PatientId).IsActive));
        Assert.NotNull(_api.Emails.Find(patient.Email, "has been restored"));
    }

    [Fact]
    public async Task AnAdmin_CannotBeBlockedOrDeleted()
    {
        var admin = await _api.AdminAsync();
        var secondAdmin = await _api.CreatePatientAsync();
        _api.Modify(db =>
        {
            var adminRoleId = db.Roles.Single(r => r.Name == "Admin").Id;
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = secondAdmin.UserId, RoleId = adminRoleId });
        });
        var auditRowsBefore = _api.Query(db => db.AuditLogs.Count());

        foreach (var target in new[] { _api.AdminUserId, secondAdmin.UserId })
        {
            var block = await admin.PostAsJsonAsync($"{Base}/users/{target}/block", new { reason = "Trying to block an admin" });
            var delete = await admin.DeleteWithBodyAsync($"{Base}/users/{target}", new { reason = "Trying to delete an admin" });

            Assert.Equal(HttpStatusCode.BadRequest, block.StatusCode);
            Assert.Equal("This action is not allowed on administrator accounts.", (await block.ReadJsonAsync()).Message());
            Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        }
        Assert.Equal(auditRowsBefore, _api.Query(db => db.AuditLogs.Count()));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"{Base}/users/does-not-exist/block", new { reason = "No such user" })).StatusCode);
    }

    // ---------------------------------------------------------------- doctors

    [Fact]
    public async Task AddDoctor_LetsTheDoctorLogInAtOnce_AndNeverEmailsThePassword()
    {
        var admin = await _api.AdminAsync();
        var email = ApiFixture.UniqueEmail("added");
        var form = new MultipartFormDataContent
        {
            { new StringContent("Added By Admin"), "FullName" },
            { new StringContent(ApiFixture.UniqueUserName()), "UserName" },
            { new StringContent(email), "Email" },
            { new StringContent(ApiFixture.Password), "Password" },
            { new StringContent("1"), "Gender" },
            { new StringContent("Dermatology"), "Specialization" }
        };

        var response = await admin.PostAsync($"{Base}/doctors", form);
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doctorId = json.GetProperty("data").GetInt32();
        var login = await _api.LoginAsync(email, ApiFixture.Password);
        Assert.False(string.IsNullOrEmpty(login.Token));
        var patient = await _api.CreatePatientAsync();
        var visible = await (await patient.Client.GetAsync("/api/Patient/Patient/AvailableDoctors")).ReadJsonAsync();
        Assert.Contains(visible.GetProperty("data").EnumerateArray(), d => d.GetProperty("id").GetInt32() == doctorId);
        var mail = _api.Emails.Find(email, "doctor account is ready");
        Assert.NotNull(mail);
        Assert.DoesNotContain(ApiFixture.Password, mail!.Html);
        Assert.DoesNotContain(ApiFixture.Password, mail.Text);
        var userId = _api.Query(db => db.Users.Single(u => u.Email == email).Id);
        Assert.Contains(AuditOf(userId), a => a.Action == AuditActions.DoctorCreatedByAdmin && a.ActorUserId == _api.AdminUserId);
    }

    [Fact]
    public async Task EditDoctor_RejectsAMaxPatientsBelowTheActiveCount_AndSavesValidValues()
    {
        var doctor = await _api.CreateDoctorAsync();
        var admin = await _api.AdminAsync();
        foreach (var _ in Enumerable.Range(0, 2))
        {
            await _api.LinkAsync(await _api.CreatePatientAsync(), doctor);
        }

        var tooLow = await admin.PatchAsJsonAsync($"{Base}/doctors/{doctor.DoctorId}", new { maxPatients = 1 });
        var valid = await admin.PatchAsJsonAsync($"{Base}/doctors/{doctor.DoctorId}", new { maxPatients = 5, specialization = "Nephrology", isAvailable = false });

        Assert.Equal(HttpStatusCode.BadRequest, tooLow.StatusCode);
        Assert.Contains("cannot be lower", (await tooLow.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var saved = _api.Query(db => db.Doctors.Single(d => d.Id == doctor.DoctorId));
        Assert.Equal(5, saved.MaxPatients);
        Assert.Equal("Nephrology", saved.Specialization);
        Assert.False(saved.IsAvailable);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsJsonAsync($"{Base}/doctors/9999999", new { maxPatients = 5 })).StatusCode);
    }

    // ---------------------------------------------------------------- audit log

    [Fact]
    public async Task EveryAdminAction_IsAudited_WithActorTargetAndReason()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, login: false);
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, await _api.CreateDoctorAsync());
        var admin = await _api.AdminAsync();

        await admin.PostAsync($"{Base}/doctors/{doctor.DoctorId}/approve", null);
        await admin.PostAsJsonAsync($"{Base}/users/{patient.UserId}/block", new { reason = "Audited block" });
        await admin.PostAsync($"{Base}/users/{patient.UserId}/unblock", null);
        await admin.DeleteWithBodyAsync($"{Base}/users/{patient.UserId}", new { reason = "Audited delete" });
        await admin.PostAsync($"{Base}/users/{patient.UserId}/restore", null);

        var doctorRows = AuditOf(doctor.UserId);
        var approved = Assert.Single(doctorRows, a => a.Action == AuditActions.DoctorApproved);
        Assert.Equal(_api.AdminUserId, approved.ActorUserId);
        Assert.Equal("Doctor", approved.EntityType);
        Assert.Equal(doctor.DoctorId.ToString(), approved.EntityId);

        var rows = AuditOf(patient.UserId);
        var blocked = Assert.Single(rows, a => a.Action == AuditActions.UserBlocked);
        Assert.Equal(_api.AdminUserId, blocked.ActorUserId);
        Assert.Equal("Audited block", blocked.Reason);
        Assert.Equal(patient.FullName, blocked.TargetName);
        Assert.Single(rows, a => a.Action == AuditActions.UserUnblocked);
        var deleted = Assert.Single(rows, a => a.Action == AuditActions.UserDeleted);
        Assert.Equal("Audited delete", deleted.Reason);
        Assert.Single(rows, a => a.Action == AuditActions.LinkRemovedByAdmin);
        Assert.Single(rows, a => a.Action == AuditActions.UserRestored);
    }

    [Fact]
    public async Task AFailedAdminAction_WritesNoAuditRow()
    {
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();
        await admin.PostAsJsonAsync($"{Base}/users/{patient.UserId}/block", new { reason = "First block" });
        var rowsBefore = AuditOf(patient.UserId).Count;

        var again = await admin.PostAsJsonAsync($"{Base}/users/{patient.UserId}/block", new { reason = "Second block" });
        var notBlocked = await admin.PostAsync($"{Base}/users/{(await _api.CreatePatientAsync()).UserId}/unblock", null);
        var adminTarget = await admin.PostAsJsonAsync($"{Base}/users/{_api.AdminUserId}/block", new { reason = "Blocking myself" });

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, notBlocked.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, adminTarget.StatusCode);
        Assert.Equal(rowsBefore, AuditOf(patient.UserId).Count);
        Assert.Empty(AuditOf(_api.AdminUserId).Where(a => a.Action == AuditActions.UserBlocked));
    }
}
