using FWork.API.Hubs;
using FWork.API.Middleware;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Extensions;
using FWork.Service.FileStorageService;
using Microsoft.AspNetCore.Identity;

namespace FWork.API.Extensions;

public static class WebApplicationExtensions
{
    public static async Task RunFWorkAsync(this WebApplication app, string[] args)
    {
        if (args is ["seed"])
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Tài khoản mẫu dùng chung một mật khẩu, nên trên server lệnh này chỉ được tạo Admin.
            if (app.Environment.IsDevelopment())
                await AppDbContextSeedData.SeedAsync(db, app.Services.GetRequiredService<IFileStorageService>(),
                    app.Configuration.GetRequiredSection("Seed:DemoPassword").Value!);
            else
                await AppDbContextSeedData.SeedFirstAdminAsync(db,
                    app.Configuration.GetRequiredSection("Seed:AdminEmail").Value!,
                    app.Configuration.GetRequiredSection("Seed:AdminPassword").Value!);
            return;
        }

        app.UseMiddleware<GlobalExceptionHandlerMiddleware>();
        app.UseStatusCodePages(GlobalExceptionHandlerMiddleware.WriteStatusCodeAsync);

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();

            if (app.Configuration.GetValue("Seed:Enabled", false))
            {
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();
                var demoPassword = app.Configuration.GetRequiredSection("Seed:DemoPassword").Value;
                var adminPassword = app.Configuration.GetRequiredSection("Seed:AdminPassword").Value;
                if (string.IsNullOrWhiteSpace(demoPassword) || string.IsNullOrWhiteSpace(adminPassword))
                {
                    throw new InvalidOperationException(
                        "Seed:DemoPassword and Seed:AdminPassword must be configured when Seed:Enabled is true.");
                }

                await DemoDataSeeder.SeedAsync(
                    db,
                    raw => hasher.HashPassword(new Account(), raw),
                    demoPassword,
                    adminPassword);
            }
        }

        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapHub<NotificationHub>("/hubs/notifications");

        await app.RunAsync();
    }
}
