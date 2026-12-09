# MDMS — Meter Data Management System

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
  - **End-User:** Restricted server-side to their own profile, meters, bills (including bill PDF download), notifications (All/Unread, Mark as Read, Mark All as Read), and notification preferences. Payment processing is deferred beyond Phase 2.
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
- `Smtp:Host`, `Smtp:Port`, `Smtp:Sender`, `Smtp:EnableSsl`, `Smtp:Username`, `Smtp:Password`. For API running directly on Windows with the local `smtp4dev` container, set `Host=localhost`, `Port=2525`, `EnableSsl=false`, and `Sender=noreply@mdms.local`. View captured local mail at `http://localhost:3001`. The Compose API uses `host.docker.internal:2525` by default. SMTP is required; if it is not configured or unavailable, password-reset requests report delivery failure instead of pretending an email was sent. Configure a real SMTP provider in `.env` for messages to reach external inboxes. Reset links expire after 30 minutes.

Example for running the API directly on Windows:
```powershell
dotnet user-secrets --project Backend/MDMS.API set "Smtp:Host" "localhost"
dotnet user-secrets --project Backend/MDMS.API set "Smtp:Port" "2525"
dotnet user-secrets --project Backend/MDMS.API set "Smtp:Sender" "noreply@mdms.local"
dotnet user-secrets --project Backend/MDMS.API set "Smtp:EnableSsl" "false"
```

For Gmail or another real provider, use its SMTP hostname, TLS settings, sender address, and an app-specific password in user-secrets or `.env`; never commit provider credentials.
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


## Phase 3: Billing, Payments, Alerts and Meter Commands

- End Users can generate bills for their own meters and a `YYYY-MM` period. The Backend calculates closing minus opening reading, applies `Billing:RatePerKwh` (default 5 per kWh), stores the bill and daily breakdown, and enforces one bill per meter and period.
- Bill details offer UPI, Card and Net Banking payment simulation. Each attempt is persisted with a mock reference, amount, method, result and timestamp. Success marks the bill Paid; failure keeps it Unpaid. The mock has a configurable `Payments:MockFailureRate` (default 0.15) and does not call a provider or collect card details.
- Bill generation creates a high-consumption alert when period use exceeds `Alerts:HighConsumptionThresholdKwh` (default 200 kWh). End Users see their own alerts; Zone Admins see alerts for their assigned zone; Enterprise Admins can see cross-zone alerts.
- Enterprise and Zone Admins can submit `Ping Meter` or `Request Latest Reading` for active meters. The API persists a request and a command per meter, RabbitMQ transports each command, and `MDMS.Worker` stores the simulated outcome. The request screen refreshes while processing and supports retrying pending messages after a broker outage.

## Docker Compose

Docker Compose starts all five services: MDMS.Web, MDMS.API, MDMS.Worker, PostgreSQL and RabbitMQ. They share a Compose network. PostgreSQL data lives in the named `mdms-postgres-data` volume. The API applies migrations and seeds the development dataset when it starts.

From the repository root:

```powershell
Copy-Item .env.example .env
# Edit .env and replace the local passwords and JWT signing key.
docker compose up --build
```

For a local demonstration, Compose also has development-only defaults, so `docker compose up --build` works without `.env`. The Web UI is at `http://localhost:5095`, API Swagger is at `http://localhost:5084/swagger`, local captured emails are at `http://localhost:3001`, RabbitMQ AMQP is published on port `5673`, and RabbitMQ management is at `http://localhost:15673`. These host ports avoid the common default RabbitMQ ports; internal containers still communicate over port `5672`. RabbitMQ management uses `RABBITMQ_USER` and `RABBITMQ_PASSWORD` from `.env`.

Stop services with `docker compose down`. This preserves the database volume. `docker compose down -v` also removes the local database.

Configuration variables include `MDMS_JWT_KEY`, `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `RABBITMQ_USER`, `RABBITMQ_PASSWORD`, `BILLING_RATE_PER_KWH`, and `HIGH_CONSUMPTION_THRESHOLD_KWH`. Local runs can set the equivalent `Billing:RatePerKwh`, `Alerts:HighConsumptionThresholdKwh`, and `RabbitMq:*` values through user secrets or environment variables. Compose supplies configuration through the container environment and excludes local appsettings files from the images.
