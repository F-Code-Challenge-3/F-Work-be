namespace FWork.Service.VerificationService;

public static class Request
{
    // Không dùng record: ToString của record in ra mọi trường, mà log mức Trace của MVC gọi ToString.
    // Số bị từ chối có thể là giấy tờ thật nên không được nằm trong log (BR-008).
    public sealed class SubmitIdentityRequest
    {
        public string DocumentNumber { get; init; } = string.Empty;
    }

    public sealed class RejectVerificationRequest
    {
        public string Reason { get; init; } = string.Empty;
    }
}
