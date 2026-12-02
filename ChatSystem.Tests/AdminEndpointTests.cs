using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChatSystem.Tests;

// The admin endpoints that AdminTests does not cover: lists, details, audit log, unlinking and the error cases
[Collection(ApiCollection.Name)]
public class AdminEndpointTests
{
    private const string Base = "/api/Admin/Admin";

    private readonly ApiFixture _api;

    public AdminEndpointTests(ApiFixture api) => _api = api;

    private static List<JsonElement> Items(JsonElement json) => json.GetProperty("data").GetProperty("items").EnumerateArray().ToList();

    // ---------------------------------------------------------------- doctors list

    [Fact]
    public async Task DoctorsList_DefaultsToPending_AndFiltersByStatus()
    {
        var pending = await _api.CreateDoctorAsync(approve: false, login: false);
        var approved = await _api.CreateDoctorAsync();
        var rejected = await _api.CreateDoctorAsync(approve: false, login: false);
        var admin = await _api.AdminAsync();
        await admin.PostAsJsonAsync($"{Base}/doctors/{rejected.DoctorId}/reject", new { reason = "Not a valid certificate" });

        var defaultList = await (await admin.GetAsync($"{Base}/doctors")).ReadJsonAsync();
        var approvedList = await (await admin.GetAsync($"{Base}/doctors?status=Approved")).ReadJsonAsync();
        var rejectedList = await (await admin.GetAsync($"{Base}/doctors?status=Rejected")).ReadJsonAsync();

        var pendingItem = defaultList.GetProperty("data").EnumerateArray().Single(d => d.GetProperty("doctorId").GetInt32() == pending.DoctorId);
        Assert.Equal("Pending", pendingItem.GetProperty("approvalStatus").GetString());
        Assert.True(pendingItem.GetProperty("hasCertificate").GetBoolean());
        Assert.Equal(pending.Email, pendingItem.GetProperty("email").GetString());
        Assert.Equal("Cardiology", pendingItem.GetProperty("specialization").GetString());
        Assert.DoesNotContain(defaultList.GetProperty("data").EnumerateArray(), d => d.GetProperty("doctorId").GetInt32() == approved.DoctorId);
        Assert.Contains(approvedList.GetProperty("data").EnumerateArray(), d => d.GetProperty("doctorId").GetInt32() == approved.DoctorId);
        var rejectedItem = rejectedList.GetProperty("data").EnumerateArray().Single(d => d.GetProperty("doctorId").GetInt32() == rejected.DoctorId);
        Assert.Equal("Not a valid certificate", rejectedItem.GetProperty("rejectionReason").GetString());
    }

    [Fact]
    public async Task DoctorsList_IsNewestFirst_AndRejectsAnUnknownStatus()
    {
        var older = await _api.CreateDoctorAsync(approve: false, login: false);
        var newer = await _api.CreateDoctorAsync(approve: false, login: false);
        var admin = await _api.AdminAsync();

        var list = await (await admin.GetAsync($"{Base}/doctors?status=Pending")).ReadJsonAsync();
        var invalid = await admin.GetAsync($"{Base}/doctors?status=Nonsense");

        var ids = list.GetProperty("data").EnumerateArray().Select(d => d.GetProperty("doctorId").GetInt32()).ToList();
        Assert.True(ids.IndexOf(newer.DoctorId) < ids.IndexOf(older.DoctorId));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    // ---------------------------------------------------------------- user details

    [Fact]
    public async Task UserDetails_ForAPatient_ShowTheMedicalSummary()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync(fullName: "Detailed Patient");
        await _api.LinkAsync(patient, doctor);
        await patient.Client.PostAsJsonAsync("/api/Readings/my", new { systolic = 120, diastolic = 80 });
        await patient.Client.PostAsJsonAsync("/api/Readings/my", new { systolic = 125, diastolic = 82 });
        await patient.Client.PostAsync("/api/HealthAnalysis/my/analyze", null);
        var admin = await _api.AdminAsync();

        var json = await (await admin.GetAsync($"{Base}/users/{patient.UserId}")).ReadJsonAsync();

        var data = json.GetProperty("data");
        Assert.Equal("Detailed Patient", data.GetProperty("fullName").GetString());
        Assert.Equal("Patient", data.GetProperty("role").GetString());
        Assert.Equal(patient.PatientId, data.GetProperty("patientId").GetInt32());
        Assert.Equal(170, data.GetProperty("height").GetDouble());
        Assert.Equal(70, data.GetProperty("weight").GetDouble());
        Assert.True(data.GetProperty("age").GetInt32() > 0);
        Assert.Equal(2, data.GetProperty("readingsCount").GetInt32());
        var linked = Assert.Single(data.GetProperty("activeDoctors").EnumerateArray());
        Assert.Equal(doctor.DoctorId, linked.GetProperty("doctorId").GetInt32());
        Assert.Equal("Low", data.GetProperty("latestAnalysis").GetProperty("riskLevel").GetString());
        Assert.False(data.GetProperty("isBlocked").GetBoolean());
    }

