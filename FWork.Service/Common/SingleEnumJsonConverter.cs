using System.Text.Json;
using System.Text.Json.Serialization;

namespace FWork.Service.Common;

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
