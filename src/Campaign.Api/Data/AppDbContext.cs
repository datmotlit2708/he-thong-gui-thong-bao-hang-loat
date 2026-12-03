using Campaign.Api.Models;
using Microsoft.EntityFrameworkCore;
using CampaignModel = Campaign.Api.Models.Campaign;

namespace Campaign.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : DbContext(options)
{
    public DbSet<CampaignModel> Campaigns => Set<CampaignModel>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CampaignModel>()
            .HasMany(campaign => campaign.Deliveries)
            .WithOne()
            .HasForeignKey(delivery => delivery.CampaignId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}