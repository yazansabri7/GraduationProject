using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class MedicationTests
{
    private readonly ApiFixture _api;

    public MedicationTests(ApiFixture api) => _api = api;

    private static async Task<List<JsonElement>> MyMedicationsAsync(TestUser patient)
    {
        var json = await (await patient.Client.GetAsync("/api/Medications/my")).ReadJsonAsync();
        return json.GetProperty("data").EnumerateArray().ToList();
    }

    private int MedicationId(int patientId, string name) =>
        _api.Query(db => db.Medications.Single(m => m.PatientId == patientId && m.Name == name).Id);

    private static object Medication(string name, string dosage = "10mg", string frequency = "daily") => new { name, dosage, frequency };

    private static object DoctorMedication(int patientId, string name, string dosage = "10mg", string frequency = "daily") =>
        new { patientId, name, dosage, frequency };

    // ---------------------------------------------------------------- the patient's own medications

    [Fact]
    public async Task Patient_CanAddListUpdateAndDeleteTheirOwnMedication()
    {
        var patient = await _api.CreatePatientAsync();

        var add = await patient.Client.PostAsJsonAsync("/api/Medications/my", Medication("Aspirin", "100mg", "daily"));
        var listed = await MyMedicationsAsync(patient);
        var id = listed.Single().GetProperty("id").GetInt32();
        var update = await patient.Client.PatchAsJsonAsync($"/api/Medications/my/{id}", Medication("Aspirin Plus", "200mg", "twice a day"));
        var afterUpdate = (await MyMedicationsAsync(patient)).Single();
        var delete = await patient.Client.DeleteAsync($"/api/Medications/my/{id}");

        Assert.Equal(HttpStatusCode.OK, add.StatusCode);
        Assert.Equal("Aspirin", listed.Single().GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("Aspirin Plus", afterUpdate.GetProperty("name").GetString());
        Assert.Equal("200mg", afterUpdate.GetProperty("dosage").GetString());
        Assert.Equal("twice a day", afterUpdate.GetProperty("frequency").GetString());
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        Assert.Empty(await MyMedicationsAsync(patient));
    }

    [Fact]
    public async Task Patient_SeesOnlyTheirOwnMedications()
    {
        var first = await _api.CreatePatientAsync();
        var second = await _api.CreatePatientAsync();
        await first.Client.PostAsJsonAsync("/api/Medications/my", Medication("OnlyMine"));

        Assert.Single(await MyMedicationsAsync(first));
        Assert.Empty(await MyMedicationsAsync(second));
    }

    [Fact]
    public async Task Patient_CannotUpdateOrDeleteAnotherPatientsMedication()
    {
        var owner = await _api.CreatePatientAsync();
        var intruder = await _api.CreatePatientAsync();
        await owner.Client.PostAsJsonAsync("/api/Medications/my", Medication("Private"));
        var id = MedicationId(owner.PatientId, "Private");

        var update = await intruder.Client.PatchAsJsonAsync($"/api/Medications/my/{id}", Medication("Hacked"));
        var delete = await intruder.Client.DeleteAsync($"/api/Medications/my/{id}");
        var missing = await intruder.Client.DeleteAsync("/api/Medications/my/9999999");

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Equal("Medication not found.", (await update.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        Assert.Equal("Medication not found.", (await delete.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("Private", _api.Query(db => db.Medications.Single(m => m.Id == id).Name));
    }

    [Fact]
    public async Task Patient_MedicationValidation_Returns400()
    {
        var patient = await _api.CreatePatientAsync();
        await patient.Client.PostAsJsonAsync("/api/Medications/my", Medication("Valid"));
        var id = MedicationId(patient.PatientId, "Valid");

        var emptyName = await patient.Client.PostAsJsonAsync("/api/Medications/my", Medication(""));
        var longDosage = await patient.Client.PostAsJsonAsync("/api/Medications/my", Medication("Drug", new string('d', 51)));
        var badUpdate = await patient.Client.PatchAsJsonAsync($"/api/Medications/my/{id}", Medication("Valid", "10mg", ""));

        foreach (var response in new[] { emptyName, longDosage, badUpdate })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Validation failed", (await response.ReadJsonAsync()).Message());
        }
        Assert.Single(await MyMedicationsAsync(patient));
    }

    [Fact]
    public async Task PatientMedicationEndpoints_NeedThePatientRole()
    {
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.GetAsync("/api/Medications/my")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.PostAsJsonAsync("/api/Medications/my", Medication("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.PatchAsJsonAsync("/api/Medications/my/1", Medication("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.DeleteAsync("/api/Medications/my/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Medications/my")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/Medications/my", Medication("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PatchAsJsonAsync("/api/Medications/my/1", Medication("X"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync("/api/Medications/my/1")).StatusCode);
    }

    // ---------------------------------------------------------------- the doctor's medications for a linked patient

    [Fact]
    public async Task Doctor_CanAddUpdateListAndDelete_ForALinkedPatient()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);

        var add = await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Metformin"));
        var id = MedicationId(patient.PatientId, "Metformin");
        var update = await doctor.Client.PatchAsJsonAsync($"/api/Medications/UpdateMedication/{id}", DoctorMedication(patient.PatientId, "Metformin XR", "500mg", "evening"));
        var listedByDoctor = await (await doctor.Client.GetAsync($"/api/Medications/patient/{patient.PatientId}")).ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, add.StatusCode);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var fromDoctor = listedByDoctor.GetProperty("data").EnumerateArray().Single();
        Assert.Equal("Metformin XR", fromDoctor.GetProperty("name").GetString());
        Assert.Equal("500mg", fromDoctor.GetProperty("dosage").GetString());
        Assert.Equal(doctor.FullName, fromDoctor.GetProperty("createdBy").GetString());
        Assert.Equal("Metformin XR", (await MyMedicationsAsync(patient)).Single().GetProperty("name").GetString());

        var delete = await doctor.Client.DeleteAsync($"/api/Medications/DeleteMedication/{id}");

        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        Assert.Empty(await MyMedicationsAsync(patient));
    }

    [Fact]
    public async Task AddingAMedication_NotifiesThePatient()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);

        await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Insulin"));

        var notifications = await _api.NotificationsOfTypeAsync(patient.Client, NotificationType.MedicationAdded);
        Assert.Single(notifications);
        Assert.Equal("New medication added", notifications[0].GetProperty("title").GetString());
        Assert.Equal($"Dr. {doctor.FullName} added Insulin to your medications.", notifications[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task Doctor_CannotManageMedicationsOfAPatientWhoIsNotLinked()
    {
        var doctor = await _api.CreateDoctorAsync();
        var linkedDoctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, linkedDoctor);
        await linkedDoctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Protected"));
        var id = MedicationId(patient.PatientId, "Protected");

        var add = await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Sneaky"));
        var list = await doctor.Client.GetAsync($"/api/Medications/patient/{patient.PatientId}");
        var update = await doctor.Client.PatchAsJsonAsync($"/api/Medications/UpdateMedication/{id}", DoctorMedication(patient.PatientId, "Changed"));
        var delete = await doctor.Client.DeleteAsync($"/api/Medications/DeleteMedication/{id}");

        foreach (var response in new[] { add, list, update, delete })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Doctor is not assigned to this patient.", (await response.ReadJsonAsync()).Message());
        }
        Assert.Equal("Protected", _api.Query(db => db.Medications.Single(m => m.Id == id).Name));
        Assert.False(_api.Query(db => db.Medications.Any(m => m.PatientId == patient.PatientId && m.Name == "Sneaky")));
    }

    [Fact]
    public async Task Doctor_LosesTheMedicationsOnceTheLinkIsEnded()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Temporary"));
        var id = MedicationId(patient.PatientId, "Temporary");
        Assert.Equal(HttpStatusCode.OK, (await doctor.Client.GetAsync($"/api/Medications/patient/{patient.PatientId}")).StatusCode);

        await patient.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}");

        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.GetAsync($"/api/Medications/patient/{patient.PatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.DeleteAsync($"/api/Medications/DeleteMedication/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Again"))).StatusCode);
        Assert.True(_api.Query(db => db.Medications.Any(m => m.Id == id)));
    }

    [Fact]
    public async Task Doctor_MedicationNotFoundAndChangingThePatient_AreRejected()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        var otherPatient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        await _api.LinkAsync(otherPatient, doctor);
        await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Fixed"));
        var id = MedicationId(patient.PatientId, "Fixed");

        var missingUpdate = await doctor.Client.PatchAsJsonAsync("/api/Medications/UpdateMedication/9999999", DoctorMedication(patient.PatientId, "X"));
        var missingDelete = await doctor.Client.DeleteAsync("/api/Medications/DeleteMedication/9999999");
        var moveToAnotherPatient = await doctor.Client.PatchAsJsonAsync($"/api/Medications/UpdateMedication/{id}", DoctorMedication(otherPatient.PatientId, "Fixed"));
        var unknownPatient = await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(9999999, "Ghost"));

        Assert.Equal("Medication not found.", (await missingUpdate.ReadJsonAsync()).Message());
        Assert.Equal("Medication not found.", (await missingDelete.ReadJsonAsync()).Message());
        Assert.Equal("Cannot change medication patient.", (await moveToAnotherPatient.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, unknownPatient.StatusCode);
        Assert.Equal(patient.PatientId, _api.Query(db => db.Medications.Single(m => m.Id == id).PatientId));
    }

    [Fact]
    public async Task Doctor_MedicationValidation_Returns400()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);

        var emptyName = await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, ""));
        var badPatientId = await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(0, "Drug"));
        var longFrequency = await doctor.Client.PostAsJsonAsync("/api/Medications/AddMedication", DoctorMedication(patient.PatientId, "Drug", "10mg", new string('f', 101)));

        foreach (var response in new[] { emptyName, badPatientId, longFrequency })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Validation failed", (await response.ReadJsonAsync()).Message());
        }
    }

    [Fact]
    public async Task DoctorMedicationEndpoints_NeedTheDoctorRole()
    {
        var patient = await _api.CreatePatientAsync();
        var anonymous = _api.CreateClient();
        var body = DoctorMedication(patient.PatientId, "X");

        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsJsonAsync("/api/Medications/AddMedication", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PatchAsJsonAsync("/api/Medications/UpdateMedication/1", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.DeleteAsync("/api/Medications/DeleteMedication/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync($"/api/Medications/patient/{patient.PatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/Medications/AddMedication", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PatchAsJsonAsync("/api/Medications/UpdateMedication/1", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync("/api/Medications/DeleteMedication/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/Medications/patient/{patient.PatientId}")).StatusCode);
    }
}
