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
