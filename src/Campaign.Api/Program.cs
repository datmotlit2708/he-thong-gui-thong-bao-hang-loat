using Campaign.Api.Services;
using Notification.Contracts;
using Campaign.Api.Data;
using Campaign.Api.Models;
using Microsoft.EntityFrameworkCore;
using CampaignModel = Campaign.Api.Models.Campaign;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<RabbitMqPublisher>();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(
        builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Thiếu DefaultConnection.")));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.MapPost("/campaigns", async (CreateCampaignRequest request, AppDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) ||
        string.IsNullOrWhiteSpace(request.Subject) ||
        string.IsNullOrWhiteSpace(request.Message) ||
        request.Recipients is null ||
        request.Recipients.Count == 0)
    {
        return Results.BadRequest(
            "Cần nhập tên, tiêu đề, nội dung và ít nhất một người nhận.");
    }

    var campaign = new CampaignModel
    {
        Name = request.Name,
        Subject = request.Subject,
        Message = request.Message,
        Deliveries = request.Recipients
            .Select(recipient => new Delivery { Recipient = recipient })
            .ToList()
    };

    foreach (var delivery in campaign.Deliveries)
    {
        delivery.CampaignId = campaign.Id;
    }

    db.Campaigns.Add(campaign);
    await db.SaveChangesAsync();

    return Results.Created($"/campaigns/{campaign.Id}", new
    {
        campaign.Id,
        campaign.Name,
        DeliveryCount = campaign.Deliveries.Count
    });
});

app.MapGet("/campaigns", async (AppDbContext db) =>
    await db.Campaigns
        .Include(campaign => campaign.Deliveries)
        .ToListAsync());
app.MapGet("/campaigns/{id:guid}", async (Guid id, AppDbContext db) =>
{
    var campaign = await db.Campaigns
        .Include(item => item.Deliveries)
        .FirstOrDefaultAsync(item => item.Id == id);

    if (campaign is null)
    {
        return Results.NotFound();
    }

    return Results.Ok(new
    {
        campaign.Id,
        campaign.Name,
        campaign.Subject,
        campaign.Message,
        campaign.CreatedAtUtc,
        Pending = campaign.Deliveries.Count(d => d.Status == DeliveryStatus.Pending),
        Sent = campaign.Deliveries.Count(d => d.Status == DeliveryStatus.Sent),
        Failed = campaign.Deliveries.Count(d => d.Status == DeliveryStatus.Failed)
    });
});
app.MapGet("/campaigns/{id:guid}/deliveries", async (Guid id, AppDbContext db) =>
{
    var campaignExists = await db.Campaigns.AnyAsync(campaign => campaign.Id == id);

    if (!campaignExists)
    {
        return Results.NotFound();
    }

    var deliveries = await db.Deliveries
        .Where(delivery => delivery.CampaignId == id)
        .OrderBy(delivery => delivery.CreatedAtUtc)
        .ToListAsync();

    return Results.Ok(deliveries);
});
app.MapPost("/campaigns/{id:guid}/start", async (
    Guid id,
    AppDbContext db,
    RabbitMqPublisher publisher) =>
{
    var campaign = await db.Campaigns
        .Include(item => item.Deliveries)
        .FirstOrDefaultAsync(item => item.Id == id);

    if (campaign is null)
    {
        return Results.NotFound();
    }

    var pendingDeliveries = campaign.Deliveries
        .Where(delivery => delivery.Status == DeliveryStatus.Pending)
        .ToList();

    foreach (var delivery in pendingDeliveries)
    {
        var job = new SendNotificationJob(
            delivery.Id,
            campaign.Id,
            delivery.Recipient,
            campaign.Subject,
            campaign.Message);

        await publisher.PublishAsync(job);
    }

    return Results.Accepted($"/campaigns/{campaign.Id}", new
    {
        campaign.Id,
        QueuedCount = pendingDeliveries.Count
    });
});
app.MapPost("/internal/deliveries/{id:guid}/result", async (
    Guid id,
    DeliveryResultRequest request,
    AppDbContext db) =>
{
    var delivery = await db.Deliveries.FindAsync(id);

    if (delivery is null)
    {
        return Results.NotFound();
    }

    delivery.Status = request.Success
        ? DeliveryStatus.Sent
        : DeliveryStatus.Failed;
    delivery.Error = request.Error;

    await db.SaveChangesAsync();

    return Results.Ok(new
    {
        delivery.Id,
        delivery.Status,
        delivery.Error
    });
});
app.MapPost("/campaigns/{id:guid}/retry-failed", async (
    Guid id,
    AppDbContext db,
    RabbitMqPublisher publisher) =>
{
    var campaign = await db.Campaigns
        .Include(item => item.Deliveries)
        .FirstOrDefaultAsync(item => item.Id == id);

    if (campaign is null)
    {
        return Results.NotFound();
    }

    var failedDeliveries = campaign.Deliveries
        .Where(delivery => delivery.Status == DeliveryStatus.Failed)
        .ToList();

    foreach (var delivery in failedDeliveries)
    {
        delivery.Status = DeliveryStatus.Pending;
        delivery.Error = null;
    }

    await db.SaveChangesAsync();

    foreach (var delivery in failedDeliveries)
    {
        var job = new SendNotificationJob(
            delivery.Id,
            campaign.Id,
            delivery.Recipient,
            campaign.Subject,
            campaign.Message);

        await publisher.PublishAsync(job);
    }

    return Results.Accepted($"/campaigns/{campaign.Id}", new
    {
        campaign.Id,
        RetriedCount = failedDeliveries.Count
    });
});
app.Run();

public record CreateCampaignRequest(
    string Name,
    string Subject,
    string Message,
    List<string> Recipients);
public record DeliveryResultRequest(bool Success, string? Error);