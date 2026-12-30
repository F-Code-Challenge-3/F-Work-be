using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using FWork.API.Extensions;
using FWork.API.Filters;
using FWork.API.Hubs;
using FWork.API.Middleware;
using FWork.API.Models;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Extensions;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDatabase(builder.Configuration);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false));
        options.JsonSerializerOptions.Converters.Add(new UtcDateTimeOffsetJsonConverter());
        var trimmingConverter = new TrimmingStringJsonConverter();
        options.JsonSerializerOptions.TypeInfoResolverChain.Insert(0, new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                typeInfo =>
                {
                    if (typeInfo.Kind != JsonTypeInfoKind.Object)
                    {
                        return;
                    }

                    foreach (var prop in typeInfo.Properties)
                    {
                        if (prop.PropertyType == typeof(string)
                            && !string.Equals(prop.Name, "password", StringComparison.OrdinalIgnoreCase))
                        {
                            prop.CustomConverter = trimmingConverter;
                        }
                    }
                }
            }
        });
    });

builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(kv => kv.Value is { Errors.Count: > 0 })
            .SelectMany(kv => kv.Value!.Errors.Select(e =>
                new FieldError(
                    FWork.Service.Common.ValidationHelper.ToCamelCaseFieldPath(kv.Key.TrimStart('$', '.')),
                    string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Dữ liệu không hợp lệ." : e.ErrorMessage)))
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

builder.Services.AddFrontendCors(builder.Configuration, builder.Environment);

builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper));
        options.PayloadSerializerOptions.Converters.Add(new UtcDateTimeOffsetJsonConverter());
    });

builder.Services.AddFWorkAuthentication(builder.Configuration);
builder.Services.AddFWorkServices(builder.Configuration);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // Module nào cũng có Request và Response lồng nhau nên tên DTO dễ trùng, mà trùng thì Swagger trả lỗi 500.
    // Vì vậy dùng tên đầy đủ, và đổi dấu "+" của lớp lồng nhau vì Swagger UI không đọc được.
    options.CustomSchemaIds(type => type.ToString().Replace('+', '.'));
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "F-Work API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT access token."
    });
    options.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", doc)] = []
    });
});

var app = builder.Build();

app.UseMiddleware<GlobalExceptionHandlerMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    var shouldSeed = app.Configuration.GetValue("Seed:Enabled", false);
    if (shouldSeed)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();
        var demoPassword = app.Configuration["Seed:DemoPassword"]
            ?? throw new InvalidOperationException("Seed:DemoPassword must be configured when Seed:Enabled is true.");
        var adminPassword = app.Configuration["Seed:AdminPassword"]
            ?? throw new InvalidOperationException("Seed:AdminPassword must be configured when Seed:Enabled is true.");

        await DemoDataSeeder.SeedAsync(
            db,
            raw => hasher.HashPassword(new Account(), raw),
            demoPassword,
            adminPassword);
    }
}

app.UseCors();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");

app.Run();
