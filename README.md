# MDMS — Meter Data Management System (Phase 1)

**MDMS (Meter Data Management System)** is a full-stack web application built for an electricity provider to manage smart meter assets, consumer accounts, consumption readings, monthly bills, and zone alerts across three operational roles: **End-User**, **Zone Admin**, and **Enterprise Admin**.

> **Phase 1 Scope:** Navigable, read-only prototype backed by PostgreSQL and ASP.NET Core Web API (`GET` endpoints only). Real authentication, role-based access enforcement, and database write operations (`POST`/`PUT`/`PATCH`/`DELETE`) are deferred to Phase 2.

---

## 1. Architecture & Repository Structure

The solution separates the **ASP.NET Core MVC Frontend** from the **ASP.NET Core Web API Backend**, which follows Clean Architecture principles. The Frontend never connects directly to PostgreSQL or references `MDMS.Infrastructure`—all business data is retrieved via typed `HttpClient` services calling Backend `GET` endpoints.

```text
MDMS/
├── MDMS.sln
├── .gitignore
├── README.md
├── db.json                          # Source seed dataset for local development
├── Frontend/
│   └── MDMS.Web/                    # ASP.NET Core MVC + Razor Views + Bootstrap 5 + Chart.js
│       ├── Controllers/             # MVC page controllers & dev role switcher
│       ├── DTOs/                    # API response contracts
│       ├── Services/ApiClient/      # Typed HttpClient wrappers for MDMS.API
│       ├── ViewModels/              # UI-specific ViewModels
│       ├── Views/                   # Role views (EndUser, Zone, Enterprise, Account, Shared)
│       └── wwwroot/                 # Static CSS, JS, and Bootstrap assets
├── Backend/
│   ├── MDMS.Domain/                 # Core entities, enums, and domain rules (zero external dependencies)
│   ├── MDMS.Application/            # Read use cases, DTOs, and service interfaces
│   ├── MDMS.Infrastructure/         # EF Core ApplicationDbContext, Npgsql config, migrations, and DbSeeder
│   └── MDMS.API/                    # Thin GET-only REST controllers, Swagger, and DI composition
└── Tests/
    └── MDMS.Tests/                  # xUnit test project
```

---

## 2. Prerequisites

Ensure the following tools are installed on your machine before starting:

* **.NET SDK 10.0** (Verify with `dotnet --version`)
* **PostgreSQL 15+** running locally on default port `5432`
* **pgAdmin** (optional, for inspecting `mdms_db` tables and seed rows)
* **EF Core CLI Tool (`dotnet-ef`)**:
  ```powershell
  dotnet tool install --global dotnet-ef
  # Or update if already installed:
  dotnet tool update --global dotnet-ef
  ```
* **Git** (Verify with `git --version`)

---

## 3. Database & Local Configuration

### Step 1: Create the PostgreSQL Database
Open `pgAdmin` (or `psql`) and connect to your local PostgreSQL instance. Create an empty database named `mdms_db` (or `METER_management_dotnet_db` to match your connection string).

### Step 2: Configure Backend Connection String
Create or update `Backend/MDMS.API/appsettings.Development.json` with your local PostgreSQL credentials (this file is ignored by Git—never commit real passwords):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=mdms_db;Username=postgres;Password=YOUR_LOCAL_PASSWORD"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  }
}
```

### Step 3: Configure Frontend API Base URL
Create or update `Frontend/MDMS.Web/appsettings.Development.json` so `MDMS.Web` points to the Backend API's local URL:

```json
{
  "ApiSettings": {
    "BaseUrl": "https://localhost:7001/"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  }
}
```

*(Verify the port matches the `https://localhost:<port>` address printed when `MDMS.API` starts.)*

---

## 4. Restore, Build, Migrate & Seed

Run all commands below from the repository root (`MDMS/`):

### 1. Restore NuGet Packages & Build Solution
```powershell
dotnet restore
dotnet build MDMS.sln
```

### 2. Apply EF Core Migrations to PostgreSQL
```powershell
dotnet ef database update --project Backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project Backend/MDMS.API/MDMS.API.csproj
```

*(If creating a new migration after entity changes:)*
```powershell
dotnet ef migrations add <MigrationName> --project Backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project Backend/MDMS.API/MDMS.API.csproj
```

### 3. Seed Development Data
Place `db.json` at the repository root. When `MDMS.API` starts in Development mode, `DbSeeder.SeedAsync` automatically populates empty tables with repeatable seed data (4+ zones, 1 admin per zone, 48+ customers, meters, 12 months of bills per customer, daily/hourly readings, 20+ alerts, 15+ notifications, and 30+ audit logs).

---

## 5. Running Both Applications

The Backend API and MVC Frontend run as two independent processes. Open two terminals at the repository root:

### Terminal 1 — Start the Backend API
```powershell
dotnet run --project Backend/MDMS.API
```
* **API Base URL:** Check terminal output (e.g., `https://localhost:7001` or `http://localhost:5000`)
* **Swagger UI:** `<API_BASE_URL>/swagger` (e.g., `https://localhost:7001/swagger`)

### Terminal 2 — Start the MVC Frontend
```powershell
dotnet run --project Frontend/MDMS.Web
```
* **Frontend URL:** Check terminal output (e.g., `https://localhost:7002` or `http://localhost:5001`)

---

## 6. Navigating Role Previews & Phase 1 Boundaries

* **Temporary Role Switcher:** Use the Role dropdown in the top header to switch between **End-User**, **Zone Admin**, and **Enterprise Admin** areas.
* **Read-Only Behavior:** All tables, cards, and Chart.js visualizations load live PostgreSQL data via Backend `GET` endpoints. Forms validate user input locally, and write actions (`Create`/`Edit`/`Delete`/`Pay`) are disabled or show Phase 2 preview confirmations without modifying database records.
* **Error Handling Verification:** Stopping Terminal 1 (`MDMS.API`) while browsing `MDMS.Web` displays a controlled error alert with a retry option rather than an unhandled stack trace.

---

### Quick Tip Before Pushing to GitHub
Run `git status` after creating `.gitignore` to verify that `bin/`, `obj/`, and `appsettings.Development.json` are not staged or tracked.