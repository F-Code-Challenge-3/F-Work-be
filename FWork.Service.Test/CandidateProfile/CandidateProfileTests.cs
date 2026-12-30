using FWork.Repository.Entities;
using FWork.Service.CandidateProfileService.Validator;
using FWork.Service.Exceptions;
using FWork.Service.Test.Common;
using Profiles = FWork.Service.CandidateProfileService;

namespace FWork.Service.Test.CandidateProfile;

public sealed class CandidateProfileTests
{
    [Fact]
    public async Task Get_WithoutProfileRow_ReturnsEmptyCollectionsNot404()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var accountId = Guid.NewGuid();
        db.Accounts.Add(new Account
        {
            AccountId = accountId,
            Email = "cand@example.com",
            PasswordHash = "hash",
            FullName = "Candidate",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new Profiles.Service(db, new UpdateProfileRequestValidator());
        var profile = await service.GetAsync(accountId, CancellationToken.None);

        Assert.Equal("Candidate", profile.FullName);
        Assert.Null(profile.Phone);
        Assert.Empty(profile.Skills);
        Assert.Empty(profile.Educations);
        Assert.Empty(profile.Experiences);
        Assert.Empty(profile.Projects);
    }

    [Fact]
    public async Task Update_ValidatesEndDateBeforeStartDate_WithIndexedFieldPath()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var accountId = Guid.NewGuid();
        db.Accounts.Add(new Account
        {
            AccountId = accountId,
            Email = "cand@example.com",
            PasswordHash = "hash",
            FullName = "Candidate",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new Profiles.Service(db, new UpdateProfileRequestValidator());
        var ex = await Assert.ThrowsAsync<FieldValidationException>(() =>
            service.UpdateAsync(accountId, new Profiles.Request.UpdateProfileRequest
            {
                FullName = "Candidate",
                Experiences =
                [
                    new Profiles.Request.ExperienceItem
                    {
                        Company = "Acme",
                        Position = "Intern",
                        StartDate = new DateOnly(2026, 6, 1),
                        EndDate = new DateOnly(2026, 5, 1)
                    }
                ]
            }, CancellationToken.None));

        Assert.Contains(ex.Errors, e => e.Field == "experiences[0].endDate");
    }

    [Fact]
    public async Task Update_PersistsProfileChanges()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var accountId = Guid.NewGuid();
        db.Accounts.Add(new Account
        {
            AccountId = accountId,
            Email = "cand@example.com",
            PasswordHash = "hash",
            FullName = "Old Name",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new Profiles.Service(db, new UpdateProfileRequestValidator());
        var updated = await service.UpdateAsync(accountId, new Profiles.Request.UpdateProfileRequest
        {
            FullName = "New Name",
            Phone = "0901234567",
            Skills = ["C#", "React"],
            Projects = [new Profiles.Request.ProjectItem { Name = "Demo", Link = "https://example.com" }]
        }, CancellationToken.None);

        Assert.Equal("New Name", updated.FullName);
        Assert.Equal(["C#", "React"], updated.Skills);
        Assert.Single(updated.Projects);
    }

    [Fact]
    public async Task Update_RejectsNullCollectionElements_WithValidationErrorNotNullRef()
    {
        await using var db = TestDbFactory.CreateInMemory();
        var accountId = Guid.NewGuid();
        db.Accounts.Add(new Account
        {
            AccountId = accountId,
            Email = "cand@example.com",
            PasswordHash = "hash",
            FullName = "Candidate",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new Profiles.Service(db, new UpdateProfileRequestValidator());
        var ex = await Assert.ThrowsAsync<FieldValidationException>(() =>
            service.UpdateAsync(accountId, new Profiles.Request.UpdateProfileRequest
            {
                FullName = "Candidate",
                Educations = [null!],
                Experiences = [null!],
                Projects = [null!]
            }, CancellationToken.None));

        Assert.Contains(ex.Errors, e => e.Field.StartsWith("educations[0]", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Field.StartsWith("experiences[0]", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Field.StartsWith("projects[0]", StringComparison.Ordinal));
    }
}
