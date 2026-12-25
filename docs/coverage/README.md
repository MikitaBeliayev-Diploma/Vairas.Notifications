# Vairas.Notifications — code coverage

**Line coverage 88.17 %** (2922/3314 executable lines), branch coverage 81.62 % — threshold 70 % **met**. Generated 2026-12-25.

| Assembly | Line % | Lines | Branch % |
|---|---:|---:|---:|
| Vairas.Notifications | 78.2 | 1302/1665 | 65.07 |
| Vairas.Notifications.Business | 98.4 | 1045/1062 | 94.87 |
| Vairas.Notifications.Domain | 100.0 | 248/248 | 93.1 |
| Vairas.Notifications.Persistence | 96.46 | 327/339 | 90.91 |

## How it was measured

- Tool: coverlet (`XPlat Code Coverage`) driven by `Backend/local/coverage.py`; settings `Vairas.Notifications/coverage.runsettings` (migrations and test assemblies excluded).
- Test projects: `Vairas.Notifications.Business.Tests`, `Vairas.Notifications.Domain.Tests`, `Vairas.Notifications.Tests`; line hits of all test projects of the service are merged (maximum per line), so shared code is never counted twice.
- Filter: `TestCategory!=Broker`. Broker tests need the Service Bus emulator and are executed (and passed) separately by `local/test_all.py`.
- The numbers are measured line coverage, not a statement about functional completeness; acceptance status is tracked in `Verification/ba-traceability.md` of the project workspace.

## Reproduce

```powershell
cd Backend
py -3 local/coverage.py --services Vairas.Notifications --filter "TestCategory!=Broker" --threshold 70
```

## Files

`coverage-summary.json` (machine-readable, per file) and `index.html` (per-file table, lowest coverage first) are in this folder.

## Least covered files

| File | Line % | Lines |
|---|---:|---:|
| `Startup/DatabaseProvisioning.cs` | 0.0 | 0/75 |
| `Workers/NotificationTelemetry.cs` | 0.0 | 0/7 |
| `Workers/DeliveryWorker.cs` | 8.33 | 6/72 |
| `Startup/StartupCommands.cs` | 19.67 | 12/61 |
| `Configuration/Options/NotificationBusOptionsValidator.cs` | 35.71 | 5/14 |
| `Workers/InboxWorker.cs` | 48.54 | 83/171 |
| `Configuration/Options/JwtOptionsValidator.cs` | 66.67 | 8/12 |
| `Configuration/Options/DeliveryOptionsValidator.cs` | 70.0 | 14/20 |
