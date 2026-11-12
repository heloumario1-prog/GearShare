# GearShare — Equipment Rental & Management Platform

GearShare lets customers rent cameras, projectors, camping gear, and other equipment for a specific period instead of purchasing them. Customers explore available items, reserve equipment, and manage rentals, while staff handle inventory, reservations, pickups, returns, and equipment condition.

Advanced Programming university project by Mario Helou and Maher.

## Project status

Planning and repository setup. The features and structure below describe the intended implementation.

## Planned scope

One equipment rental business with cameras, projectors, and camping equipment.

### Customer application

- Customer registration, login, and profile management.
- Equipment catalogue with categories, details, prices, and rental dates.
- Reservation requests and approval tracking.
- Dummy payment gateway and rental history.
- Live rental notifications.
- AI recommendations from the available catalogue based on activity and needs.

### Admin application

- Staff login and role-based access.
- Equipment, stock, pricing, and maintenance management.
- Reservation approval or rejection, with availability checks to prevent overbooking.
- Pickup and return recording, equipment inspections, and damage reports.
- Rental, utilization, and revenue reports.

## Architecture

- Two independent C# ASP.NET Core MVC applications.
- A separate Entity Framework Core database for each application.
- RabbitMQ for all communication between applications; no shared database or direct app-to-app calls.
- A shared .NET class library for message contracts.
- SignalR for live UI updates.
- Reliable messaging with acknowledgements, retries, dead-letter handling, and duplicate protection.

## Intended solution structure

- `src/GearShare.Client/` — customer application.
- `src/GearShare.Admin/` — staff and reporting application.
- `src/GearShare.Contracts/` — shared message contracts.
- `docs/` — architecture, message catalogue, setup instructions, and demo notes.

Projects will be created together inside one Visual Studio solution.

## Collaboration

- `main`: stable, integrated work.
- `develop`: integration branch for ongoing development.
- Create short-lived feature branches from `develop`, such as `feature/mario-equipment-catalogue` or `feature/maher-reservations`.
- Open pull requests into `develop` and have the other teammate review them.
- Agree on shared message contracts before implementing publishers and consumers.
- Keep credentials and API keys out of Git; use .NET User Secrets or environment variables.

## Setup

Application setup commands will be added when the Visual Studio solution and infrastructure are created.
