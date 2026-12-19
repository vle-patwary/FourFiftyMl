using FourFiftyMl.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using FourFiftyMl.Services;

namespace FourFiftyMl.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<Area> Areas => Set<Area>();
    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<BloodRequest> BloodRequests => Set<BloodRequest>();
    public DbSet<DonorAlert> DonorAlerts => Set<DonorAlert>();
    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<SmsLog> SmsLogs => Set<SmsLog>();

    public DbSet<HospitalFare> HospitalFares => Set<HospitalFare>();

    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<PushKey> PushKeys => Set<PushKey>();

    protected override void OnModelCreating(Microsoft.EntityFrameworkCore.ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<HospitalFare>().HasOne(f => f.Hospital).WithMany()
            .HasForeignKey(f => f.HospitalId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PushSubscription>().HasIndex(s => s.Endpoint).IsUnique();
        // Relationships follow EF conventions:
        //  - Area / Hospital links are optional (nullable FK), so deleting an area never deletes donors or requests.
        //  - DonorAlert and Donation cascade from their donor; DonorAlert cascades from its request.
        // This keeps SQL Server free of multiple cascade paths.
    }
}