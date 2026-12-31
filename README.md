# F-Work Backend

ASP.NET Core Web API, EF Core, PostgreSQL. Read [ARCHITECTURE.md](ARCHITECTURE.md) (Vietnamese) before writing code.

## Run locally

Requires the latest .NET 10 SDK and Docker.

1. Start PostgreSQL. Choose any password, it is only for your machine. Next time, `docker start fwork-db` is enough.

   ```bash
   docker run -d --name fwork-db -p 5432:5432 -e POSTGRES_PASSWORD=<password> -e POSTGRES_DB=fwork -v fwork-db:/var/lib/postgresql pgvector/pgvector:pg18
   ```

2. Configure PostgreSQL and JWT signing in PowerShell. Replace the password with the one used in Docker. The EF design-time factory reads the environment variable.

   ```powershell
   $env:ConnectionStrings__Default = "Host=localhost;Database=fwork;Username=postgres;Password=<password>"
   dotnet user-secrets set "ConnectionStrings:Default" $env:ConnectionStrings__Default --project FWork.API
   dotnet user-secrets set "Jwt:SecretKey" ([guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")) --project FWork.API
   ```

3. Apply the migrations, and again whenever a pull brings a new one. Install the EF CLI if missing.

   ```powershell
   dotnet tool install --global dotnet-ef --version 10.0.16
   dotnet ef database update --project FWork.Repository --startup-project FWork.API
   ```

4. Optionally seed a fresh development database. Set a local demo password of 8 to 100 characters. Rerunning the command keeps existing data when the demo admin is present. Startup seeding is off by default. For the smaller startup dataset (six accounts, two jobs), use a separate development database and configure `Seed:Enabled=true`, `Seed:DemoPassword` and `Seed:AdminPassword` instead.

   ```powershell
   dotnet user-secrets set "Seed:DemoPassword" "<local-demo-password>" --project FWork.API
   dotnet run --project FWork.API -- seed
   ```

   The accounts use the email domain `example.com` and the names `ungvien1`, `ungvien2`, `ungvien3`, `haivaitro`, `tuyendung2`, `tuyendung3` and `admin`. The seed also includes three companies, three sample CVs and jobs A1 and B1 through B6.

5. Start the API, then open Swagger at <http://localhost:5000/swagger>.

   ```bash
   dotnet run --project FWork.API
   ```

## Configuration

The API does not start if one of these is missing.

| Key | Default | Meaning |
|---|---|---|
| `ConnectionStrings:Default` | None | PostgreSQL connection string |
| `Jwt:SecretKey` | None | Random signing secret, at least 32 characters |
| `FrontendUrl` | `http://localhost:5173`, in Development only | The only address allowed to call the API from a browser. No `/` at the end |
| `FileStorage:BasePath` | `private-storage` next to the app, in Development only | Folder for uploaded CVs. On a server, use one that a new deployment does not wipe |
| `Llm:Provider` | `Fake`, in Development only | `Gemini`, or `Fake`, which calls no real LLM |
| `Llm:ApiKey` | None | Gemini API key. Only needed with `Gemini` |

`appsettings*.json` files are ignored by git, so a new key needs a row in this table.

To call the real Gemini, create a key at <https://aistudio.google.com/apikey>, then add the block below to `FWork.API/appsettings.Development.json`. User-secrets and environment variables override this file. `Llm:Model` (`gemini-3.5-flash-lite` by default) and `Llm:TimeoutSeconds` (120) are optional. `gemini-helium` also works, but one of our test calls took more than 120 seconds, so raise the limit with it. If every call fails with `LLM_REJECTED` and status 400, check the key first. On the free tier Google may read what we send and use it to improve its products, so send made-up CVs only.

```json
"Llm": {
  "Provider": "Gemini",
  "ApiKey": "YOUR_KEY"
}
```

On a server, use environment variables and replace `:` with `__`, for example `ConnectionStrings__Default`. Create the first Admin once: set `Seed__AdminEmail` and `Seed__AdminPassword` (8 to 100 characters) and run `dotnet FWork.API.dll seed`. Outside Development this command creates only that account, and does nothing if an Admin already exists. Serve the API over HTTPS for the Secure refresh cookie. Access tokens last 15 minutes and refresh cookies last 7 days. The maintenance worker closes expired jobs and notifies both parties of overdue offers every 5 minutes by default (`Maintenance:IntervalMinutes`).

Each uploaded CV is read in a separate process that the API starts with `dotnet FWork.API.dll read-pdf`, so `dotnet` must be on the `PATH`. At most two run at a time, and a hostile file can use about 300 MB of RAM before it is stopped.

## Daily commands

```bash
dotnet build
dotnet test
dotnet run --project FWork.API
```

Tests marked `[PostgresFact]` need a disposable PostgreSQL server. The integration tests apply migrations and create and drop isolated test databases. Use a test role with CREATEDB. GitHub runs them on every pull request.

```bash
dotnet test -e FWORK_TEST_CONNECTION_STRING="Host=localhost;Username=postgres;Password=<password>"
```

Create a migration:

```bash
dotnet ef migrations add <MigrationName> --project FWork.Repository --startup-project FWork.API
```

Keep database passwords and API keys in `dotnet user-secrets`, environment variables or `appsettings*.json`. Never commit them. `dotnet publish` copies `appsettings*.json` too, so do not share its output.
