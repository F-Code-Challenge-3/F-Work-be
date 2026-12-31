using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using FWork.Service.Common;
using FWork.Service.Exceptions;
using Microsoft.Extensions.AI;

namespace FWork.Service.LlmService;

internal static class LlmJson
{
    private static readonly JsonSerializerOptions Options = CreateOptions(new SingleEnumJsonConverter());

    // .NET chỉ liệt kê được giá trị enum vào khuôn khi dùng converter có sẵn. Hai converter đặt tên giống nhau.
    private static readonly JsonSerializerOptions SchemaOptions =
        CreateOptions(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false));

    public static Dictionary<string, object> Schema<T>()
        => AIJsonUtilities.CreateJsonSchema(typeof(T), serializerOptions: SchemaOptions).Deserialize<Dictionary<string, object>>()!;

    // shortcut: null nằm trong mảng vẫn lọt ở đây, Gemini chặn nhờ khuôn đã gửi. Đổi nhà cung cấp thì xem lại.
    public static T Parse<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            // Bỏ lỗi gốc, vì nó chép lại tên trường do LLM viết ra.
            throw new LlmException("LLM output does not match the expected JSON.", "LLM_OUTPUT_INVALID", isTransient: true);
        }
    }

    private static JsonSerializerOptions CreateOptions(JsonConverter enumConverter) => new(JsonSerializerDefaults.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { enumConverter },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            // DTO gán sẵn giá trị mặc định, nên LLM bỏ sót trường thì phải báo lỗi chứ không lấy giá trị đó.
            Modifiers = { type => { foreach (var property in type.Properties) property.IsRequired = true; } }
        }
    };
}
