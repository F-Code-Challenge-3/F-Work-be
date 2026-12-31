using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.Exceptions;
using FWork.Service.Test.Common;
using FWork.Service.Test.Notification;
using FWork.Service.VerificationService.Validator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notifications = FWork.Service.NotificationService;
using Verifications = FWork.Service.VerificationService;

namespace FWork.Service.Test.Verification;

public sealed class VerificationServiceTests
{
    private readonly AppDbContext db = TestDbFactory.CreateInMemory();
    private readonly RecordingRealtimeService realtime = new();
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid adminId = Guid.NewGuid();

    private Verifications.Service Service => new(
        db,
        new Notifications.Service(db, realtime, NullLogger<Notifications.Service>.Instance),
        new SubmitIdentityRequestValidator(),
        new RejectVerificationRequestValidator());

    private async Task<Guid> Submit(string number)
    {
        await Service.SubmitIdentityAsync(accountId, new() { DocumentNumber = number }, default);
        return (await db.IdentityVerifications.SingleAsync(v => v.DocumentNumber == number)).IdentityVerificationId;
    }

    [Fact]
    public async Task A_rejected_request_can_be_sent_again_and_only_the_latest_is_shown()
    {
        await Service.RejectIdentityAsync(adminId, await Submit("TEST-000001"), new() { Reason = "Gửi lại" }, default);
        var rejected = await Service.GetIdentityAsync(accountId, default);
        Assert.Equal(("REJECTED", "TEST-000001", "Gửi lại"), (rejected.Status, rejected.DocumentNumber, rejected.RejectReason));

        await Submit("TEST-000002");

        var latest = await Service.GetIdentityAsync(accountId, default);
        Assert.Equal(("PENDING", "TEST-000002", null), (latest.Status, latest.DocumentNumber, latest.RejectReason));
        Assert.Equal(2, await db.IdentityVerifications.CountAsync());
        Assert.Equal("NOT_SUBMITTED", (await Service.GetIdentityAsync(Guid.NewGuid(), default)).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_pending_or_approved_request_blocks_another_one(bool isApproved)
    {
        var id = await Submit("TEST-000001");
        if (isApproved) await Service.ApproveIdentityAsync(adminId, id, default);

        var error = await Assert.ThrowsAsync<ConflictException>(() => Submit("TEST-000002"));

        Assert.Equal("INVALID_STATUS", error.ErrorCode);
        Assert.Equal("TEST-000001", (await db.IdentityVerifications.SingleAsync()).DocumentNumber);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_request_is_reviewed_once_and_only_its_sender_is_told(bool isApproved)
    {
        var company = new Company { CompanyId = Guid.NewGuid(), OwnerAccountId = Guid.NewGuid(), Status = VerificationStatus.PENDING };
        db.Companies.Add(company);
        var identityId = await Submit("TEST-000001");
        var reason = isApproved ? null : "Thiếu thông tin";
        Task ReviewIdentity() => isApproved
            ? Service.ApproveIdentityAsync(adminId, identityId, default)
            : Service.RejectIdentityAsync(adminId, identityId, new() { Reason = reason! }, default);
        Task ReviewCompany() => isApproved
            ? Service.ApproveCompanyAsync(adminId, company.CompanyId, default)
            : Service.RejectCompanyAsync(adminId, company.CompanyId, new() { Reason = reason! }, default);

        foreach (var review in new[] { ReviewIdentity, ReviewCompany })
        {
            await review();
            Assert.Equal("INVALID_STATUS", (await Assert.ThrowsAsync<ConflictException>(review)).ErrorCode);
        }

        var identity = await db.IdentityVerifications.SingleAsync();
        var expected = (isApproved ? VerificationStatus.APPROVED : VerificationStatus.REJECTED, (Guid?)adminId, reason, true);
        Assert.Equal(expected, (identity.Status, identity.ReviewedByAccountId, identity.RejectReason, identity.ReviewedAt.HasValue));
        Assert.Equal(expected, (company.Status, company.ReviewedByAccountId, company.RejectReason, company.ReviewedAt.HasValue));
        Assert.Equal(
            [
                (accountId, RoleType.CANDIDATE, isApproved ? NotificationType.IDENTITY_APPROVED : NotificationType.IDENTITY_REJECTED),
                (company.OwnerAccountId, RoleType.RECRUITER, isApproved ? NotificationType.COMPANY_APPROVED : NotificationType.COMPANY_REJECTED)
            ],
            realtime.Sent.Select(sent => (sent.AccountId, sent.Item.Role, sent.Item.Type)));
        Assert.Equal(2, await db.Notifications.CountAsync());
    }

    [Theory]
    [InlineData("TEST-000123", true)]
    [InlineData("TEST-0000000000000000000000030", true)]
    [InlineData("TEST-00000000000000000000000031", false)]
    [InlineData("001234567890", false)]
    [InlineData("test-000123", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_sample_numbers_of_at_most_30_characters_are_valid(string? number, bool isValid)
        => Assert.Equal(isValid, new SubmitIdentityRequestValidator()
            .Validate(new Verifications.Request.SubmitIdentityRequest { DocumentNumber = number! }).IsValid);

    [Theory]
    [InlineData(1, true)]
    [InlineData(500, true)]
    [InlineData(0, false)]
    [InlineData(501, false)]
    public void A_rejection_needs_a_reason_of_at_most_500_characters(int length, bool isValid)
        => Assert.Equal(isValid, new RejectVerificationRequestValidator()
            .Validate(new Verifications.Request.RejectVerificationRequest { Reason = new string('a', length) }).IsValid);
}
