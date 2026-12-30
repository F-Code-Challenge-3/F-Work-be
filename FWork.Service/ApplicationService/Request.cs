namespace FWork.Service.ApplicationService;

public static class Request
{
    public sealed class WithdrawRequest
    {
        public string? Reason { get; set; }
    }

    public sealed class RejectApplicationRequest
    {
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class UpdateInternalNoteRequest
    {
        public string? Note { get; set; }
    }

    public sealed class SendOfferRequest
    {
        public long? Salary { get; set; }
        public DateOnly? StartDate { get; set; }
        public DateTimeOffset? RespondBy { get; set; }
        public string? Message { get; set; }
    }

    public sealed class WithdrawOfferRequest
    {
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class DeclineOfferRequest
    {
        public string? Reason { get; set; }
    }
}
