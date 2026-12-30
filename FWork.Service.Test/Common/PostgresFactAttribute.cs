namespace FWork.Service.Test.Common;

/// <summary>Test cần PostgreSQL thật. Chưa đặt FWORK_TEST_CONNECTION_STRING thì bỏ qua.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    /// <summary>Lớp test chạy migration thẳng trên database này phải thuộc collection đây, vì hai lượt migration song song sẽ đụng nhau.</summary>
    public const string SharedDatabase = "Shared PostgreSQL database";

    public static string? ConnectionString => Environment.GetEnvironmentVariable("FWORK_TEST_CONNECTION_STRING");

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
            Skip = "Set FWORK_TEST_CONNECTION_STRING to run tests against PostgreSQL.";
    }
}
