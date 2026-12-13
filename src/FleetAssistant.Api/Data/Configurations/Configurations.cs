using FleetAssistant.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FleetAssistant.Api.Data.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Email).HasMaxLength(150).IsRequired();
        b.HasIndex(x => x.Email).IsUnique();
        b.Property(x => x.PasswordHash).HasMaxLength(255).IsRequired();
        b.Property(x => x.Role).HasMaxLength(20).IsRequired();
    }
}

public class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> b)
    {
        b.Property(x => x.VehicleNo).HasMaxLength(20).IsRequired();
        b.HasIndex(x => x.VehicleNo).IsUnique();
        b.Property(x => x.Type).HasMaxLength(30).IsRequired();
        b.Property(x => x.CapacityTons).HasPrecision(6, 2);
        b.Property(x => x.IsActive).HasDefaultValue(true);
    }
}

public class TripConfiguration : IEntityTypeConfiguration<Trip>
{
    public void Configure(EntityTypeBuilder<Trip> b)
    {
        b.Property(x => x.LrNo).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.LrNo).IsUnique();
        b.Property(x => x.FromCity).HasMaxLength(60).IsRequired();
        b.Property(x => x.ToCity).HasMaxLength(60).IsRequired();
        b.Property(x => x.DistanceKm).HasPrecision(8, 2);
        b.HasOne(x => x.Vehicle).WithMany(v => v.Trips).HasForeignKey(x => x.VehicleId);
        b.HasIndex(x => new { x.VehicleId, x.StartDate });
        b.ToTable(t => t.HasCheckConstraint("CK_Trips_DistanceKm", "DistanceKm > 0"));
    }
}

public class FuelEntryConfiguration : IEntityTypeConfiguration<FuelEntry>
{
    public void Configure(EntityTypeBuilder<FuelEntry> b)
    {
        b.Property(x => x.PumpName).HasMaxLength(60).IsRequired();
        b.Property(x => x.Litres).HasPrecision(10, 2);
        b.Property(x => x.Amount).HasPrecision(10, 2);
        b.HasOne(x => x.Vehicle).WithMany(v => v.FuelEntries).HasForeignKey(x => x.VehicleId);
        b.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.VehicleId, x.EntryDate });
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_FuelEntries_Litres", "Litres > 0");
            t.HasCheckConstraint("CK_FuelEntries_Amount", "Amount > 0");
        });
    }
}

public class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> b)
    {
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
    }
}

public class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> b)
    {
        b.Property(x => x.Role).HasMaxLength(20).IsRequired();
        b.Property(x => x.Content).HasColumnType("longtext").IsRequired();
        b.Property(x => x.Sources).HasColumnType("longtext");
        b.Property(x => x.ToolCalls).HasColumnType("longtext");
        b.HasOne(x => x.Conversation).WithMany(c => c.Messages)
            .HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> b)
    {
        b.Property(x => x.FileName).HasMaxLength(200).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        b.Property(x => x.Content).HasColumnType("longblob");
        b.HasOne(x => x.UploadedBy).WithMany().HasForeignKey(x => x.UploadedByUserId);
    }
}

public class DocumentChunkConfiguration : IEntityTypeConfiguration<DocumentChunk>
{
    public void Configure(EntityTypeBuilder<DocumentChunk> b)
    {
        b.Property(x => x.Text).HasColumnType("longtext").IsRequired();
        b.Property(x => x.Embedding).HasColumnType("longtext").IsRequired();
        b.HasOne(x => x.Document).WithMany(d => d.Chunks)
            .HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.DocumentId, x.ChunkIndex }).IsUnique();
    }
}

public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> b)
    {
        b.Property(x => x.Month).HasMaxLength(7).IsRequired();
        b.Property(x => x.Content).HasColumnType("longtext").IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId);
        b.HasIndex(x => x.Month);
    }
}
