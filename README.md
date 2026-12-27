# F-Work Backend

ASP.NET Core Web API, EF Core, PostgreSQL. Read [ARCHITECTURE.md](ARCHITECTURE.md) (Vietnamese) before writing code.

> This repo currently contains only the folder structure, **no .NET projects yet**. Run the step below once, then delete this section.

## Create the solution (once)

Requires the .NET 10 SDK. Run from the repo root:

```bash
dotnet new sln -n FWork --format sln
dotnet new webapi -n FWork.API -o FWork.API --use-controllers
dotnet new classlib -n FWork.Service -o FWork.Service
dotnet new classlib -n FWork.Repository -o FWork.Repository
dotnet new xunit -n FWork.Service.Test -o FWork.Service.Test

dotnet sln add FWork.API FWork.Service FWork.Repository FWork.Service.Test
dotnet add FWork.Service reference FWork.Repository
dotnet add FWork.API reference FWork.Service FWork.Repository
dotnet add FWork.Service.Test reference FWork.API FWork.Service FWork.Repository

dotnet build
```

Then delete the sample code (`WeatherForecast*`, `Class1.cs`, `UnitTest1.cs`).

## Daily commands

```bash
dotnet build
dotnet test
dotnet run --project FWork.API
```

Create a migration:

```bash
dotnet ef migrations add <MigrationName> --project FWork.Repository --startup-project FWork.API
```

Keep database passwords and API keys in `.env` or `dotnet user-secrets`. Never commit them.
