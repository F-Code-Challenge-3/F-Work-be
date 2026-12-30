using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

public sealed class IdentityVerificationConfiguration : IEntityTypeConfiguration<IdentityVerification>
{
    public void Configure(EntityTypeBuilder<IdentityVerification> builder)
    {
        builder.ToTable("IdentityVerification", t =>
            t.HasCheckConstraint("ck_identity_verification_document_prefix", "document_number LIKE 'TEST-%'"));
        builder.HasKey(x => x.IdentityVerificationId);

        builder.Property(x => x.IdentityVerificationId).HasColumnName("identity_verification_id").ValueGeneratedNever();
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.DocumentNumber).HasColumnName("document_number").HasMaxLength(30).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").IsRequired();
        builder.Property(x => x.ReviewedByAccountId).HasColumnName("reviewed_by_account_id");
        builder.Property(x => x.ReviewedAt).HasColumnName("reviewed_at");
        builder.Property(x => x.RejectReason).HasColumnName("reject_reason").HasMaxLength(500);

        builder.HasIndex(x => x.AccountId)
            .IsUnique()
            .HasFilter("status IN ('PENDING', 'APPROVED')")
            .HasDatabaseName("ux_identity_verification_active_account");
        builder.HasIndex(x => new { x.Status, x.SubmittedAt }).HasDatabaseName("ix_identity_verification_status_submitted_at");

        builder.HasOne(x => x.Account)
            .WithMany(x => x.IdentityVerifications)
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ReviewedByAccount)
            .WithMany()
            .HasForeignKey(x => x.ReviewedByAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
