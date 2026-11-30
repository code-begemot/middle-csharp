using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MiddleCsharp.Bookings.Domain.Entities;

namespace MiddleCsharp.Bookings.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");

        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id)
            .HasColumnName("id")
            .UseIdentityColumn();

        builder.Property(message => message.Topic)
            .HasColumnName("topic")
            .IsRequired()
            .HasMaxLength(OutboxMessage.TopicMaxLength);

        builder.Property(message => message.Key)
            .HasColumnName("key")
            .IsRequired()
            .HasMaxLength(OutboxMessage.KeyMaxLength);

        builder.Property(message => message.Payload)
            .HasColumnName("payload")
            .IsRequired();

        builder.Property(message => message.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired()
            .HasColumnType("timestamp with time zone");

        builder.Property(message => message.PublishedAt)
            .HasColumnName("published_at")
            .HasColumnType("timestamp with time zone");

        // Only unpublished rows are read, and they are published in insertion order.
        builder.HasIndex(message => message.Id)
            .HasDatabaseName("ix_outbox_messages_pending")
            .HasFilter("\"published_at\" IS NULL");
    }
}
