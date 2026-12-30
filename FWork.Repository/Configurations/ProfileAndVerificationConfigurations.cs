using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

public sealed class CandidateProfileConfiguration : IEntityTypeConfiguration<CandidateProfile>
{
    public void Configure(EntityTypeBuilder<CandidateProfile> builder)
    {
        builder.ToTable("CandidateProfile");
        builder.HasKey(x => x.AccountId);

        builder.Property(x => x.AccountId).HasColumnName("account_id");
        builder.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(11);
        builder.Property(x => x.About).HasColumnName("about").HasMaxLength(2000);
        builder.Property(x => x.Skills).HasColumnName("skills").HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]").IsRequired();
        builder.Property(x => x.Educations).HasColumnName("educations").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").IsRequired();
        builder.Property(x => x.Experiences).HasColumnName("experiences").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").IsRequired();
        builder.Property(x => x.Projects).HasColumnName("projects").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").IsRequired();

        builder.HasOne(x => x.Account)
            .WithOne(x => x.CandidateProfile)
            .HasForeignKey<CandidateProfile>(x => x.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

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

public sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Company");
        builder.HasKey(x => x.CompanyId);

        builder.Property(x => x.CompanyId).HasColumnName("company_id").ValueGeneratedNever();
        builder.Property(x => x.OwnerAccountId).HasColumnName("owner_account_id").IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.TaxCode).HasColumnName("tax_code").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Address).HasColumnName("address").HasMaxLength(300).IsRequired();
        builder.Property(x => x.Website).HasColumnName("website").HasMaxLength(300);
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(2000);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").IsRequired();
        builder.Property(x => x.ReviewedByAccountId).HasColumnName("reviewed_by_account_id");
        builder.Property(x => x.ReviewedAt).HasColumnName("reviewed_at");
        builder.Property(x => x.RejectReason).HasColumnName("reject_reason").HasMaxLength(500);

        builder.HasIndex(x => x.OwnerAccountId).IsUnique().HasDatabaseName("ux_company_owner_account_id");
        builder.HasIndex(x => x.TaxCode).IsUnique().HasDatabaseName("ux_company_tax_code");
        builder.HasIndex(x => new { x.Status, x.SubmittedAt }).HasDatabaseName("ix_company_status_submitted_at");

        builder.HasOne(x => x.OwnerAccount)
            .WithOne(x => x.Company)
            .HasForeignKey<Company>(x => x.OwnerAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ReviewedByAccount)
            .WithMany()
            .HasForeignKey(x => x.ReviewedByAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
