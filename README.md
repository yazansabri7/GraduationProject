# ChatSystem

ASP.NET Core API (patients, doctors, admin, chat over SignalR, AI health analysis).

## Running the integration tests

The tests in `ChatSystem.Tests` start the real application in memory (`WebApplicationFactory<Program>`) and talk to it over HTTP and SignalR.

```
dotnet test ChatSystem.Tests
```

What you need:

- SQL Server on the same server as your development connection string (`ConnectionStrings:DefaultConnection` in
  `ChatSystem.PL/appsettings.Development.json`). The tests read the server from that file.
- Nothing else. No Gemini key and no email account are needed: the AI and the email sender are replaced by fakes
  (the fake email sender records every email, the fake AI counts its calls).

What the tests do:

- They use their **own database, `ChatSystem_Tests`**, on that server. It is dropped and re-created from the
  migrations once at the start of every run. The development database `ChatSystem` is never touched
  (the test setup refuses to run against any other database name).
- The app runs in the `Development` environment, so the demo users (for example the admin `Admin@Gmail.com`) are seeded.
- Rate limits are raised for most tests. `RateLimitTests` uses the real limits from `appsettings.json`.
- Every test creates its own users (unique e-mail addresses), so the tests do not depend on each other or on their order.
- Uploaded test certificates are written to `ChatSystem.PL/App_Data/Certificates` while the tests run and are removed afterwards.

Useful commands:

```
dotnet test ChatSystem.Tests --filter "FullyQualifiedName~AdminTests"   # one area
dotnet test ChatSystem.Tests --logger "console;verbosity=normal"        # every test name
```

If Visual Studio is running the API (it locks `ChatSystem.PL\bin\Debug`), stop it first or run the tests in the
other configuration: `dotnet test ChatSystem.Tests -c Release`.

## What the tests cover

Every controller endpoint (67) and both SignalR hubs are covered, each with a success case, an authorization case
(wrong role gives 403, no token gives 401) and a validation or not-found case where it applies.

| Area | Test classes |
|---|---|
| Registration, login, tokens, logout, confirm e-mail, profile picture | `AuthTests`, `AccountEndpointTests`, `FileTests` |
| Password reset | `PasswordResetTests` |
| Doctor approval, resubmission | `DoctorApprovalTests` |
| Linking, unlinking, doctor's patients | `LinkingTests`, `DoctorPatientsTests` |
| Chat (REST and both hubs) | `ChatTests`, `ChatAccessTests` |
| Readings | `ReadingTests`, `ReadingManagementTests` |
| Medications | `MedicationTests` |
| Profiles (patient, doctor, admin) | `ProfileTests` |
| Notifications | `NotificationTests` |
| AI analysis and history | `AiAnalysisTests`, `HealthAnalysisHistoryTests` |
| Admin (stats, users, block/delete, doctors, audit log) | `AdminTests`, `AdminEndpointTests` |
| Rate limiting, error handling | `RateLimitTests`, `ErrorHandlingTests` |
