using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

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

        // BR-020: xóa CV còn hồ sơ trỏ tới phải bị chặn. Restrict chưa đủ, vì EF vẫn tự gỡ cv_id của hồ sơ đang nạp cùng.
        builder.HasOne(x => x.Cv)
            .WithMany(x => x.Applications)
            .HasForeignKey(x => x.CvId)
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}
