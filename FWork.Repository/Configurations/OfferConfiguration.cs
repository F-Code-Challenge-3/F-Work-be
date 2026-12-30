using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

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
