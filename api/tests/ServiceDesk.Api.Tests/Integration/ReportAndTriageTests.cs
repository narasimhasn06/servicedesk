using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Npgsql;
using ServiceDesk.Api.Contracts;
using ServiceDesk.Api.Data;
using ServiceDesk.Api.Infrastructure;
using ServiceDesk.Api.Models;

namespace ServiceDesk.Api.Tests.Integration;

[Collection(DatabaseCollection.Name)]
public class ReportAndTriageTests(PostgresApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Daily_report_counts_india_days_not_utc_days()
    {
        // 9 and 10 March 2020 are used by this test only. 18:30 UTC on the 9th = midnight IST on the 10th.
        var customer = await AddCustomerAsync();
        await Db(async db =>
        {
            db.Leads.Add(new Lead { CustomerId = customer.Id, Message = "Late evening", Source = "it-before-midnight", CreatedAt = Utc(2020, 3, 9, 18, 29, 59) });
            db.Leads.Add(new Lead { CustomerId = customer.Id, Message = "Just after midnight", Source = "it-after-midnight", CreatedAt = Utc(2020, 3, 9, 18, 30) });
            return await db.SaveChangesAsync();
        });
        await AddBookingAsync(customer.Id, 2000m, PaymentStatus.Paid, createdAt: Utc(2020, 3, 10, 5, 0));
        await AddBookingAsync(customer.Id, 500m, PaymentStatus.Pending, createdAt: Utc(2020, 3, 10, 6, 0));
        var client = Client();

        var ninth = await client.GetFromJsonAsync<DailyReport>("/api/reports/daily?date=2020-03-09");
        var tenth = await client.GetFromJsonAsync<DailyReport>("/api/reports/daily?date=2020-03-10");

        Assert.Equal(1, ninth!.NewLeads);
        Assert.Equal(1, ninth.LeadsBySource["it-before-midnight"]);
        Assert.Equal(1, tenth!.NewLeads);
        Assert.Equal(1, tenth.LeadsBySource["it-after-midnight"]);
        Assert.Equal((2, 1, 2000m, 500m), (tenth.NewBookings, tenth.PaidBookings, tenth.Revenue, tenth.PendingAmount));
        Assert.Equal("Asia/Kolkata", tenth.TimeZone);
    }

    [Fact]
    public async Task Top_customers_are_ranked_by_paid_revenue_with_today_excluded()
    {
        var yesterdayNoon = IndiaTime.DayToUtcRange(IndiaTime.Today().AddDays(-1)).FromUtc.AddHours(12);
        var first = await AddCustomerAsync(name: "Top A");    // lower id: wins the tie
        var second = await AddCustomerAsync(name: "Top B");
        var today = await AddCustomerAsync(name: "Today only");
        await AddBookingAsync(first.Id, 5_000_000m, PaymentStatus.Paid, startsAt: yesterdayNoon);
        await AddBookingAsync(first.Id, 4_000_001m, PaymentStatus.Paid, startsAt: yesterdayNoon.AddHours(-1));
        await AddBookingAsync(second.Id, 9_000_001m, PaymentStatus.Paid, startsAt: yesterdayNoon);
        await AddBookingAsync(second.Id, 7_000_000m, PaymentStatus.Pending, startsAt: yesterdayNoon);   // not paid: ignored
        await AddBookingAsync(today.Id, 50_000_000m, PaymentStatus.Paid, startsAt: DateTime.UtcNow);  // today: excluded

        var top = await Client().GetFromJsonAsync<List<TopCustomer>>("/api/reports/top-customers?days=30&limit=50");

        Assert.Equal(first.Id, top![0].CustomerId);
        Assert.Equal((9_000_001m, 2), (top[0].Revenue, top[0].PaidBookings));
        Assert.Equal(second.Id, top[1].CustomerId);
        Assert.Equal((9_000_001m, 1), (top[1].Revenue, top[1].PaidBookings));
        Assert.DoesNotContain(top, t => t.CustomerId == today.Id);
    }

    [Fact]
    public async Task Triage_saves_the_suggestion_on_the_lead_and_logs_each_attempt()
    {
        var customer = await AddCustomerAsync();
        var lead = await Db(async db =>
        {
            var l = new Lead { CustomerId = customer.Id, Message = "I want to start career coaching next week. Call +91 98765 43210." };
            db.Leads.Add(l);
            await db.SaveChangesAsync();
            return l;
        });

        var response = await Client().PostAsync($"/api/leads/{lead.Id}/triage", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await Db(db => db.Leads.SingleAsync(l => l.Id == lead.Id));
        Assert.Equal((AiTriageStatus.Done, "hot", "Career coaching"), (saved.AiStatus!.Value, saved.AiPriority, saved.AiService));
        Assert.NotNull(saved.AiTriagedAt);
        var calls = await Db(db => db.AiCalls.Where(c => c.LeadId == lead.Id).ToListAsync());
        Assert.Equal("ok", Assert.Single(calls).Outcome);
        Assert.DoesNotContain("98765", Factory.Chat.LastMessages.Last(m => m.Role == ChatRole.User).Text);   // masked before it left the API

        var usage = await Client().GetFromJsonAsync<AiUsageReport>("/api/ai/usage?days=1");
        Assert.True(usage!.Calls >= 1);
        Assert.True(usage.ByOutcome["ok"] >= 1);
    }

    [Fact]
    public async Task Demo_seed_creates_valid_lead_statuses_and_runs_only_once()
    {
        var connection = new NpgsqlConnectionStringBuilder(Factory.ConnectionString) { Database = $"seed_{Guid.NewGuid():N}" }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();                       // creates the separate, empty database

        await DbSeeder.SeedAsync(db);
        await DbSeeder.SeedAsync(db);                           // second run must add nothing

        Assert.Equal((20, 20, 10), (await db.Customers.CountAsync(), await db.Leads.CountAsync(), await db.Bookings.CountAsync()));
        var statuses = await db.Leads.Select(l => l.Status).Distinct().ToListAsync();
        Assert.All(statuses, s => Assert.True(Enum.IsDefined(s)));
        Assert.Equal(4, statuses.Count);

        await db.Database.EnsureDeletedAsync();
    }
}
