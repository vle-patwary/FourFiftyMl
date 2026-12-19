# Four Fifty ml — Ward 48 blood donor network

ASP.NET Core MVC (.NET 8) · EF Core (SQLite by default, SQL Server optional) · ASP.NET Identity · SignalR · Bootstrap 5

## Run it

1. Install the .NET 8 SDK.
2. From this folder:
   ```
   cd FourFiftyMl
   dotnet run
   ```
   or open `FourFiftyMl.sln` in Visual Studio 2022 and press F5.
3. Open https://localhost:7450

The first start creates `fourfiftyml.db` and loads sample data (24 donors, 3 requests).

| Account | Mobile (login) | Password |
|---|---|---|
| Admin | 01700000000 | Admin@450 |
| Sample donors | e.g. 01710000000 style numbers shown in Admin → Donors | Donor@450 |

**Change the admin password straight away** (profile menu → Change password).
Turn off sample data before going live: `"Seed": { "DemoData": false }` in `appsettings.json`.

## What's included

Public: home page with ward map and live stock · post a blood request (no account needed, live match preview) · request tracking page `/r/CODE` with live updates · find donors (phones masked) · donation rules.

Donor: register / sign in with mobile number · "My alerts" page with I can donate / Can't today · eligibility and rest period · profile · pause alerts · donation history.

Admin (`/Admin`): dashboard with KPIs and charts, live activity · requests (alert more donors, change urgency, mark fulfilled with who actually donated, cancel) · donors (search, verify, edit, deactivate, reset password, record donation, make admin) · blocks (mahallas) · hospitals · activity and SMS logs.

Automatic: compatible-group matching, nearest first · 120-day rest rule, age 18-60, 50 kg · alerts sent by SMS and in-app push · escalation every 5 minutes (another 5 donors if no reply for 30 min) · requests expire 24 h after the needed-by time · rate limit of 5 requests per hour per IP.

## SMS

By default (`Sms:Provider = "Log"`) nothing is sent; messages appear in Admin → Activity & SMS → SMS log.
To send real SMS, pick a Bangladeshi bulk-SMS provider that supports an HTTP GET API and set in `appsettings.json`:
```
"Sms": { "Provider": "Http", "UrlTemplate": "https://<gateway>/api?api_key={apiKey}&number={to}&senderid={senderId}&message={message}", "ApiKey": "...", "SenderId": "..." }
```
Placeholders: `{apiKey} {senderId} {to} {message}`. Set `Alerting:PublicBaseUrl` to your real site address so SMS links work.

## SQL Server

Set `"DatabaseProvider": "SqlServer"` and edit `ConnectionStrings:SqlServer`. For production create migrations:
`dotnet ef migrations add Initial` (the app uses them automatically when present).

## Before going live

- Phone numbers are not verified yet. Add an OTP step (SMS code) at registration.
- Set a strong admin password via user secrets or environment variables, not appsettings.json.
- Host behind HTTPS. Review who may see donor data (privacy / consent wording).
- The ward map is a drawn outline; block names and positions are placeholders. Edit them in Admin → Blocks.
- Hospital list is a starting point.
