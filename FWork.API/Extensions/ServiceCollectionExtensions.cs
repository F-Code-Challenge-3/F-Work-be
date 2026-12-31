using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using FWork.API.Filters;
using FWork.API.Models;
using FWork.API.Services;
using FWork.Repository;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Google.GenAI;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using Applications = FWork.Service.ApplicationService;
using Companies = FWork.Service.CompanyService;
using Cvs = FWork.Service.CvService;
using FileStorage = FWork.Service.FileStorageService;
using Interviews = FWork.Service.InterviewService;
using Jobs = FWork.Service.JobService;
using Llm = FWork.Service.LlmService;
using Verifications = FWork.Service.VerificationService;

namespace FWork.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApiControllers(this IServiceCollection services)
    {
        services.AddControllers()
            .AddJsonOptions(options =>
            {
                var json = options.JsonSerializerOptions;
                json.Converters.Add(new SingleEnumJsonConverter());
                json.Converters.Add(new UtcDateTimeJsonConverter());
                json.Converters.Add(new UtcDateTimeOffsetJsonConverter());
                json.Converters.Add(new TrimmingStringJsonConverter());
                json.TypeInfoResolver = json.TypeInfoResolver!.WithAddedModifier(type =>
                {
                    foreach (var property in type.Properties)
                    {
                        if (property.PropertyType == typeof(string)
                            && property.Name.Equals("password", StringComparison.OrdinalIgnoreCase))
                            property.CustomConverter = JsonSerializerOptions.Default.GetConverter(typeof(string));
                    }
                });
            });

        services.Configure<ApiBehaviorOptions>(options =>
        {
            // Để StatusCodePages bọc lỗi MVC (ví dụ 415) thay cho ProblemDetails.
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = context =>
            {
                // Khi giải mã JSON thất bại, MVC còn báo thiếu cả tham số body.
                var body = context.ActionDescriptor.Parameters.FirstOrDefault(p => p.BindingInfo?.BindingSource == BindingSource.Body);
                var invalidJson = context.ModelState.Keys.Any(key => key.StartsWith('$') || key.Length == 0);
                var errors = context.ModelState
                    .Where(kv => kv.Value is { Errors.Count: > 0 })
                    .Where(kv => !invalidJson || kv.Key != body?.Name)
                    .Select(kv => new FieldError(
                        ValidationHelper.ToCamelCaseFieldPath(kv.Key.TrimStart('$', '.')), "Dữ liệu không hợp lệ."))
                    .ToList();

                var payload = ApiResponse<object?>.Fail(
                    StatusCodes.Status400BadRequest,
                    "VALIDATION_FAILED",
                    "Validation failed.",
                    context.HttpContext.TraceIdentifier,
                    errors);

                return new BadRequestObjectResult(payload);
            };
        });
        return services;
    }

    public static IServiceCollection AddSwaggerServices(this IServiceCollection services)
    {
        // Module nào cũng có Request và Response lồng nhau nên tên DTO dễ trùng, mà trùng thì Swagger trả lỗi 500.
        // Vì vậy dùng tên đầy đủ, và đổi dấu "+" của lớp lồng nhau vì Swagger UI không đọc được.
        services.AddSwaggerGen(options => options.CustomSchemaIds(type => type.ToString().Replace('+', '.')));
        return services;
    }

    public static IServiceCollection AddRealtime(this IServiceCollection services)
    {
        // Trình duyệt gửi access token trong địa chỉ của hub, mà log này in nguyên địa chỉ (ST-14-05).
        services.AddLogging(logging => logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning));
        services.AddSignalR().AddJsonProtocol(options =>
        {
            options.PayloadSerializerOptions.Converters.Add(new SingleEnumJsonConverter());
            options.PayloadSerializerOptions.Converters.Add(new UtcDateTimeOffsetJsonConverter());
        });
        return services;
    }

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

    public static IServiceCollection AddLlmModule(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        // Máy dev mặc định dùng bản giả nên không cần API key. Trên server bắt buộc phải khai báo, để bản giả không chạy nhầm.
        var provider = environment.IsDevelopment()
            ? configuration["Llm:Provider"] ?? "Fake"
            : configuration.GetRequiredSection("Llm:Provider").Value;

        return provider switch
        {
            "Fake" => services.AddSingleton<Llm.ILlmService, Llm.FakeLlmService>(),
            "Gemini" => AddGemini(services, configuration.GetSection(Llm.LlmOptions.SectionName)),
            _ => throw new InvalidOperationException($"Llm:Provider does not support '{provider}'.")
        };
    }

    private static IServiceCollection AddGemini(IServiceCollection services, IConfigurationSection llm)
    {
        var apiKey = llm["ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Llm:ApiKey must be configured when Llm:Provider is Gemini.");

        services.Configure<Llm.LlmOptions>(llm);
        services.AddSingleton(_ => new Client(apiKey: apiKey));
        return services.AddSingleton<Llm.ILlmService, Llm.Service>();
    }

    public static IServiceCollection AddFWorkServices(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        // Thư mục mặc định nằm cạnh app, nên deploy lại là mất CV. Trên server bắt buộc phải khai báo chỗ khác.
        if (!environment.IsDevelopment() && string.IsNullOrWhiteSpace(configuration["FileStorage:BasePath"]))
            throw new InvalidOperationException("FileStorage:BasePath must be configured outside Development.");

        services.AddOptions<FileStorage.FileStorageOptions>()
            .BindConfiguration(FileStorage.FileStorageOptions.SectionName);
        services.AddSingleton<FileStorage.IFileStorageService, FileStorage.LocalFileStorageService>();
        services.TryAddScoped<FluentValidation.IValidator<Cvs.Request.UploadCvRequest>, Cvs.Validator.UploadCvRequestValidator>();
        services.TryAddScoped<FluentValidation.IValidator<Cvs.Request.RenameCvRequest>, Cvs.Validator.RenameCvRequestValidator>();
        services.AddScoped<Cvs.ICvService, Cvs.Service>();
        services.AddScoped<Companies.ICompanyService, Companies.Service>();
        services.AddScoped<Jobs.IJobService, Jobs.Service>();
        services.AddScoped<Applications.IApplicationService, Applications.Service>();
        services.AddScoped<Interviews.IInterviewService, Interviews.Service>();
        services.AddScoped<Verifications.IVerificationService, Verifications.Service>();
        services.AddHostedService<JobAndOfferMaintenanceService>();
        return services;
    }
}
