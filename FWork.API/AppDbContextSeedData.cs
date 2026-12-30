using FluentValidation;
using FWork.Repository;
using FWork.Repository.Entities;
using FWork.Repository.Enum;
using FWork.Service.AuthService.Validator;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FWork.API;

/// <summary>Dữ liệu mẫu theo system-test/README.md. Chỉ chạy khi gõ lệnh seed trong README.md, không bao giờ tự chạy.</summary>
public static class AppDbContextSeedData
{
    /// <summary>Tạo Admin đầu tiên cho server thật (BR-002), không kèm dữ liệu mẫu. Đã có Admin thì không làm gì.</summary>
    public static async Task SeedFirstAdminAsync(AppDbContext db, string email, string password, CancellationToken ct = default)
    {
        const string fullName = "Quản trị viên";
        new RegisterRequestValidator().ValidateAndThrow(new() { FullName = fullName, Email = email, Password = password });
        if (await db.AccountRoles.AnyAsync(r => r.Role == RoleType.ADMIN, ct)) return;

        db.Accounts.Add(new Account
        {
            AccountId = Guid.NewGuid(),
            Email = email.ToLowerInvariant(),
            PasswordHash = new PasswordHasher<Account>().HashPassword(null!, password),
            FullName = fullName,
            CreatedAt = DateTime.UtcNow,
            Roles = [new AccountRole { Role = RoleType.ADMIN }],
        });
        await db.SaveChangesAsync(ct);
    }

