using FluentValidation;
using FWork.API.Services;
using FWork.Repository;
using FWork.Repository.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Applications = FWork.Service.ApplicationService;
using Auth = FWork.Service.AuthService;
using CandidateProfiles = FWork.Service.CandidateProfileService;
using FileStorage = FWork.Service.FileStorageService;
using Interviews = FWork.Service.InterviewService;
using Jobs = FWork.Service.JobService;
using Notifications = FWork.Service.NotificationService;

namespace FWork.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        // Đọc ngay lúc khởi động, để thiếu cấu hình thì báo lỗi liền chứ không đợi tới lần gọi database đầu tiên.
        var connectionString = configuration.GetRequiredSection("ConnectionStrings:Default").Value;

        return services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
    }

    public static IServiceCollection AddFrontendCors(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        // Trên máy dev thì mặc định là cổng của Vite. Trên server bắt buộc phải khai báo.
        var frontendUrl = environment.IsDevelopment()
            ? configuration["FrontendUrl"] ?? "http://localhost:5173"
            : configuration.GetRequiredSection("FrontendUrl").Value!;

        // AllowCredentials để trình duyệt gửi cookie refresh token, nên phải chỉ rõ địa chỉ FE, không dùng "*" được.
        // WithExposedHeaders("Retry-After") để FE đọc được thời gian chờ khi gặp HTTP 429 LOGIN_LOCKED.
        return services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins(frontendUrl)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .WithExposedHeaders("Retry-After")));
    }

    public static IServiceCollection AddFWorkServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatorsFromAssemblyContaining<Auth.Service>();
        services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();

        services.Configure<FileStorage.FileStorageOptions>(configuration.GetSection(FileStorage.FileStorageOptions.SectionName));
        services.AddSingleton<FileStorage.IFileStorageService, FileStorage.LocalFileStorageService>();

        services.AddAuthModule();
        services.AddNotificationModule();
        services.AddJobModule();
        services.AddSelectionModule();

        services.AddHostedService<JobAndOfferMaintenanceService>();

        return services;
    }

    public static IServiceCollection AddAuthModule(this IServiceCollection services)
    {
        services.AddScoped<Auth.IAuthService, Auth.Service>();
        services.AddScoped<CandidateProfiles.ICandidateProfileService, CandidateProfiles.Service>();
        return services;
    }

    public static IServiceCollection AddNotificationModule(this IServiceCollection services)
    {
        services.AddScoped<Notifications.INotificationRealtimeService, SignalRNotificationRealtimeService>();
        services.AddScoped<Notifications.INotificationService, Notifications.Service>();
        return services;
    }

    public static IServiceCollection AddJobModule(this IServiceCollection services)
    {
        services.AddScoped<Jobs.IJobService, Jobs.Service>();
        return services;
    }

    public static IServiceCollection AddSelectionModule(this IServiceCollection services)
    {
        services.AddScoped<Applications.IApplicationService, Applications.Service>();
        services.AddScoped<Interviews.IInterviewService, Interviews.Service>();
        return services;
    }
}
