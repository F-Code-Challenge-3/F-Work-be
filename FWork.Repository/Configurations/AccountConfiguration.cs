using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

public sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("Account", t => t.HasCheckConstraint("ck_account_email_lower", "email = lower(email)"));
        builder.HasKey(x => x.AccountId);

        builder.Property(x => x.AccountId).HasColumnName("account_id").ValueGeneratedNever();
        builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        builder.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(200).IsRequired();
        builder.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(100).IsRequired();
        builder.Property(x => x.FailedLoginCount).HasColumnName("failed_login_count").HasDefaultValue((short)0).IsRequired();
        builder.Property(x => x.LoginLockedUntil).HasColumnName("login_locked_until");
        builder.Property(x => x.LockedAt).HasColumnName("locked_at");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => x.Email).IsUnique().HasDatabaseName("ux_account_email");
    }
}