    public static async Task SeedAsync(AppDbContext db, string password, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentOutOfRangeException.ThrowIfLessThan(password.Length, 8);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(password.Length, 100);

        // Mọi dòng được lưu cùng một lúc ở cuối hàm, nên có Admin nghĩa là đã có đủ.
        if (await db.Accounts.AnyAsync(a => a.Email == "admin@example.com", ct)) return;

        // AuthService phải dùng cùng lớp băm này thì mới đăng nhập được.
        var hasher = new PasswordHasher<Account>();
        var now = DateTime.UtcNow;
        var lastWeek = now.AddDays(-7);

        var admin = AddAccount("admin", "Quản trị viên", RoleType.ADMIN);
        var candidate1 = AddAccount("ungvien1", "Nguyễn Văn A", RoleType.CANDIDATE);
        AddAccount("ungvien2", "Trần Thị B", RoleType.CANDIDATE);
        var candidate3 = AddAccount("ungvien3", "Lê Văn C", RoleType.CANDIDATE);

        // Recruiter nào cũng đăng ký làm Candidate trước rồi mới mở thêm vai trò (BR-001).
        var both = AddAccount("haivaitro", "Phạm Thị D", RoleType.CANDIDATE, RoleType.RECRUITER);
        var recruiter2 = AddAccount("tuyendung2", "Hoàng Văn E", RoleType.CANDIDATE, RoleType.RECRUITER);
        var recruiter3 = AddAccount("tuyendung3", "Vũ Thị G", RoleType.CANDIDATE, RoleType.RECRUITER);
        both.CandidateProfile!.Skills = ["React"];

        db.AddRange(new[] { candidate1, candidate3, both }.Select((account, index) => new IdentityVerification
        {
            IdentityVerificationId = Guid.NewGuid(),
            Account = account,
            DocumentNumber = $"TEST-00000{index + 1}",
            Status = VerificationStatus.APPROVED,
            SubmittedAt = lastWeek,
            ReviewedByAccountId = admin.AccountId,
            ReviewedAt = lastWeek,
        }));

        var template = new FileInfo(Path.Combine(AppContext.BaseDirectory, "Demo", "Cv.pdf"));
        var storage = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "private-storage"));
        foreach (var account in new[] { candidate1, candidate3, both })
        {
            var key = $"demo-{account.AccountId:N}.pdf";
            template.CopyTo(Path.Combine(storage.FullName, key));
            account.Cvs.Add(new Cv
            {
                CvId = Guid.NewGuid(),
                Name = "CV Frontend",
                StorageKey = key,
                TextContent = "React, JavaScript, HTML and CSS. Library management portal.",
                FileSize = checked((int)template.Length),
                UploadedAt = lastWeek
            });
        }

        var companyA = NewCompany("A", "MST-0001", both);
        var companyB = NewCompany("B", "MST-0002", recruiter2);
        var companyC = NewCompany("C", "MST-0003", recruiter3);
        companyC.Status = VerificationStatus.PENDING;
        companyC.ReviewedByAccountId = null;
        companyC.ReviewedAt = null;

        var a1 = NewJob(companyA, "Backend Developer (A1)", JobStatus.PUBLISHED);
        a1.Skills = [".NET", "Docker"];
        a1.Requirements = [new() { JobRequirementId = Guid.NewGuid(), Content = "Biết dùng Docker", IsRequired = true, SortOrder = 0 }];
        a1.EmploymentType = EmploymentType.FULL_TIME;
        a1.WorkMode = WorkMode.ONSITE;
        a1.SalaryMin = 15_000_000;
        a1.SalaryMax = 25_000_000;

        var b2 = NewJob(companyB, "Frontend Intern (B2)", JobStatus.PUBLISHED);
        b2.WorkMode = WorkMode.REMOTE;
        b2.Location = null;
        b2.IsSalaryNegotiable = true;
        b2.SalaryMin = b2.SalaryMax = null;

        db.AddRange(
            companyA, companyB, companyC, a1, b2,
            NewJob(companyB, "Frontend Intern (B1)", JobStatus.PUBLISHED),
            NewJob(companyB, "Frontend Intern (B3)", JobStatus.DRAFT),
            NewJob(companyB, "Frontend Intern (B4)", JobStatus.PENDING_REVIEW),
            NewJob(companyB, "Frontend Intern (B5)", JobStatus.HIDDEN),
            NewJob(companyB, "Frontend Intern (B6)", JobStatus.PUBLISHED, daysLeft: -1));

        await db.SaveChangesAsync(ct);

        Account AddAccount(string name, string fullName, params RoleType[] roles) => db.Add(new Account
        {
            AccountId = Guid.NewGuid(),
            Email = $"{name}@example.com",
            PasswordHash = hasher.HashPassword(null!, password),
            FullName = fullName,
            CreatedAt = lastWeek,
            Roles = [.. roles.Select(role => new AccountRole { Role = role })],
            CandidateProfile = roles.Contains(RoleType.CANDIDATE) ? new() : null,
        }).Entity;

        Company NewCompany(string code, string taxCode, Account owner) => new()
        {
            CompanyId = Guid.NewGuid(),
            OwnerAccount = owner,
            Name = $"Công ty Ví Dụ {code}",
            TaxCode = taxCode,
            Address = "TP. Hồ Chí Minh",
            Website = "https://example.com",
            Description = "Doanh nghiệp mẫu để thử hệ thống.",
            Status = VerificationStatus.APPROVED,
            SubmittedAt = lastWeek,
            ReviewedByAccountId = admin.AccountId,
            ReviewedAt = lastWeek,
        };

        Job NewJob(Company company, string title, JobStatus status, int daysLeft = 60)
        {
            var isReviewed = status is not (JobStatus.DRAFT or JobStatus.PENDING_REVIEW);
            return new()
            {
                JobId = Guid.NewGuid(),
                Company = company,
                Title = title,
                Description = "Tin mẫu để thử hệ thống, không phải tin tuyển dụng thật.",
                Skills = ["React"],
                Requirements = [new() { JobRequirementId = Guid.NewGuid(), Content = "Đã làm ít nhất một dự án React", IsRequired = true, SortOrder = 0 }],
                WorkSchedule = "Thứ 2 đến thứ 6, 8:30 đến 17:30",
                EmploymentType = EmploymentType.INTERNSHIP,
                WorkMode = WorkMode.HYBRID,
                Location = "TP. Hồ Chí Minh",
                SalaryMin = 4_000_000,
                SalaryMax = 6_000_000,
                Deadline = now.Date.AddDays(daysLeft).AddHours(17).AddSeconds(-1), // 23:59:59 giờ Việt Nam
                Status = status,
                SubmittedAt = status == JobStatus.DRAFT ? null : lastWeek,
                ReviewedByAccountId = isReviewed ? admin.AccountId : null,
                ReviewedAt = isReviewed ? lastWeek : null,
                CreatedAt = lastWeek,
            };
        }
    }
}
