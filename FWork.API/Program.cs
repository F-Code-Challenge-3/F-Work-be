using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using FWork.API.Extensions;
using FWork.API.Filters;
using FWork.API.Middleware;
using FWork.API.Models;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Extensions;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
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

builder.Services.Configure<ApiBehaviorOptions>(options =>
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

builder.Services.AddAuthModule();
builder.Services.AddCandidateProfileModule();

// Module nào cũng có Request và Response lồng nhau nên tên DTO dễ trùng, mà trùng thì Swagger trả lỗi 500.
// Vì vậy dùng tên đầy đủ, và đổi dấu "+" của lớp lồng nhau vì Swagger UI không đọc được.
builder.Services.AddFWorkAuthentication(builder.Configuration);
builder.Services.AddSwaggerGen(options => options.CustomSchemaIds(type => type.ToString().Replace('+', '.')));
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddFrontendCors(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddNotificationModule();

var app = builder.Build();

app.UseMiddleware<GlobalExceptionHandlerMiddleware>();
app.UseStatusCodePages(GlobalExceptionHandlerMiddleware.WriteStatusCodeAsync);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    if (app.Configuration.GetValue("Seed:Enabled", false))
    {
        using var scope = app.Services.CreateScope();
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

app.Run();
