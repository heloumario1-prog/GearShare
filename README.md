# GearShare — Equipment rental and operations

Two independent ASP.NET Core MVC applications with separate EF Core SQL Server databases and a shared contracts library. RabbitMQ is the only channel between them. Durable Inbox/Outbox tables and dead-letter queues support recovery, and SignalR connects each server to its own browsers.

| App | URL (Docker) | Users |
| --- | --- | --- |
| Client | http://localhost:5080 | Customers (role `Customer`) |
| Admin & Reporting | http://localhost:5081 | Admin, Manager, Staff |
| RabbitMQ Management | http://localhost:15673 | Monitoring queues |

## Features

**Client:** equipment catalogue with search and categories, rental basket, inquiries, live offers, booking confirmation, dummy payment gateway, cancellation and withdrawal requests, rental tracking, notification inbox, and an AI Gear Guide (Google Gemini).

**Admin:** equipment, category and maintenance management (deactivation keeps history), reservation review and approval, pickups and returns with stock tracking, staff accounts, a live dashboard and notification inbox, and operations reports with Chart.js charts and Excel export. Manager can use staff operations and reports; Admin-only changes stay Admin-only.

## Run

See [docs/DOCKER_SETUP.md](docs/DOCKER_SETUP.md). In short, from the repository root:

```powershell
Copy-Item .env.example .env        # fill in private passwords and the seed Admin account
./scripts/Initialize-DockerDatabases.ps1
docker compose up -d --build
```

Docker builds fetch the pinned SignalR and Chart.js files once; running containers need no CDN access. For non-Docker runs, use `scripts/Install-BrowserAssets.ps1` first (Node/npm required).

## Architecture and messages

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the architecture diagram, the message catalogue (17 message types with direction, routing key, exchange and queue), and the demonstration scenario. Contract details are in [GearShare.Contracts/README.md](GearShare.Contracts/README.md).

## Tests

```powershell
dotnet test GearShare.slnx           # unit, SQL-backed and HTTP tests
cd e2e; npm install; npx playwright install chromium; npm test   # browser tests on the running stack
```

## Audit

The final audit (requirements traceability matrix, functional and browser test results, security review, UI/UX changes, screenshots and final report) is in [audit/](audit/).
