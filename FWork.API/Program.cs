using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using FWork.API.Extensions;
using FWork.API.Filters;
using FWork.API.Middleware;
using FWork.API.Models;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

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
                    ValidationHelper.ToCamelCaseFieldPath(kv.Key.TrimStart('$', '.')),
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

// Module nào cũng có Request và Response lồng nhau nên tên DTO dễ trùng, mà trùng thì Swagger trả lỗi 500.
// Vì vậy dùng tên đầy đủ, và đổi dấu "+" của lớp lồng nhau vì Swagger UI không đọc được.
builder.Services.AddSwaggerGen(options => options.CustomSchemaIds(type => type.ToString().Replace('+', '.')));
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddFrontendCors(builder.Configuration, builder.Environment);

var app = builder.Build();

app.UseMiddleware<GlobalExceptionHandlerMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseAuthorization();
app.MapControllers();

app.Run();
