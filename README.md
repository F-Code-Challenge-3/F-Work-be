# F-Work Backend

ASP.NET Core Web API (.NET 10), EF Core (Npgsql), PostgreSQL, SignalR. Read [ARCHITECTURE.md](ARCHITECTURE.md) (Vietnamese) before writing code.

## Prerequisites

- .NET 10 SDK
- PostgreSQL (recommended: Docker)

## Run PostgreSQL locally

```bash
docker run --name fwork-postgres -e POSTGRES_USER=postgres -e POSTGRES_PASSWORD=<your-password> -e POSTGRES_DB=fwork -p 5432:5432 -d pgvector/pgvector:pg17
```

## Required configuration

Keep secrets in `dotnet user-secrets` or environment variables. Never commit them.

```bash
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=fwork;Username=postgres;Password=<your-password>" --project FWork.API
dotnet user-secrets set "Jwt:SecretKey" "<at-least-32-chars-random-secret>" --project FWork.API
```

Optional configuration variables:

| Key | Default | Notes |
|---|---|---|
| `FrontendUrl` | `http://localhost:5173` (Dev only) | Required in Production; allowed CORS origin (cookies enabled) |
| `Jwt:Issuer` | `FWork` | JWT issuer |
| `Jwt:Audience` | `FWork.Client` | JWT audience |
| `Jwt:AccessTokenMinutes` | `15` | Access token lifetime |
| `Jwt:RefreshTokenDays` | `7` | Refresh token lifetime |
| `FileStorage:BasePath` | `<app>/private-storage` | Private local CV storage path |
| `Maintenance:IntervalMinutes` | `5` | Background job/offer maintenance interval |
| `Seed:Enabled` | `false` | Development only; never runs in Production |
| `Seed:DemoPassword` | *(required when seeding)* | Demo user password |
| `Seed:AdminPassword` | *(required when seeding)* | Demo admin password |

## Daily commands

```bash
dotnet ef database update --project FWork.Repository --startup-project FWork.API
dotnet build
dotnet test
dotnet run --project FWork.API --launch-profile https
```

Swagger UI is available in Development at `/swagger`.

Create a migration:

```bash
dotnet ef migrations add <MigrationName> --project FWork.Repository --startup-project FWork.API
```
