using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notification");
        builder.HasKey(x => x.NotificationId);

        builder.Property(x => x.NotificationId).HasColumnName("notification_id").ValueGeneratedNever();
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.JobId).HasColumnName("job_id");
        builder.Property(x => x.ApplicationId).HasColumnName("application_id");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.ReadAt).HasColumnName("read_at");

        builder.HasIndex(x => new { x.AccountId, x.CreatedAt }).HasDatabaseName("ix_notification_account_id_created_at");

        builder.HasOne(x => x.Account)
            .WithMany(x => x.Notifications)
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Job)
            .WithMany()
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.Application)
            .WithMany()
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class AiTaskConfiguration : IEntityTypeConfiguration<AiTask>
{
    public void Configure(EntityTypeBuilder<AiTask> builder)
    {
        builder.ToTable("AiTask");
        builder.HasKey(x => x.AiTaskId);

        builder.Property(x => x.AiTaskId).HasColumnName("ai_task_id").ValueGeneratedNever();
        builder.Property(x => x.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.ApplicationId).HasColumnName("application_id");
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.AttemptCount).HasColumnName("attempt_count").HasDefaultValue((short)0).IsRequired();
        builder.Property(x => x.RunAfter).HasColumnName("run_after").IsRequired();
        builder.Property(x => x.StartedAt).HasColumnName("started_at");
        builder.Property(x => x.ErrorCode).HasColumnName("error_code").HasMaxLength(50);
        builder.Property(x => x.Result).HasColumnName("result").HasColumnType("jsonb");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => new { x.ApplicationId, x.Type })
            .IsUnique()
            .HasDatabaseName("ux_ai_task_application_type");
        builder.HasIndex(x => new { x.Status, x.RunAfter }).HasDatabaseName("ix_ai_task_status_run_after");

        builder.HasOne(x => x.Application)
            .WithMany(x => x.AiTasks)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AccessLogConfiguration : IEntityTypeConfiguration<AccessLog>
{
    public void Configure(EntityTypeBuilder<AccessLog> builder)
    {
        builder.ToTable("AccessLog");
        builder.HasKey(x => x.AccessLogId);

        builder.Property(x => x.AccessLogId).HasColumnName("access_log_id").ValueGeneratedNever();
        builder.Property(x => x.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(x => x.ResourceType).HasColumnName("resource_type").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.ResourceId).HasColumnName("resource_id").IsRequired();
        builder.Property(x => x.AccessedAt).HasColumnName("accessed_at").IsRequired();

        builder.HasIndex(x => new { x.ResourceType, x.ResourceId }).HasDatabaseName("ix_access_log_resource");

        builder.HasOne(x => x.Account)
            .WithMany(x => x.AccessLogs)
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
