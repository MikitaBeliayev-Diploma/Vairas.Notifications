# Vairas Notifications

Durable in-app and email notifications for lesson and learning events (ASP.NET Core 10, PostgreSQL via Npgsql with
row-level security). It consumes Scheduling and Learning events through Service Bus subscriptions, resolves
recipients and contact data from the owning services at send time, and delivers through the Gmail API with an
attempt ledger and reconciliation of uncertain sends.

## Projects

| Project | Responsibility |
|---|---|
| `Vairas.Notifications` | HTTP API: `Controllers/<Feature>/` with its `Requests/` and `Responses/`, `Mappings/`, `Constants/`, `Configuration/*Configuration`, `Utils/`, `Middleware/`, `Security/` (the current actor), `Integrations/` (clients of the owning services, the workload token, the Gmail provider), `Workers/` (event inbox, delivery), operator commands (`Startup/`) |
| `Vairas.Notifications.Business` | `Services/` (templates, notifications, the processor of source events, the delivery processor, the command journal), `Commands/`, `Dtos/`, `Models/`, interfaces of repositories and dependencies |
| `Vairas.Notifications.Domain` | Templates, notifications, delivery attempts and receipts with their behaviour, rendering of a template, `Exceptions/`, `Metadata/` (limits and database names shared by validation and mapping) |
| `Vairas.Notifications.Persistence` | `Repositories/`, `UnitOfWork` (transactions scoped to a school), `EntityTypeConfigurations/` (EF Core mappings), the work queue of the workers, SQL migrations with their migrator, content retention (`Maintenance/`) |
| `Vairas.Notifications.Domain.Tests` | Unit tests of the entities |
| `Vairas.Notifications.Business.Tests` | Unit tests of the services; repositories and dependencies are Moq mocks, no connections |
| `Vairas.Notifications.Tests` | Tests of the API project: integration tests over HTTP against PostgreSQL in a Testcontainers container (`Api/`, `Database/`, `Workers/`), unit tests of its own classes (`Integrations/`, `Middleware/`, `Workers/InboxWorkerTests`), the six-service suite (`Services/`) and the broker test |

Each layer registers its own services in `DependencyInjection.cs` (`AddBusiness`, `AddPersistence`, `AddApi`). Data
crosses layers as `Request` → command → entity and back as entity → `Dto` → `Response`. Expected errors are exceptions
without codes; the HTTP status and the `code` of the problem response are chosen by exception type in
`Utils/ExceptionExtensions`, and the reason is the `title` of the response. The rules are described in
`../../Documentation/Backend/CONVENTIONS.md`.

## Dependencies

PostgreSQL 17, Authentication, User Management, School Management, Scheduling, Learning; Service Bus (emulator
locally) and the Gmail API (a local wire double in the e2e stack). Local origin `https://localhost:7600`.

## Essential configuration

Options are bound and validated at startup (`Configuration/OptionsConfiguration.cs`). Use `__` in environment variables.

| Section | Notes |
|---|---|
| `ConnectionStrings:Notifications` | required, restricted runtime role |
| `ConnectionStrings:Delivery` | separate worker role; required only when `Delivery:Enabled` or `ServiceBus:Enabled` |
| `Authentication` | HTTPS `Authority`/`Issuer`, `UserAudience` |
| `Dependencies` | HTTPS origins of the owning services, workload `ClientId`/`ClientSecret`/`Scope` |
| `Delivery` | `Enabled`, `ApplicationOrigin` (HTTPS origin), bounds; enabling requires `Gmail:Enabled` |
| `Gmail` | `Enabled`, `Sender`, OAuth credentials; endpoint overrides are accepted only in Development |
| `ServiceBus` | `Enabled`, namespace or connection string, topics, subscription |

## Run locally

```powershell
dotnet run --project Vairas.Notifications --launch-profile https
dotnet run --project Vairas.Notifications -- --initialize   # operator command: provision, migrate, grant
```

The complete local stack is started from `../local/Start.ps1`.

## Tests

```powershell
dotnet test Vairas.Notifications.Domain.Tests                              # unit tests, no Docker
dotnet test Vairas.Notifications.Business.Tests                            # unit tests, no Docker
dotnet test Vairas.Notifications.Tests --filter "TestCategory=Unit"        # unit tests of the API project, no Docker
dotnet test Vairas.Notifications.Tests --filter "TestCategory=Integration" # HTTP + PostgreSQL, Docker required
./scripts/verify.ps1 -SkipIntegration           # build, unit tests with the coverage gate (Business and Domain >= 70 %)
./scripts/verify.ps1                            # the same plus the integration tests
./scripts/test-broker.ps1 -AcceptMicrosoftEula  # Service Bus emulator: the broker test and the six-service suite
```

When the sources of Authentication, User Management, School Management, Scheduling and Learning Tracking lie next to
this repository, the integration run also starts all six services together (`Services/SixServiceTests`) and captures
the examples of their events in `evidence/`; `node scripts/validate-contracts.cjs` checks them against `api/`.

Readiness (`/health/ready`) answers 200 when the tables can be read by the runtime role; liveness (`/health/live`)
does not depend on the database.

API exports: `api/`. Extended notes, Azure/deployment material, validation reports and evidence:
`../../Documentation/Communication/Api/notifications.openapi.yaml` (published contract) and `../../Documentation/Database/notifications/` (database).

## Tests and coverage

Requirements: .NET SDK 10 and Docker (PostgreSQL integration tests start a throw-away container via Testcontainers).

```powershell
dotnet test Vairas.Notifications.slnx                  # unit + integration tests
dotnet test Vairas.Notifications.slnx --collect:"XPlat Code Coverage" --settings coverage.runsettings --results-directory TestResults   # measure coverage
```

Broker tests (category `Broker`) need the Azure Service Bus emulator (Docker, Microsoft EULA): run `./scripts/test-broker.ps1 -AcceptMicrosoftEula` or set `VAIRAS_TEST_SERVICEBUS_CONNECTION`; exclude them with `--filter "TestCategory!=Broker"`.

**Coverage report** (snapshot of 2026-12-25, 88.17 % of lines): [docs/coverage/README.md](docs/coverage/README.md) (summary, per-assembly table, least covered files); machine-readable `docs/coverage/coverage-summary.json` and `docs/coverage/index.html` (per-file table). The raw cobertura XML of a local run is written to `TestResults/`.