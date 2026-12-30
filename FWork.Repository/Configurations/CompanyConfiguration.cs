using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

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
