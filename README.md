# GearShare — Equipment rental and operations
Two independent ASP.NET Core MVC applications, separate EF Core SQL Server databases, and shared contracts. RabbitMQ is the only inter-application transport. Durable inbox/outbox and dead-letter queues support recovery. SignalR connects each server to its own browsers.
## Features
Customer catalogue, rental basket, inquiries, offers, booking, dummy payments, cancellations, withdrawals, rental history, AI recommendations and notification inbox. Admin equipment, categories, maintenance, reservations, pickups, returns, staff accounts, notifications and operations reports with XLSX export. Manager can access staff operations and reports; existing Admin-only mutations remain Admin-only.
## Run
See docs/DOCKER_SETUP.md. From repository root: dotnet build GearShare.slnx; run scripts/Initialize-DockerDatabases.ps1; docker compose up -d --build. For non-Docker browser assets run scripts/Install-BrowserAssets.ps1 first (Node/npm required). Docker builds fetch pinned SignalR once; running containers do not need CDN access.
## Architecture
Client browser <-> Client MVC/SignalR <-> Client SQL Server. Admin browser <-> Admin MVC/SignalR <-> Admin SQL Server. Client and Admin exchange messages through RabbitMQ, never each other's database or HTTP endpoints.
## Validation
Run dotnet test GearShare.slnx. Verify report totals, XLSX opening, Manager authorization, live updates, migrations and offline queue recovery before merging. See docs/final-validation.md. Screenshots must be captured from the actual running applications.
