using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FWork.API.Filters;

public sealed class TrimmingStringJsonConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String ? reader.GetString()?.Trim() : throw new JsonException();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        => writer.WriteStringValue(value);
}

// JsonStringEnumConverter ghép các tên ngăn bằng dấu phẩy kể cả với enum không có [Flags].
public sealed class SingleEnumJsonConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        => (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert))!;

    private sealed class Converter<T> : JsonConverter<T> where T : struct, Enum
    {
        private static readonly Dictionary<string, T> Values = Enum.GetNames<T>()
            .ToDictionary(JsonNamingPolicy.SnakeCaseUpper.ConvertName, name => Enum.Parse<T>(name));

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.TokenType == JsonTokenType.String && Values.TryGetValue(reader.GetString()!, out var value)
                ? value : throw new JsonException();

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
            => writer.WriteStringValue(JsonNamingPolicy.SnakeCaseUpper.ConvertName(Enum.GetName(value) ?? throw new JsonException()));
    }
}

public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    internal static DateTime ReadUtc(ref Utf8JsonReader reader)
    {
        var value = reader.GetDateTime();
        // Thiếu múi giờ thì cùng một request sẽ cho kết quả khác nhau tùy máy chủ.
        if (value.Kind == DateTimeKind.Unspecified) throw new JsonException();
        return value.ToUniversalTime();
    }

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => ReadUtc(ref reader);

    internal static void WriteUtc(Utf8JsonWriter writer, DateTime utc)
        => writer.WriteStringValue(utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        => WriteUtc(writer, value.ToUniversalTime());
}

public sealed class UtcDateTimeOffsetJsonConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => UtcDateTimeJsonConverter.ReadUtc(ref reader);

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
        => UtcDateTimeJsonConverter.WriteUtc(writer, value.UtcDateTime);
}
