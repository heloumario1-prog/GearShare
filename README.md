# GearShare — Equipment rental and operations

Advanced Programming project by **Maher** (Client application) and **Mario** (Admin & Reporting application).

GearShare is two independent ASP.NET Core MVC applications, each with its own EF Core SQL Server database, plus a shared contracts library. RabbitMQ is the only channel between them. Durable Inbox/Outbox tables and dead-letter queues support recovery, and SignalR pushes live updates from each server to its own browsers.

| App | URL (Docker) | Users |
| --- | --- | --- |
| Client | http://localhost:5080 | Customers |
| Admin & Reporting | http://localhost:5081 | Admin, Manager, Staff |
| RabbitMQ Management | http://localhost:15673 | Queue monitoring |

## Features

**Client:** equipment catalogue with search and categories, rental basket, inquiries, live offers, booking confirmation, dummy payment gateway, cancellation and withdrawal requests, rental tracking, notification inbox, and an AI Gear Guide (Google Gemini, optional).

**Admin:** equipment, category and maintenance management (deactivation keeps history), reservation review and approval, pickups and returns with stock tracking, staff accounts, a live dashboard and notification inbox, and operations reports with Chart.js charts and Excel export. Managers can use staff operations and reports; Admin-only changes stay Admin-only.

## Quick start (for reviewers)

### 1. Prerequisites

- **Windows** with **Docker Desktop** running Linux containers (Docker Compose v2).
- **.NET 10 SDK**.
- **dotnet-ef 10.x**, used once to create the databases:
  ```powershell
  dotnet tool install --global dotnet-ef --version "10.*"
  ```
- The setup scripts are PowerShell. On macOS or Linux, install PowerShell (`pwsh`) to run them.

### 2. Configure `.env`

From the repository root:

```powershell
Copy-Item .env.example .env
```

Open `.env` and replace every `ReplaceWith...` value with your own password. The setup script refuses the example values.

- Use **strong passwords**: at least 8 characters with upper case, lower case, a digit and a symbol (SQL Server refuses to start otherwise). Do not use `;`.
- `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` become the **Admin login**.
- `GEMINI_API_KEY` is optional. Leave it blank to run everything except the AI Gear Guide.

### 3. Create the databases and start the apps

```powershell
./scripts/Initialize-DockerDatabases.ps1   # starts SQL Server + RabbitMQ and applies EF Core migrations
docker compose up -d --build               # builds and starts the Client and Admin apps
docker compose ps                          # wait until every service shows "healthy"
```

The first build downloads images and packages and takes several minutes.

### 4. Sign in

| App | How to sign in |
| --- | --- |
| Admin (http://localhost:5081) | The `SEED_ADMIN_EMAIL` and `SEED_ADMIN_PASSWORD` from your `.env` |
| Client (http://localhost:5080) | Register a new customer account |
| Manager / Staff | Create them in the Admin app under **Staff** |

Use a private window (or a second browser) for the Client so both apps can be signed in at once.

### 5. Try the main flow

1. **Admin:** create a category and an active equipment item.
2. **Client:** the item appears in the catalogue (synchronised through RabbitMQ). Add it to the basket and submit an inquiry with future dates.
3. **Client:** accept the offer that appears automatically.
4. **Admin:** approve the reservation with a pickup time.
5. **Client:** pay with the dummy payment gateway.
6. **Admin:** record the pickup and then the return. The Client updates live.
7. **Admin:** open **Reports** for charts and Excel export.

[docs/DEMO_SCRIPT.md](docs/DEMO_SCRIPT.md) walks through every requirement, including the RabbitMQ outage test.

### Stopping

```powershell
docker compose down      # stops everything and keeps the data
```

Do not use `docker compose down -v` unless you want to delete the databases.

## Tests

The tests run without Docker, but the SQL-backed tests need a SQL Server. With the Docker environment running, point them at it (replace `<password>` with your `SQL_SA_PASSWORD`):

```powershell
$env:GEARSHARE_TEST_SQL = "Server=127.0.0.1,14333;User Id=sa;Password=<password>;Encrypt=True;TrustServerCertificate=True"
$env:GEARSHARE_TEST_SQLSERVER_CONNECTION = $env:GEARSHARE_TEST_SQL
dotnet test GearShare.slnx
```

The tests create and delete their own temporary databases and never touch `GearShareClient` or `GearShareAdmin`.

Optional browser tests (Playwright): `cd e2e; npm install; npx playwright install chromium; npm test`.

## Documentation

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): architecture diagram, the 17 message types (direction, routing key, exchange and queue) and the demonstration scenario.
- [GearShare.Contracts/README.md](GearShare.Contracts/README.md): message contract details.
- [docs/DOCKER_SETUP.md](docs/DOCKER_SETUP.md): full Docker guide, everyday commands and troubleshooting.
- [docs/DEMO_SCRIPT.md](docs/DEMO_SCRIPT.md): step-by-step demonstration.

Running outside Docker (Visual Studio) is possible but not the supported path for review: it needs your own SQL Server connection strings and RabbitMQ credentials, and `scripts/Install-BrowserAssets.ps1` (Node/npm) to download SignalR and Chart.js first.
