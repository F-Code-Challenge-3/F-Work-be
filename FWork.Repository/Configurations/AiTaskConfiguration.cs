using FWork.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FWork.Repository.Configurations;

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
