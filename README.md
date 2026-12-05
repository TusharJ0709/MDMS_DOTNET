# MDMS — Meter Data Management System (Phase 2)

**MDMS (Meter Data Management System)** is a full-stack, role- and zone-secured smart meter management platform built with **ASP.NET Core MVC (Razor Views)** on the Frontend and **ASP.NET Core Web API + EF Core + PostgreSQL + ASP.NET Core Identity + JWT** on the Backend.

---

## 1. Architecture & Repository Structure

The Frontend (`MDMS.Web`) remains strictly separated from PostgreSQL and communicates with `MDMS.API` exclusively via typed `HttpClient` services (`MdmsApiClient`, `ZonesApiClient`) with `BearerTokenHandler` attaching the authenticated user's JWT Bearer token.

```text
meter_dotnet/
├── meter_dotnet.slnx
├── db.json                          # Initial development seed dataset
├── Frontend/
│   └── MDMS.Web/                    # ASP.NET Core MVC + Razor Views + Bootstrap 5 + Chart.js + Leaflet
├── Backend/
│   ├── MDMS.Domain/                 # Core entities & concurrency tokens
│   ├── MDMS.Application/            # DTOs & service interfaces (Read, Command, CSV, Reports)
│   ├── MDMS.Infrastructure/         # EF Core, PostgreSQL, Identity, JWT, SMTP, CSV, PDF, Repositories
│   └── MDMS.API/                    # Authenticated & policy-protected REST API controllers
└── Tests/
    └── MDMS.Tests/                  # xUnit unit & workflow tests
```

---

## 2. Phase 2 Capabilities Implemented

- **Authentication & Security:** ASP.NET Core Identity (`ApplicationUser` + roles `EnterpriseAdmin`, `ZoneAdmin`, `EndUser`), JWT Bearer authentication (`sub`, `identity_id`, `domain_user_id`, `role`, `zone_id`, `jti`), immediate rejection of deactivated accounts on token validation, Forgot Password & single-use Reset Password email links, Change Password, and Account Setup email links.
- **Role & Resource/Zone Isolation:**
  - **Enterprise Admin:** Manages zones (with latitude/longitude coordinates), assigns Zone Admins, manages administrator accounts/roles (no "Add Customer" action on Enterprise), views cross-zone meters/alerts/reports/audit logs, and configures enterprise defaults.
  - **Zone Admin:** Restricted server-side to their assigned zone; creates/edits/deactivates customers and smart meters in their zone, manages zone alerts & thresholds, imports/exports CSV, and runs zone reports.
  - **End-User:** Restricted server-side to their own profile, meters, bills (including Bill PDF download & payment), notifications (All/Unread, Mark as Read, Mark All as Read), and notification preferences.
- **Server-Side Tables:** Pagination (`page`, `pageSize`, `totalCount`), allow-listed server-side sorting (`sortBy`, `sortDir`), and query-string search/filtering across Zones, Meters, Customers/Users, Bills, Alerts, and Audit Logs.
- **CSV Import, Export & Bulk Deactivation:** Upload + row-level validation preview + downloadable error report CSV + transactional commit (all-or-nothing by default, with optional valid-rows-only import), formula-injection-safe CSV exports (`=`, `+`, `-`, `@`, `\t`, `\r` neutralized), and bulk deactivation with per-record outcomes.
- **Reports, PDF & Enterprise Map:** API-derived `day` (24h), `week` (7d), `month` (W1–W5), and `year` (12m) consumption aggregations, CSV & PDF exports, Bill PDF generation from stored bill & daily breakdown records, and an interactive Enterprise Zone Map (Google Maps when `Maps:GoogleApiKey` is configured, with Leaflet/OpenStreetMap fallback).

---

## 3. Local Configuration & Secrets

Never commit real database passwords, JWT signing keys, or SMTP credentials. Configure them using `dotnet user-secrets` or environment variables:

### Backend (`Backend/MDMS.API`)
```powershell
dotnet user-secrets --project Backend/MDMS.API set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=mdms_db;Username=postgres;Password=YOUR_PASSWORD"
dotnet user-secrets --project Backend/MDMS.API set "Jwt:Key" "REPLACE_WITH_A_STRONG_KEY_AT_LEAST_32_CHARS"
dotnet user-secrets --project Backend/MDMS.API set "Jwt:Issuer" "MDMS.API"
dotnet user-secrets --project Backend/MDMS.API set "Jwt:Audience" "MDMS.Web"
dotnet user-secrets --project Backend/MDMS.API set "Jwt:ExpiryMinutes" "60"
dotnet user-secrets --project Backend/MDMS.API set "Frontend:BaseUrl" "http://localhost:5095"
```

Optional SMTP & Maps settings:
- `Smtp:Host`, `Smtp:Port`, `Smtp:Sender`, `Smtp:EnableSsl`, `Smtp:Username`, `Smtp:Password` (for local `smtp4dev` Docker container: `Host=localhost`, `Port=2525`, `EnableSsl=false`, `Sender=noreply@mdms.local`, Web UI at `http://localhost:3001`; if `Smtp:Host` is omitted, emails are safely simulated without logging tokens/secrets).
- `Maps:GoogleApiKey` in `Frontend/MDMS.Web` (if omitted, the Enterprise map uses Leaflet/OpenStreetMap automatically).

### Frontend (`Frontend/MDMS.Web`)
Ensure `ApiSettings:BaseUrl` points to the running `MDMS.API` URL (e.g. `http://localhost:5084/` or `https://localhost:7146/`).

---

## 4. Migrations, Seed Accounts & Running

### Apply EF Core Migrations
```powershell
dotnet ef database update --project Backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project Backend/MDMS.API/MDMS.API.csproj
```

*(In Development mode, `MDMS.API` also runs `MigrateAsync()`, `DbSeeder.SeedAsync()`, and `IdentityDataSeeder.SeedAsync()` automatically on startup.)*

### Development Seed Accounts (Password: `Pass@1234`)
- **Enterprise Admin:** `enterprise@mdms.local`
- **Zone Admin:** `zoneadmin@mdms.local`
- **End-User:** `customer@mdms.local`

### Run Backend & Frontend
Terminal 1:
```powershell
dotnet run --project Backend/MDMS.API
```
Terminal 2:
```powershell
dotnet run --project Frontend/MDMS.Web
```

### Run Tests
```powershell
dotnet test Tests/MDMS.Tests/MDMS.Tests.csproj
```

---

## 5. Known Phase 2 Boundaries
- Tariff calculation, automatic bill generation, live meter telemetry ingestion, automated threshold alert generation, RabbitMQ/Worker Services, and SignalR live dashboards belong to Phase 3.
- SMS notifications remain simulated in Phase 2 when no SMS provider is configured.
