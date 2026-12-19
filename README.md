# Four Fifty ml

A blood donor network for Ward No. 48, Tongi Purba, Gazipur City Corporation, Bangladesh.

Anyone can post a blood request. Compatible, eligible donors nearby are alerted, and the requester can follow progress live. The name comes from the standard 450 ml donation bag.

> **Private project. All rights reserved.** This repository and its code are not open source. No licence to use, copy, modify or distribute is granted. See [Licence](#licence).

---

## Features

**Public**
- Home page with a blood-flow animation, an interactive ward map, live requests, recent activity and live stock by blood group
- Post a blood request without an account, with a live match preview
- Request tracking page (`/r/CODE`) with real-time updates
- Find donors (phone numbers are masked)
- Donation rules and eligibility information

**Donors**
- Register and sign in with an 11-digit Bangladeshi mobile number
- "My alerts" page: accept or decline a request, see who else is needed
- Eligibility and rest-period tracking, pause alerts, donation history

**Admin**
- Dashboard, requests, donors, donations and settings
- Automatic escalation: if no donor accepts in time, more donors are alerted

**Rules**
- Compatibility follows standard ABO/Rh rules
- Donors are alerted nearest first, and only if they are eligible (minimum gap between donations, age and weight limits, all configurable)
- A donor's phone number is shared with the requester only after the donor accepts

## Tech stack

| Area | Technology |
|---|---|
| Framework | ASP.NET Core 8 MVC (with an Admin area) |
| Data | Entity Framework Core, SQL Server Express (SQLite also supported) |
| Auth | ASP.NET Core Identity (roles: Admin, Donor) |
| Real time | SignalR (`/hubs/notifications`) |
| UI | Razor views, Bootstrap 5, vanilla JavaScript and SVG |
| SMS | Pluggable gateway (log-only by default) |

## Project structure

```
FourFiftyMl/
├─ Areas/Admin/        Admin controllers and views
├─ Controllers/        Public and donor controllers
├─ Data/               DbContext and seeder
├─ Hubs/               SignalR hub
├─ Models/             Entities
├─ Services/           Matching, request workflow, SMS, escalation
├─ ViewModels/
├─ Views/              Razor views and partials
└─ wwwroot/            CSS, JS and images
```

## Getting started

**Requirements:** .NET 8 SDK and SQL Server Express (or LocalDB). Visual Studio 2022 is optional.

1. Clone the repository (access required).
2. Create your local settings. Do not edit the committed `appsettings.json` with real values.
   ```
   cd FourFiftyMl
   dotnet user-secrets init
   dotnet user-secrets set "ConnectionStrings:SqlServer" "<your connection string>"
   dotnet user-secrets set "Seed:AdminPassword" "<a strong password>"
   ```
3. Create the database.
   ```
   dotnet ef database update
   ```
4. Run it.
   ```
   dotnet run
   ```
5. Open `https://localhost:7450`.

The first start creates the Admin and Donor roles and the admin account. Sample data loads only when `Seed:DemoData` is `true`.

## Configuration

Settings live in `appsettings.json`. Keep real values out of the repository and use user secrets locally and environment variables on the server.

| Key | Purpose |
|---|---|
| `DatabaseProvider` | `SqlServer` or `Sqlite` |
| `ConnectionStrings:*` | Database connection |
| `Seed:AdminPhone`, `Seed:AdminPassword` | First admin account |
| `Seed:DemoData` | Load sample data (set `false` in production) |
| `DonationRules:*` | Minimum gap, age and weight limits |
| `Alerting:*` | Alert batch sizes, escalation timing, public base URL |
| `Sms:*` | Gateway URL template, API key, sender ID |

Environment variables use a double underscore, for example `Sms__ApiKey`.

## Security and privacy

This project handles personal data (names, phone numbers, blood groups, locations), so:

- The repository is **private**. Access is granted by the owner only.
- **No real personal data is committed.** Databases (`*.db`), user secrets, `.env` files and local settings are ignored by Git.
- **No secrets in code.** Connection strings, SMS keys and admin passwords come from user secrets or environment variables.
- Donor phone numbers are masked publicly and shared only after the donor accepts a request.
- Change the seeded admin password at first sign-in, and set `Seed:DemoData` to `false` before going live.
- Only the minimum personal data needed to match donors is collected.

If you find a security problem, contact the owner directly. Please do not open a public issue.

## Deployment

The site is hosted on an ASP.NET host with SQL Server. Publish the app, set production values as environment variables, and apply migrations before first run.

## Licence

Copyright (c) 2026. All rights reserved.

This software is proprietary. You may not use, copy, modify, merge, publish, distribute, sublicense or sell any part of it without prior written permission from the owner.
