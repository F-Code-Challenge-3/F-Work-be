using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

public sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.ToTable("Job");
        builder.HasKey(x => x.JobId);

        builder.Property(x => x.JobId).HasColumnName("job_id").ValueGeneratedNever();
        builder.Property(x => x.CompanyId).HasColumnName("company_id").IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(5000);
        builder.Property(x => x.Skills).HasColumnName("skills").HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]").IsRequired();
        builder.Property(x => x.WorkSchedule).HasColumnName("work_schedule").HasMaxLength(200);
        builder.Property(x => x.EmploymentType).HasColumnName("employment_type").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.WorkMode).HasColumnName("work_mode").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Location).HasColumnName("location").HasMaxLength(200);
        builder.Property(x => x.IsSalaryNegotiable).HasColumnName("is_salary_negotiable").IsRequired();
        builder.Property(x => x.SalaryMin).HasColumnName("salary_min");
        builder.Property(x => x.SalaryMax).HasColumnName("salary_max");
        builder.Property(x => x.Deadline).HasColumnName("deadline");
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at");
        builder.Property(x => x.ReviewedByAccountId).HasColumnName("reviewed_by_account_id");
        builder.Property(x => x.ReviewedAt).HasColumnName("reviewed_at");
        builder.Property(x => x.RejectReason).HasColumnName("reject_reason").HasMaxLength(500);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => new { x.Status, x.ReviewedAt }).HasDatabaseName("ix_job_status_reviewed_at");
        builder.HasIndex(x => new { x.CompanyId, x.CreatedAt }).HasDatabaseName("ix_job_company_id_created_at");

        builder.HasOne(x => x.Company)
            .WithMany(x => x.Jobs)
            .HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ReviewedByAccount)
            .WithMany()
            .HasForeignKey(x => x.ReviewedByAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class JobRequirementConfiguration : IEntityTypeConfiguration<JobRequirement>
{
    public void Configure(EntityTypeBuilder<JobRequirement> builder)
    {
        builder.ToTable("JobRequirement");
        builder.HasKey(x => x.JobRequirementId);

        builder.Property(x => x.JobRequirementId).HasColumnName("job_requirement_id").ValueGeneratedNever();
        builder.Property(x => x.JobId).HasColumnName("job_id").IsRequired();
        builder.Property(x => x.Content).HasColumnName("content").HasMaxLength(300).IsRequired();
        builder.Property(x => x.IsRequired).HasColumnName("is_required").IsRequired();
        builder.Property(x => x.SortOrder).HasColumnName("sort_order").IsRequired();

        builder.HasOne(x => x.Job)
            .WithMany(x => x.Requirements)
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