    [Fact]
    public async Task UserDetails_ForADoctor_ShowTheDoctorSummary_AndTheRecentAuditLog()
    {
        var doctor = await _api.CreateDoctorAsync();
        var admin = await _api.AdminAsync();

        var json = await (await admin.GetAsync($"{Base}/users/{doctor.UserId}")).ReadJsonAsync();

        var data = json.GetProperty("data");
        Assert.Equal("Doctor", data.GetProperty("role").GetString());
        Assert.Equal(doctor.DoctorId, data.GetProperty("doctorId").GetInt32());
        Assert.Equal("Approved", data.GetProperty("approvalStatus").GetString());
        Assert.True(data.GetProperty("isAvailable").GetBoolean());
        Assert.Equal(20, data.GetProperty("maxPatients").GetInt32());
        Assert.Equal(0, data.GetProperty("activePatientsCount").GetInt32());
        Assert.True(data.GetProperty("hasCertificate").GetBoolean());
        Assert.Contains(data.GetProperty("recentAuditLogs").EnumerateArray(), a => a.GetProperty("action").GetString() == AuditActions.DoctorApproved);
    }

    [Fact]
    public async Task UserDetails_ForAMissingUser_Is404()
    {
        var admin = await _api.AdminAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Base}/users/no-such-user")).StatusCode);
    }

    // ---------------------------------------------------------------- audit log endpoint

    [Fact]
    public async Task AuditLogs_CanBeFilteredAndPaged()
    {
        var patient = await _api.CreatePatientAsync(fullName: "Audited " + Guid.NewGuid().ToString("N")[..8]);
        var admin = await _api.AdminAsync();
        await admin.PostAsJsonAsync($"{Base}/users/{patient.UserId}/block", new { reason = "Audit endpoint test" });
        await admin.PostAsync($"{Base}/users/{patient.UserId}/unblock", null);

        var byTarget = await (await admin.GetAsync($"{Base}/audit-logs?targetUserId={patient.UserId}")).ReadJsonAsync();
        var byAction = await (await admin.GetAsync($"{Base}/audit-logs?targetUserId={patient.UserId}&action={AuditActions.UserBlocked}")).ReadJsonAsync();
        var bySearch = await (await admin.GetAsync($"{Base}/audit-logs?search={Uri.EscapeDataString(patient.FullName.ToLower())}")).ReadJsonAsync();
        var byActor = await (await admin.GetAsync($"{Base}/audit-logs?actorUserId={_api.AdminUserId}&targetUserId={patient.UserId}")).ReadJsonAsync();
        var paged = await (await admin.GetAsync($"{Base}/audit-logs?targetUserId={patient.UserId}&pageSize=1&page=2")).ReadJsonAsync();
        var future = await (await admin.GetAsync($"{Base}/audit-logs?targetUserId={patient.UserId}&from={Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("o"))}")).ReadJsonAsync();

        // newest first
        Assert.Equal(new[] { AuditActions.UserUnblocked, AuditActions.UserBlocked }, Items(byTarget).Select(a => a.GetProperty("action").GetString()));
        Assert.Equal(2, byTarget.GetProperty("data").GetProperty("totalCount").GetInt32());
        var blocked = Assert.Single(Items(byAction));
        Assert.Equal("Audit endpoint test", blocked.GetProperty("reason").GetString());
        Assert.Equal(_api.AdminUserId, blocked.GetProperty("actorUserId").GetString());
        Assert.Equal(patient.FullName, blocked.GetProperty("targetName").GetString());
        Assert.Equal(2, Items(bySearch).Count);
        Assert.Equal(2, Items(byActor).Count);
        Assert.Single(Items(paged));
        Assert.Equal(2, paged.GetProperty("data").GetProperty("page").GetInt32());
        Assert.Empty(Items(future));
    }

    [Fact]
    public async Task AuditLogs_ShowWhatChanged_ForADoctorEdit()
    {
        var doctor = await _api.CreateDoctorAsync();
        var admin = await _api.AdminAsync();
        await admin.PatchAsJsonAsync($"{Base}/doctors/{doctor.DoctorId}", new { maxPatients = 7 });

        var json = await (await admin.GetAsync($"{Base}/audit-logs?targetUserId={doctor.UserId}&action={AuditActions.DoctorUpdated}")).ReadJsonAsync();

        var row = Assert.Single(Items(json));
        Assert.Equal(JsonValueKind.Object, row.GetProperty("changes").ValueKind);
    }

    [Fact]
    public async Task AuditLogs_WithAnInvalidPageSize_Is400()
    {
        var admin = await _api.AdminAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Base}/audit-logs?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Base}/audit-logs?page=0")).StatusCode);
    }

    // ---------------------------------------------------------------- unlinking by the admin

    [Fact]
    public async Task Admin_CanEndAConnection_AndBothSidesAreNotified()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        var admin = await _api.AdminAsync();

        var response = await admin.DeleteAsync($"{Base}/doctors/{doctor.DoctorId}/patients/{patient.PatientId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(_api.Query(db => db.DoctorPatients.Single(dp => dp.PatientId == patient.PatientId).IsActive));
        Assert.Equal(0, _api.Query(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).ActivePatientsCount));
        var doctorNotes = await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.PatientUnlinked);
        var patientNotes = await _api.NotificationsOfTypeAsync(patient.Client, NotificationType.PatientUnlinked);
        Assert.StartsWith("An administrator ended the connection", doctorNotes.Single().GetProperty("message").GetString());
        Assert.StartsWith("An administrator ended the connection", patientNotes.Single().GetProperty("message").GetString());
        var audit = _api.Query(db => db.AuditLogs.Where(a => a.TargetUserId == patient.UserId && a.Action == AuditActions.LinkRemovedByAdmin).ToList());
        Assert.Equal(_api.AdminUserId, Assert.Single(audit).ActorUserId);
    }

    [Fact]
    public async Task Admin_EndingAConnection_ThatDoesNotExist_Is404()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();

        var notConnected = await admin.DeleteAsync($"{Base}/doctors/{doctor.DoctorId}/patients/{patient.PatientId}");
        var missing = await admin.DeleteAsync($"{Base}/doctors/9999999/patients/9999999");

        Assert.Equal(HttpStatusCode.NotFound, notConnected.StatusCode);
        Assert.Equal("These users are not connected.", (await notConnected.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    // ---------------------------------------------------------------- error cases

    [Fact]
    public async Task BlockAndDelete_WithATooShortReason_Is400_AndUnknownUsersAre404()
    {
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();

        var shortBlock = await admin.PostAsJsonAsync($"{Base}/users/{patient.UserId}/block", new { reason = "abc" });
        var shortDelete = await admin.DeleteWithBodyAsync($"{Base}/users/{patient.UserId}", new { reason = "abc" });

        Assert.Equal(HttpStatusCode.BadRequest, shortBlock.StatusCode);
        Assert.Equal("Validation failed", (await shortBlock.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, shortDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"{Base}/users/no-such-user/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"{Base}/users/no-such-user/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteWithBodyAsync($"{Base}/users/no-such-user", new { reason = "Does not exist" })).StatusCode);
        Assert.False(_api.Query(db => db.Users.Single(u => u.Id == patient.UserId).IsBlocked));
    }

    [Fact]
    public async Task Delete_Twice_AndRestoreOfAnActiveUser_Are400()
    {
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();
        var restoreActive = await admin.PostAsync($"{Base}/users/{patient.UserId}/restore", null);
        await admin.DeleteWithBodyAsync($"{Base}/users/{patient.UserId}", new { reason = "First delete" });

        var secondDelete = await admin.DeleteWithBodyAsync($"{Base}/users/{patient.UserId}", new { reason = "Second delete" });

        Assert.Equal(HttpStatusCode.BadRequest, restoreActive.StatusCode);
        Assert.Equal("User is not deleted.", (await restoreActive.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, secondDelete.StatusCode);
        Assert.Equal("User is already deleted.", (await secondDelete.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task AddDoctor_Errors_AreReported()
    {
        var existing = await _api.CreateDoctorAsync();
        var admin = await _api.AdminAsync();

        MultipartFormDataContent Form(string email, string password, string? specialization)
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent("Admin Added"), "FullName" }, { new StringContent(ApiFixture.UniqueUserName()), "UserName" },
                { new StringContent(email), "Email" }, { new StringContent(password), "Password" }, { new StringContent("1"), "Gender" }
            };
            if (specialization != null) form.Add(new StringContent(specialization), "Specialization");
            return form;
        }

        var noSpecialization = await admin.PostAsync($"{Base}/doctors", Form(ApiFixture.UniqueEmail("a"), ApiFixture.Password, null));
        var duplicate = await admin.PostAsync($"{Base}/doctors", Form(existing.Email, ApiFixture.Password, "ENT"));
        var weak = await admin.PostAsync($"{Base}/doctors", Form(ApiFixture.UniqueEmail("w"), "weak", "ENT"));

        Assert.Equal(HttpStatusCode.BadRequest, noSpecialization.StatusCode);
        Assert.Equal("Validation failed", (await noSpecialization.ReadJsonAsync()).Message());
        Assert.Equal("this Email is already exist", (await duplicate.ReadJsonAsync()).Message());
        var weakJson = await weak.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal("Failed to create user", weakJson.Message());
    }

    [Fact]
    public async Task AddDoctor_WithoutACertificate_HasNoCertificateToDownload()
    {
        var admin = await _api.AdminAsync();
        var form = new MultipartFormDataContent
        {
            { new StringContent("No Certificate"), "FullName" }, { new StringContent(ApiFixture.UniqueUserName()), "UserName" },
            { new StringContent(ApiFixture.UniqueEmail("nocert")), "Email" }, { new StringContent(ApiFixture.Password), "Password" },
            { new StringContent("1"), "Gender" }, { new StringContent("ENT"), "Specialization" }
        };
        var created = await (await admin.PostAsync($"{Base}/doctors", form)).ReadJsonAsync();
        var doctorId = created.GetProperty("data").GetInt32();

        var download = await admin.GetAsync($"{Base}/doctors/{doctorId}/certificate");
        var missing = await admin.GetAsync($"{Base}/doctors/9999999/certificate");

        Assert.Equal(HttpStatusCode.NotFound, download.StatusCode);
        Assert.Equal("No certificate file found for this doctor.", (await download.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Theory]
    [InlineData("{\"maxPatients\":0}")]
    [InlineData("{\"maxPatients\":201}")]
    [InlineData("{\"specialization\":\"x\"}")]
    public async Task EditDoctor_WithInvalidValues_Is400(string body)
    {
        var doctor = await _api.CreateDoctorAsync();
        var admin = await _api.AdminAsync();

        var response = await admin.PatchAsync($"{Base}/doctors/{doctor.DoctorId}", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Validation failed", (await response.ReadJsonAsync()).Message());
        Assert.Equal(20, _api.Query(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).MaxPatients));
    }

    // ---------------------------------------------------------------- authorization for every admin endpoint

    [Fact]
    public async Task EveryAdminEndpoint_IsForbiddenForNonAdmins_AndNeedsALogin()
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();
        var endpoints = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Get, $"{Base}/stats", null),
            (HttpMethod.Get, $"{Base}/users", null),
            (HttpMethod.Get, $"{Base}/users/{patient.UserId}", null),
            (HttpMethod.Get, $"{Base}/audit-logs", null),
            (HttpMethod.Get, $"{Base}/doctors", null),
            (HttpMethod.Get, $"{Base}/doctors/{doctor.DoctorId}/certificate", null),
            (HttpMethod.Get, $"{Base}/profile", null),
            (HttpMethod.Post, $"{Base}/profile", new { city = "X" }),
            (HttpMethod.Post, $"{Base}/users/{patient.UserId}/block", new { reason = "not allowed" }),
            (HttpMethod.Post, $"{Base}/users/{patient.UserId}/unblock", null),
            (HttpMethod.Delete, $"{Base}/users/{patient.UserId}", new { reason = "not allowed" }),
            (HttpMethod.Post, $"{Base}/users/{patient.UserId}/restore", null),
            (HttpMethod.Post, $"{Base}/doctors", null),
            (HttpMethod.Patch, $"{Base}/doctors/{doctor.DoctorId}", new { maxPatients = 5 }),
            (HttpMethod.Post, $"{Base}/doctors/{doctor.DoctorId}/approve", null),
            (HttpMethod.Post, $"{Base}/doctors/{doctor.DoctorId}/reject", new { reason = "not allowed" }),
            (HttpMethod.Delete, $"{Base}/doctors/{doctor.DoctorId}/patients/{patient.PatientId}", null)
        };

        foreach (var (method, url, body) in endpoints)
        {
            foreach (var (client, expected) in new[] { (patient.Client, HttpStatusCode.Forbidden), (doctor.Client, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
            {
                var request = new HttpRequestMessage(method, url);
                if (body != null) request.Content = JsonContent.Create(body);
                var response = await client.SendAsync(request);
                Assert.True(response.StatusCode == expected, $"{method} {url} returned {(int)response.StatusCode}, expected {(int)expected}");
            }
        }
        Assert.False(_api.Query(db => db.Users.Single(u => u.Id == patient.UserId).IsBlocked));
    }
}
