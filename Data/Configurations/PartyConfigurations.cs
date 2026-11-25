using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClearwaterERP.Api.Data.Configurations;

public class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> builder)
    {
        builder.Property(p => p.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Code).HasMaxLength(30);
        builder.Property(p => p.Name).HasMaxLength(200);
        builder.Property(p => p.ContactPerson).HasMaxLength(200);
        builder.Property(p => p.Phone).HasMaxLength(30);
        builder.Property(p => p.Email).HasMaxLength(256);
        builder.Property(p => p.Address).HasMaxLength(500);
        builder.Property(p => p.TaxNumber).HasMaxLength(50);
        builder.Property(p => p.CreditLimit).HasPrecision(18, 2);
        builder.Property(p => p.Notes).HasMaxLength(2000);

        builder.HasIndex(p => new { p.TenantId, p.Type, p.Code }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.Type, p.Name });
    }
}

public class PartyLedgerEntryConfiguration : IEntityTypeConfiguration<PartyLedgerEntry>
{
    public void Configure(EntityTypeBuilder<PartyLedgerEntry> builder)
    {
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Debit).AsMoney();
        builder.Property(e => e.Credit).AsMoney();
        builder.Property(e => e.ReferenceType).HasMaxLength(50);
        builder.Property(e => e.ReferenceNumber).HasMaxLength(50);
        builder.Property(e => e.Description).HasMaxLength(500);

        builder.HasIndex(e => new { e.TenantId, e.PartyId, e.EntryDate });
        builder.HasIndex(e => new { e.TenantId, e.ReferenceType, e.ReferenceId });

        // Exactly one side holds a positive amount.
        builder.ToTable(t => t.HasCheckConstraint("ck_party_ledger_entries_one_side",
            "debit >= 0 AND credit >= 0 AND (debit = 0 OR credit = 0) AND debit + credit > 0"));

        builder.HasOne(e => e.Party).WithMany().HasForeignKey(e => e.PartyId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.Property(p => p.Number).HasMaxLength(30);
        builder.Property(p => p.Amount).AsMoney();
        builder.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Reference).HasMaxLength(100);
        builder.Property(p => p.Note).HasMaxLength(500);
        builder.Property(p => p.VoidReason).HasMaxLength(500);

        builder.HasIndex(p => new { p.TenantId, p.Number }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.PartyId, p.PaymentDate });
        builder.ToTable(t => t.HasCheckConstraint("ck_payments_amount_positive", "amount > 0"));

        builder.HasOne(p => p.Party).WithMany().HasForeignKey(p => p.PartyId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(50);
        // NumberingService's upsert relies on this exact unique index (ON CONFLICT).
        builder.HasIndex(s => new { s.TenantId, s.Name }).IsUnique();
    }
}
