using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

public sealed class CvConfiguration : IEntityTypeConfiguration<Cv>
{
    public void Configure(EntityTypeBuilder<Cv> builder)
    {
        builder.ToTable("Cv");
        builder.HasKey(x => x.CvId);

        builder.Property(x => x.CvId).HasColumnName("cv_id").ValueGeneratedNever();
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.Property(x => x.StorageKey).HasColumnName("storage_key").HasMaxLength(100).IsRequired();
        builder.Property(x => x.FileSize).HasColumnName("file_size").IsRequired();
        builder.Property(x => x.TextContent).HasColumnName("text_content");
        builder.Property(x => x.UploadedAt).HasColumnName("uploaded_at").IsRequired();
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");

        builder.HasOne(x => x.Account)
            .WithMany(x => x.Cvs)
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ApplicationConfiguration : IEntityTypeConfiguration<Application>
{
    public void Configure(EntityTypeBuilder<Application> builder)
    {
        builder.ToTable("Application");
        builder.HasKey(x => x.ApplicationId);

        builder.Property(x => x.ApplicationId).HasColumnName("application_id").ValueGeneratedNever();
        builder.Property(x => x.JobId).HasColumnName("job_id").IsRequired();
        builder.Property(x => x.CandidateAccountId).HasColumnName("candidate_account_id").IsRequired();
        builder.Property(x => x.CvId).HasColumnName("cv_id");
        builder.Property(x => x.CoverLetter).HasColumnName("cover_letter").HasMaxLength(5000);
        builder.Property(x => x.IsAiAllowed).HasColumnName("is_ai_allowed").IsRequired();
        builder.Property(x => x.AiConsentVersion).HasColumnName("ai_consent_version").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.InternalNote).HasColumnName("internal_note").HasMaxLength(2000);
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").IsRequired();
        builder.Property(x => x.StatusChangedAt).HasColumnName("status_changed_at").IsRequired();

        builder.HasIndex(x => new { x.JobId, x.CandidateAccountId })
            .IsUnique()
            .HasFilter("status <> 'WITHDRAWN'")
            .HasDatabaseName("ux_application_job_candidate_active");
        builder.HasIndex(x => new { x.JobId, x.SubmittedAt }).HasDatabaseName("ix_application_job_id_submitted_at");
        builder.HasIndex(x => new { x.CandidateAccountId, x.SubmittedAt }).HasDatabaseName("ix_application_candidate_submitted_at");

        builder.HasOne(x => x.Job)
            .WithMany(x => x.Applications)
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CandidateAccount)
            .WithMany(x => x.Applications)
            .HasForeignKey(x => x.CandidateAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Cv)
            .WithMany(x => x.Applications)
            .HasForeignKey(x => x.CvId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class ApplicationStatusHistoryConfiguration : IEntityTypeConfiguration<ApplicationStatusHistory>
{
    public void Configure(EntityTypeBuilder<ApplicationStatusHistory> builder)
    {
        builder.ToTable("ApplicationStatusHistory");
        builder.HasKey(x => new { x.ApplicationId, x.ToStatus });

        builder.Property(x => x.ApplicationId).HasColumnName("application_id");
        builder.Property(x => x.ToStatus).HasColumnName("to_status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.FromStatus).HasColumnName("from_status").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ChangedByAccountId).HasColumnName("changed_by_account_id").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500);
        builder.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();

        builder.HasOne(x => x.Application)
            .WithMany(x => x.StatusHistory)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ChangedByAccount)
            .WithMany()
            .HasForeignKey(x => x.ChangedByAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InterviewConfiguration : IEntityTypeConfiguration<Interview>
{
    public void Configure(EntityTypeBuilder<Interview> builder)
    {
        builder.ToTable("Interview");
        builder.HasKey(x => x.InterviewId);

        builder.Property(x => x.InterviewId).HasColumnName("interview_id").ValueGeneratedNever();
        builder.Property(x => x.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(x => x.StartsAt).HasColumnName("starts_at").IsRequired();
        builder.Property(x => x.Mode).HasColumnName("mode").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Location).HasColumnName("location").HasMaxLength(300).IsRequired();
        builder.Property(x => x.Note).HasColumnName("note").HasMaxLength(1000);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.RescheduleReason).HasColumnName("reschedule_reason").HasMaxLength(500);
        builder.Property(x => x.Feedback).HasColumnName("feedback").HasMaxLength(2000);

        builder.HasOne(x => x.Application)
            .WithMany(x => x.Interviews)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        builder.ToTable("Offer");
        builder.HasKey(x => x.ApplicationId);

        builder.Property(x => x.ApplicationId).HasColumnName("application_id");
        builder.Property(x => x.Salary).HasColumnName("salary").IsRequired();
        builder.Property(x => x.StartDate).HasColumnName("start_date").IsRequired();
        builder.Property(x => x.RespondBy).HasColumnName("respond_by").IsRequired();
        builder.Property(x => x.Message).HasColumnName("message").HasMaxLength(1000);
        builder.Property(x => x.OverdueNotifiedAt).HasColumnName("overdue_notified_at");

        builder.HasOne(x => x.Application)
            .WithOne(x => x.Offer)
            .HasForeignKey<Offer>(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
