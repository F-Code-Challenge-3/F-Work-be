namespace FWork.API.Constants;

public static class AuthConstants
{
    public const string CandidatePolicy = "CandidatePolicy";
    public const string RecruiterPolicy = "RecruiterPolicy";
    public const string AdminPolicy = "AdminPolicy";

    public const string RefreshTokenCookieName = "fwork_refresh_token";
    public const string RefreshTokenCookiePath = "/api/v1/auth";
}
