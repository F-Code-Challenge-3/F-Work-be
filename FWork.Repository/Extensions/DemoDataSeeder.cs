using System.Text.Json;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using Microsoft.EntityFrameworkCore;

namespace FWork.Repository.Extensions;

public static class DemoDataSeeder
{
    public static readonly Guid AdminAccountId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid UngVien1AccountId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid UngVien2AccountId = Guid.Parse("10000000-0000-0000-0000-000000000003");
    public static readonly Guid HaiVaiTroAccountId = Guid.Parse("10000000-0000-0000-0000-000000000004");
    public static readonly Guid TuyenDung2AccountId = Guid.Parse("10000000-0000-0000-0000-000000000005");
    public static readonly Guid TuyenDung3AccountId = Guid.Parse("10000000-0000-0000-0000-000000000006");

    public static readonly Guid CompanyAId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    public static readonly Guid CompanyBId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    public static readonly Guid CompanyCId = Guid.Parse("20000000-0000-0000-0000-000000000003");

    public static readonly Guid JobA1Id = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid JobB1Id = Guid.Parse("30000000-0000-0000-0000-000000000002");

    public static readonly Guid UngVien1CvId = Guid.Parse("40000000-0000-0000-0000-000000000001");

    public static async Task SeedAsync(
        AppDbContext db,
        Func<string, string> hashPassword,
        string defaultDemoPassword,
        string adminPassword,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        await EnsureAccountAsync(db, AdminAccountId, "admin@example.com", "Quản trị viên F-Work",
            hashPassword(adminPassword), [RoleType.ADMIN], withProfile: false, now, ct);

        await EnsureAccountAsync(db, UngVien1AccountId, "ungvien1@example.com", "Nguyễn Văn Một",
            hashPassword(defaultDemoPassword), [RoleType.CANDIDATE], withProfile: true, now, ct);

        await EnsureAccountAsync(db, UngVien2AccountId, "ungvien2@example.com", "Trần Thị Hai",
            hashPassword(defaultDemoPassword), [RoleType.CANDIDATE], withProfile: true, now, ct);

        await EnsureAccountAsync(db, HaiVaiTroAccountId, "haivaitro@example.com", "Lê Hai Vai Trò",
            hashPassword(defaultDemoPassword), [RoleType.CANDIDATE, RoleType.RECRUITER], withProfile: true, now, ct);

        await EnsureAccountAsync(db, TuyenDung2AccountId, "tuyendung2@example.com", "Phạm Tuyển Dụng Hai",
            hashPassword(defaultDemoPassword), [RoleType.CANDIDATE, RoleType.RECRUITER], withProfile: true, now, ct);

        await EnsureAccountAsync(db, TuyenDung3AccountId, "tuyendung3@example.com", "Hoàng Tuyển Dụng Ba",
            hashPassword(defaultDemoPassword), [RoleType.CANDIDATE, RoleType.RECRUITER], withProfile: true, now, ct);

        await db.SaveChangesAsync(ct);

        await EnsureApprovedIdentityAsync(db, UngVien1AccountId, "TEST-000001", now, ct);
        await EnsureApprovedIdentityAsync(db, HaiVaiTroAccountId, "TEST-000002", now, ct);

        await EnsureCompanyAsync(db, CompanyAId, HaiVaiTroAccountId, "Sao Mai Tech", "MST-0001",
            "TP. Hồ Chí Minh", "https://example.com/sao-mai", "Doanh nghiệp công nghệ A (dữ liệu mẫu).",
            VerificationStatus.APPROVED, now, ct);

        await EnsureCompanyAsync(db, CompanyBId, TuyenDung2AccountId, "Bình Minh Software", "MST-0002",
            "Hà Nội", "https://example.com/binh-minh", "Doanh nghiệp công nghệ B (dữ liệu mẫu).",
            VerificationStatus.APPROVED, now, ct);

        await EnsureCompanyAsync(db, CompanyCId, TuyenDung3AccountId, "Cầu Vồng Digital", "MST-0003",
            "Đà Nẵng", "https://example.com/cau-vong", "Doanh nghiệp chờ duyệt (dữ liệu mẫu).",
            VerificationStatus.PENDING, now, ct);

        await db.SaveChangesAsync(ct);

        if (!await db.Cvs.AnyAsync(c => c.CvId == UngVien1CvId, ct))
        {
            db.Cvs.Add(new Cv
            {
                CvId = UngVien1CvId,
                AccountId = UngVien1AccountId,
                Name = "CV Frontend Mẫu",
                StorageKey = "seed-ungvien1-cv.pdf",
                FileSize = 1024,
                TextContent = "Nguyễn Văn Một. Kỹ năng: React, JavaScript, HTML, CSS. Dự án: Quản lý thư viện - làm phần giao diện bằng React.",
                UploadedAt = now
            });
        }

        if (!await db.Jobs.AnyAsync(j => j.JobId == JobA1Id, ct))
        {
            db.Jobs.Add(new Job
            {
                JobId = JobA1Id,
                CompanyId = CompanyAId,
                Title = "Frontend Intern (A1)",
                Description = "Tham gia phát triển giao diện web bằng React cùng nhóm sản phẩm.",
                Skills = ["React", "JavaScript", "Docker"],
                WorkSchedule = "Thứ 2 đến thứ 6, 8:30 đến 17:30",
                EmploymentType = EmploymentType.INTERNSHIP,
                WorkMode = WorkMode.HYBRID,
                Location = "TP. Hồ Chí Minh",
                IsSalaryNegotiable = false,
                SalaryMin = 4_000_000,
                SalaryMax = 6_000_000,
                Deadline = now.AddDays(30),
                Status = JobStatus.PUBLISHED,
                SubmittedAt = now.AddDays(-2),
                ReviewedByAccountId = AdminAccountId,
                ReviewedAt = now.AddDays(-1),
                CreatedAt = now.AddDays(-2),
                Requirements =
                [
                    new JobRequirement
                    {
                        JobRequirementId = Guid.Parse("31000000-0000-0000-0000-000000000001"),
                        JobId = JobA1Id,
                        Content = "Đã làm ít nhất một dự án React",
                        IsRequired = true,
                        SortOrder = 0
                    },
                    new JobRequirement
                    {
                        JobRequirementId = Guid.Parse("31000000-0000-0000-0000-000000000002"),
                        JobId = JobA1Id,
                        Content = "Biết dùng Docker",
                        IsRequired = true,
                        SortOrder = 1
                    }
                ]
            });
        }

        if (!await db.Jobs.AnyAsync(j => j.JobId == JobB1Id, ct))
        {
            db.Jobs.Add(new Job
            {
                JobId = JobB1Id,
                CompanyId = CompanyBId,
                Title = "Backend .NET Junior (B1)",
                Description = "Phát triển API bằng ASP.NET Core và PostgreSQL.",
                Skills = ["C#", ".NET", "PostgreSQL"],
                WorkSchedule = "Thứ 2 đến thứ 6, 9:00 đến 18:00",
                EmploymentType = EmploymentType.FULL_TIME,
                WorkMode = WorkMode.REMOTE,
                Location = null,
                IsSalaryNegotiable = true,
                SalaryMin = null,
                SalaryMax = null,
                Deadline = now.AddDays(45),
                Status = JobStatus.PUBLISHED,
                SubmittedAt = now.AddDays(-2),
                ReviewedByAccountId = AdminAccountId,
                ReviewedAt = now.AddDays(-1),
                CreatedAt = now.AddDays(-2),
                Requirements =
                [
                    new JobRequirement
                    {
                        JobRequirementId = Guid.Parse("32000000-0000-0000-0000-000000000001"),
                        JobId = JobB1Id,
                        Content = "Có kiến thức về ASP.NET Core Web API",
                        IsRequired = true,
                        SortOrder = 0
                    },
                    new JobRequirement
                    {
                        JobRequirementId = Guid.Parse("32000000-0000-0000-0000-000000000002"),
                        JobId = JobB1Id,
                        Content = "Biết làm việc với PostgreSQL hoặc SQL",
                        IsRequired = false,
                        SortOrder = 1
                    }
                ]
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task EnsureAccountAsync(
        AppDbContext db,
        Guid accountId,
        string email,
        string fullName,
        string passwordHash,
        RoleType[] roles,
        bool withProfile,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var account = await db.Accounts
            .Include(a => a.Roles)
            .Include(a => a.CandidateProfile)
            .FirstOrDefaultAsync(a => a.Email == normalizedEmail, ct);

        if (account is not null && account.AccountId != accountId)
        {
            throw new InvalidOperationException(
                "A demo email belongs to a different account. Use a separate database or turn off Seed:Enabled.");
        }

        if (account is null)
        {
            account = new Account
            {
                AccountId = accountId,
                Email = normalizedEmail,
                PasswordHash = passwordHash,
                FullName = fullName,
                FailedLoginCount = 0,
                CreatedAt = now
            };
            db.Accounts.Add(account);
        }

        foreach (var role in roles)
        {
            if (account.Roles.All(r => r.Role != role))
            {
                db.AccountRoles.Add(new AccountRole { AccountId = account.AccountId, Role = role });
            }
        }

        if (withProfile && account.CandidateProfile is null)
        {
            db.CandidateProfiles.Add(new CandidateProfile
            {
                AccountId = account.AccountId,
                Skills = accountId == UngVien1AccountId ? ["React", "JavaScript"] : [],
                Educations = accountId == UngVien1AccountId
                    ? JsonSerializer.Serialize(new[]
                    {
                        new { school = "Đại học Ví Dụ", major = "Kỹ thuật phần mềm", startDate = "2024-09-01", endDate = (string?)null }
                    })
                    : "[]",
                Experiences = "[]",
                Projects = "[]"
            });
        }
    }

    private static async Task EnsureApprovedIdentityAsync(
        AppDbContext db,
        Guid accountId,
        string documentNumber,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (await db.IdentityVerifications.AnyAsync(v => v.AccountId == accountId && v.Status == VerificationStatus.APPROVED, ct))
        {
            return;
        }

        db.IdentityVerifications.Add(new IdentityVerification
        {
            IdentityVerificationId = Guid.NewGuid(),
            AccountId = accountId,
            DocumentNumber = documentNumber,
            Status = VerificationStatus.APPROVED,
            SubmittedAt = now.AddDays(-5),
            ReviewedByAccountId = AdminAccountId,
            ReviewedAt = now.AddDays(-4)
        });
    }

    private static async Task EnsureCompanyAsync(
        AppDbContext db,
        Guid companyId,
        Guid ownerAccountId,
        string name,
        string taxCode,
        string address,
        string website,
        string description,
        VerificationStatus status,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (await db.Companies.AnyAsync(c => c.OwnerAccountId == ownerAccountId || c.TaxCode == taxCode, ct))
        {
            return;
        }

        db.Companies.Add(new Company
        {
            CompanyId = companyId,
            OwnerAccountId = ownerAccountId,
            Name = name,
            TaxCode = taxCode,
            Address = address,
            Website = website,
            Description = description,
            Status = status,
            SubmittedAt = now.AddDays(-3),
            ReviewedByAccountId = status == VerificationStatus.APPROVED ? AdminAccountId : null,
            ReviewedAt = status == VerificationStatus.APPROVED ? now.AddDays(-2) : null
        });
    }
}
