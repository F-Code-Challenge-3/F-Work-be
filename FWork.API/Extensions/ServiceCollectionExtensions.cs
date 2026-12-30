using FWork.Repository;
using Microsoft.EntityFrameworkCore;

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
}
