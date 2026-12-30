# F-Work Backend

ASP.NET Core Web API, EF Core, PostgreSQL. Read [ARCHITECTURE.md](ARCHITECTURE.md) (Vietnamese) before writing code.

## Run locally

Requires the latest .NET 10 SDK and Docker.

1. Start PostgreSQL. Choose any password, it is only for your machine. Next time, `docker start fwork-db` is enough.

   ```bash
   docker run -d --name fwork-db -p 5432:5432 -e POSTGRES_PASSWORD=<password> -e POSTGRES_DB=fwork -v fwork-db:/var/lib/postgresql pgvector/pgvector:pg18
   ```

2. Save the connection string with the same password. It is stored outside the repo.

   ```bash
   dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Database=fwork;Username=postgres;Password=<password>" --project FWork.API
   ```

3. Start the API, then open Swagger at <http://localhost:5000/swagger>.

   ```bash
   dotnet run --project FWork.API
   ```

## Configuration

The API does not start if one of these is missing.

| Key | Default | Meaning |
|---|---|---|
| `ConnectionStrings:Default` | None | PostgreSQL connection string |
| `FrontendUrl` | `http://localhost:5173`, in Development only | The only address allowed to call the API from a browser. No `/` at the end |

`appsettings*.json` files are ignored by git, so a new key needs a row in this table.

On a server, use environment variables and replace `:` with `__`, for example `ConnectionStrings__Default`.

## Daily commands

```bash
dotnet build
dotnet test
dotnet run --project FWork.API
```

Tests marked `[PostgresFact]` are skipped unless they get a PostgreSQL server. GitHub runs them on every pull request. To run them on your machine:

```bash
dotnet test -e FWORK_TEST_CONNECTION_STRING="Host=localhost;Username=postgres;Password=<password>"
```

Create a migration:

```bash
dotnet ef migrations add <MigrationName> --project FWork.Repository --startup-project FWork.API
```

Keep database passwords and API keys in `dotnet user-secrets` or environment variables. Never commit them.
