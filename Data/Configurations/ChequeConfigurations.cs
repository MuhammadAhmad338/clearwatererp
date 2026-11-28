using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClearwaterERP.Api.Data.Configurations;

public class ChequeConfiguration : IEntityTypeConfiguration<Cheque>
{
    public void Configure(EntityTypeBuilder<Cheque> builder)
    {
        builder.Property(c => c.Number).HasMaxLength(30);
        builder.Property(c => c.Direction).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.ChequeNumber).HasMaxLength(30);
        builder.Property(c => c.BankName).HasMaxLength(100);
        builder.Property(c => c.BranchName).HasMaxLength(100);
        builder.Property(c => c.Amount).AsMoney();
        builder.Property(c => c.DepositAccount).HasMaxLength(150);
        builder.Property(c => c.BounceReason).HasMaxLength(500);
        builder.Property(c => c.CancelReason).HasMaxLength(500);
        builder.Property(c => c.Note).HasMaxLength(500);

        builder.HasIndex(c => new { c.TenantId, c.Number }).IsUnique();
        builder.HasIndex(c => new { c.TenantId, c.Direction, c.Status, c.ChequeDate });
        builder.HasIndex(c => new { c.TenantId, c.PartyId });
        builder.HasIndex(c => new { c.TenantId, c.ChequeNumber });
        builder.HasIndex(c => c.PaymentId).IsUnique();

        builder.ToTable(t => t.HasCheckConstraint("ck_cheques_amount_positive", "amount > 0"));

        builder.HasOne(c => c.Party).WithMany().HasForeignKey(c => c.PartyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(c => c.Payment).WithMany().HasForeignKey(c => c.PaymentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChequeEventConfiguration : IEntityTypeConfiguration<ChequeEvent>
{
    public void Configure(EntityTypeBuilder<ChequeEvent> builder)
    {
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Note).HasMaxLength(500);

        builder.HasIndex(e => new { e.TenantId, e.ChequeId });

        builder.HasOne(e => e.Cheque).WithMany(c => c.Events).HasForeignKey(e => e.ChequeId).OnDelete(DeleteBehavior.Cascade);
    }
}
