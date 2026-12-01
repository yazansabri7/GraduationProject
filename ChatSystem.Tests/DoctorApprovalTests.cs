using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class DoctorApprovalTests
{
    private readonly ApiFixture _api;

    public DoctorApprovalTests(ApiFixture api) => _api = api;

    private DoctorApprovalStatus StatusOf(int doctorId) => _api.Query(db => db.Doctors.Single(d => d.Id == doctorId).ApprovalStatus);

    private async Task<List<int>> AvailableDoctorIdsAsync()
    {
        var patient = await _api.CreatePatientAsync();
        var json = await (await patient.Client.GetAsync("/api/Patient/Patient/AvailableDoctors")).ReadJsonAsync();
        return json.GetProperty("data").EnumerateArray().Select(d => d.GetProperty("id").GetInt32()).ToList();
    }

    [Fact]
    public async Task RegisteringADoctor_CreatesAPendingDoctor_NotifiesTheAdmin_AndEmailsTheDoctor()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, confirm: false, login: false);
        var admin = await _api.AdminAsync();

        Assert.Equal(DoctorApprovalStatus.Pending, StatusOf(doctor.DoctorId));
        var notifications = await _api.NotificationsOfTypeAsync(admin, NotificationType.DoctorRegistered);
        var forThisDoctor = notifications.Single(n => n.GetProperty("referenceId").GetInt32() == doctor.DoctorId);
        Assert.Equal("New doctor registration", forThisDoctor.GetProperty("title").GetString());
        Assert.Contains(doctor.FullName, forThisDoctor.GetProperty("message").GetString());
        var mail = _api.Emails.Find(doctor.Email, "doctor application is under review");
        Assert.NotNull(mail);
        Assert.Contains("1-2 working days", mail!.Html);
    }

    [Fact]
    public async Task APendingDoctor_CannotLogIn_AndIsHiddenFromThePatients()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, login: false);

        var login = await (await _api.LoginRawAsync(doctor.Email, doctor.Password)).ReadJsonAsync();
        var visible = await AvailableDoctorIdsAsync();

        Assert.False(login.Success());
        Assert.Equal("Your account is pending admin approval.", login.Message());
        Assert.DoesNotContain(doctor.DoctorId, visible);
    }

    [Fact]
    public async Task RejectingADoctor_ShowsTheReasonAtLogin_AndEmailsIt()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, login: false);
        var admin = await _api.AdminAsync();
        const string reason = "The certificate is not readable";

        var reject = await admin.PostAsJsonAsync($"/api/Admin/Admin/doctors/{doctor.DoctorId}/reject", new { reason });
        var login = await (await _api.LoginRawAsync(doctor.Email, doctor.Password)).ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        Assert.Equal(DoctorApprovalStatus.Rejected, StatusOf(doctor.DoctorId));
        Assert.Equal($"Your registration was rejected: {reason}. You can upload a new certificate.", login.Message());
        var mail = _api.Emails.Find(doctor.Email, "Update on your ChatSystem doctor application");
        Assert.NotNull(mail);
        Assert.Contains(reason, mail!.Html);
    }

    [Fact]
    public async Task RejectingWithATooShortReason_Is400()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, login: false);
        var admin = await _api.AdminAsync();

        var response = await admin.PostAsJsonAsync($"/api/Admin/Admin/doctors/{doctor.DoctorId}/reject", new { reason = "no" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(DoctorApprovalStatus.Pending, StatusOf(doctor.DoctorId));
    }

    [Fact]
    public async Task ARejectedDoctor_CanResubmit_AndGoesBackToPending()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, login: false);
        var admin = await _api.AdminAsync();
        await admin.PostAsJsonAsync($"/api/Admin/Admin/doctors/{doctor.DoctorId}/reject", new { reason = "Please upload a clearer file" });

        var form = new MultipartFormDataContent
        {
            { new StringContent(doctor.Email), "Email" },
            { new StringContent(doctor.Password), "Password" }
        };
        var file = new ByteArrayContent(ApiFixture.SmallPdf);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        form.Add(file, "CertificateFile", "new-certificate.pdf");
        var response = await _api.CreateClient().PostAsync("/api/Account/ResubmitDoctorCertificate", form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DoctorApprovalStatus.Pending, StatusOf(doctor.DoctorId));
        Assert.Null(_api.Query(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).RejectionReason));
        var notifications = await _api.NotificationsOfTypeAsync(admin, NotificationType.DoctorRegistered);
        Assert.Contains(notifications, n =>
            n.GetProperty("referenceId").GetInt32() == doctor.DoctorId &&
            n.GetProperty("title").GetString() == "Doctor resubmitted a certificate");
        Assert.NotNull(_api.Emails.Find(doctor.Email, "We received your new certificate"));
    }

    [Fact]
    public async Task ResubmittingWithAWrongPassword_IsRejected()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, login: false);
        var admin = await _api.AdminAsync();
        await admin.PostAsJsonAsync($"/api/Admin/Admin/doctors/{doctor.DoctorId}/reject", new { reason = "Please upload a clearer file" });

        var form = new MultipartFormDataContent
        {
            { new StringContent(doctor.Email), "Email" },
            { new StringContent("Wrong@12345"), "Password" },
            { new ByteArrayContent(ApiFixture.SmallPdf), "CertificateFile", "new.pdf" }
        };
        var response = await _api.CreateClient().PostAsync("/api/Account/ResubmitDoctorCertificate", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(DoctorApprovalStatus.Rejected, StatusOf(doctor.DoctorId));
    }

    [Fact]
    public async Task ApprovingADoctor_LetsThemLogIn_ListsThemAndNotifiesThem()
    {
        var doctor = await _api.CreateDoctorAsync(approve: false, login: false);

        await _api.ApproveDoctorAsync(doctor.DoctorId);
        await _api.SignInAsync(doctor);
        var visible = await AvailableDoctorIdsAsync();

        Assert.Equal(DoctorApprovalStatus.Approved, StatusOf(doctor.DoctorId));
        Assert.False(string.IsNullOrEmpty(doctor.Token));
        Assert.Contains(doctor.DoctorId, visible);
        var notifications = await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.DoctorApproved);
        Assert.Single(notifications);
        Assert.NotNull(_api.Emails.Find(doctor.Email, "doctor account is approved"));
    }

    [Fact]
    public async Task ApprovingTwice_Is400_AndAMissingDoctorIs404()
    {
        var doctor = await _api.CreateDoctorAsync();
        var admin = await _api.AdminAsync();

        var again = await admin.PostAsync($"/api/Admin/Admin/doctors/{doctor.DoctorId}/approve", null);
        var missing = await admin.PostAsync("/api/Admin/Admin/doctors/9999999/approve", null);

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
