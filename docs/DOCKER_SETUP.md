# GearShare — Docker development setup

This guide documents the local Docker Compose deployment of GearShare's independent ASP.NET Core 10 Client and Admin applications, SQL Server, and RabbitMQ. It describes a **local development/demo environment**, not a production deployment.

## Containers and ports

| Component | Windows host address | Container address |
| --- | --- | --- |
| Client web app | http://localhost:5080 | `client:8080` |
| Admin web app | http://localhost:5081 | `admin:8080` |
| SQL Server | `127.0.0.1,14333` | `sqlserver,1433` |
| RabbitMQ AMQP | `127.0.0.1:5673` | `rabbitmq:5672` |
| RabbitMQ management | http://localhost:15673 | `rabbitmq:15672` |

GearShare Client and Admin have **different SQL Server databases** (`GearShareClient` and `GearShareAdmin`) in the Docker SQL Server instance. They exchange messages via RabbitMQ, not database joins.

## Requirements

- Windows with Docker Desktop running **Linux containers**.
- Docker Compose v2.
- .NET 10 SDK and `dotnet-ef` 10.x **only for initial/updated migrations performed from the host**.
- Root-level `compose.yaml` and `.dockerignore`, plus `GearShare.Client/Dockerfile` and `GearShare.Admin/Dockerfile` (already created in the Dockerization working tree).

## First-time setup

From the GearShare solution root:

```powershell
Copy-Item .env.example .env
```

Edit `.env`. Replace SQL, RabbitMQ, and Admin account example passwords with **different strong private passwords**. Set `SEED_ADMIN_EMAIL` to your intended local Admin account address. `GEMINI_API_KEY` can remain blank if AI is not being tested; if set, use a working key and model. Do not send or commit `.env`.

Verify `.env` is ignored by Git:

```powershell
git check-ignore -v .env
```

If it is not ignored, add `/.env` to the root `.gitignore` before staging anything.

Start the infrastructure and apply *existing EF Core migrations* to the new Docker databases:

```powershell
docker compose config --quiet
.\scripts\Initialize-DockerDatabases.ps1
```

The script waits for healthy SQL Server/RabbitMQ containers, then runs EF Core migrations using the SQL password supplied through a temporary process environment variable. It creates/upgrades both databases without accessing the Windows SQL Server on the default port. **Run this before starting the applications on a new SQL volume**: Admin seeds Identity roles/users during application startup, so tables must already exist.

Build and start both applications:

```powershell
docker compose up -d --build client admin
docker compose ps
```

Login: Client accounts can be registered in the new Client database. Admin starts with the account identified by `SEED_ADMIN_EMAIL` and `SEED_ADMIN_PASSWORD` when that Admin account does not already exist. Changing the seed password afterward does **not** automatically rotate an existing account's password.

## ASP.NET Core Data Protection key volumes

`client_keys` and `admin_keys` are separate named Docker volumes that persist Data Protection keys through restarts, container recreation, and image rebuilds. Each app uses a stable Data Protection application name and its own authentication, antiforgery, and other Identity cookie names. This allows both apps to run in one browser session on different localhost ports.

Fresh named volumes inherit the key directory prepared in each image for the non-root `app` user with mode `0700`. If a volume created by an older image is still root-owned, Docker preserves its existing ownership. Repair it once while keeping its keys:

```powershell
docker compose stop client admin

docker compose run --rm --no-deps --user root --entrypoint /bin/sh client -c "chown -R app:app /home/app/.aspnet/DataProtection-Keys && chmod 700 /home/app/.aspnet/DataProtection-Keys"

docker compose run --rm --no-deps --user root --entrypoint /bin/sh admin -c "chown -R app:app /home/app/.aspnet/DataProtection-Keys && chmod 700 /home/app/.aspnet/DataProtection-Keys"

docker compose up -d --no-build client admin
```

When upgrading from a version without explicit application names, reload any open login or registration form and sign in to each app again. Previously issued confirmation and reset links may need to be requested again. If you still see an HTTP 400 after reloading, clear site cookies for `localhost` in the browser and reload the form. Clearing cookies signs out both apps. Keep the key volumes.

## Everyday commands

```powershell
# Start the environment (using existing images)
docker compose up -d

# Rebuild application images after source changes
docker compose up -d --build client admin

# Check service state
docker compose ps

# View application logs
docker compose logs --tail=70 client admin

# Stop and remove containers/networks, retaining all named volumes
docker compose down
```

**Never use `docker compose down -v` unless you intentionally want to delete the persisted SQL Server databases, RabbitMQ data, and Data Protection keys.**

When you change EF Core migrations, run `./scripts/Initialize-DockerDatabases.ps1` again before starting application containers using the updated models.

## Visual Studio and RabbitMQ

Windows-hosted Visual Studio instances can reach the Compose RabbitMQ at `localhost:5673`, while Docker-hosted apps reach `rabbitmq:5672`. The management UI is HTTP on port `15673`; it is **not** the AMQP port.

Avoid running the Windows-hosted and Docker-hosted GearShare app pairs simultaneously against the same broker. They share queue names but have different databases, so competing consumers could process events for the wrong app instance.

## End-to-end smoke test

1. Create a category and an active equipment item in Docker Admin.
2. Confirm it appears in Docker Client after RabbitMQ catalog synchronization.
3. Register/login to Client, add equipment to the rental basket, and submit an inquiry with future dates.
4. Confirm the automatically prepared offer appears; accept it.
5. Approve the incoming booking in Admin with an eligible pickup schedule.
6. Perform the dummy payment in Client; verify the confirmed booking state.
7. Complete eligible pickup and return actions in Admin; verify Client state updates.
8. If Gemini is configured, request AI recommendations and check that results refer to actual catalog items.

These smoke tests have been manually passed by the original developer in the local Docker environment. They must be rerun on a new machine or after impactful changes.

## Troubleshooting

- Containers not starting: `docker compose ps`, then `docker compose logs --tail=120 SERVICE`.
- SQL Server shows unhealthy: inspect its logs, Docker Desktop memory, and whether 14333 is already used.
- Login form fails with a key-ring or permission exception: check `client_keys`/`admin_keys` volume ownership and old browser cookies.
- RabbitMQ connection fails from Visual Studio: check `Test-NetConnection localhost -Port 5673` and the correct username/password.
- Gemini recommendations unavailable: verify `GEMINI_API_KEY`, model access, and that Client was recreated after updating `.env` (`docker compose up -d --no-build --force-recreate client`).
- Container requests to HTTP sometimes log an HTTPS-redirection warning in local development when no HTTPS listener is configured; production deployments should terminate HTTPS at a properly configured reverse proxy.
- Very verbose EF Core SQL logs: adjust the apps' normal logging configuration for development; SQL command logging does not by itself indicate a failure.

## Security and deployment scope

This configuration is only for trusted local development. Services are bound to loopback on the host, but environment variables and Compose metadata may expose credentials to users with Docker host access. Do not commit `.env`, and do not publish the `.env` file or `docker compose config` output. Production would require a secure secret manager, HTTPS ingress, least-privilege database credentials, backups, and an approved migration deployment process instead of using the SQL Server `sa` account for both apps.
