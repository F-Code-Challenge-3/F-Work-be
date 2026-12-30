using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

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
