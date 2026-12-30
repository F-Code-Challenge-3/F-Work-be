using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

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
