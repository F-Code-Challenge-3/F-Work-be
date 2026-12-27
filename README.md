# F-Work Backend

ASP.NET Core Web API, EF Core, PostgreSQL. Đọc [ARCHITECTURE.md](ARCHITECTURE.md) trước khi viết code.

> Repo hiện mới có khung thư mục, **chưa có project .NET**. Làm bước dưới một lần rồi xóa mục này.

## Khởi tạo solution (một lần)

Cần .NET 10 SDK. Chạy ở thư mục gốc của repo:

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

Sau đó xóa code mẫu (`WeatherForecast*`, `Class1.cs`, `UnitTest1.cs`).

## Chạy hằng ngày

```bash
dotnet build
dotnet test
dotnet run --project FWork.API
```

Tạo migration:

```bash
dotnet ef migrations add <TenMigration> --project FWork.Repository --startup-project FWork.API
```

Mật khẩu database và API key để trong `.env` hoặc `dotnet user-secrets`, không đưa lên Git.
