using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServiceDesk.Api.Data;
using ServiceDesk.Api.Models;
using Testcontainers.PostgreSql;

namespace ServiceDesk.Api.Tests.Integration;

// The real API against a real, throwaway PostgreSQL (Docker), with every migration applied.
// One database for the whole "database" collection; tests create their own rows and never assume an empty table.
public sealed class PostgresApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ApiKey = "it-key-123";
    public const string WebhookSecret = "it-webhook-secret";
    public const string TriageReply =
        """{"priority":"hot","service":"Career coaching","summary":"Wants to start sessions next week.","draftReply":"Hi! Let's book a free discovery call. Bright Path Coaching"}""";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:17-alpine").Build();

    public FakeChatClient Chat { get; } = new(TriageReply);   // stands in for Gemini
    public string ConnectionString => _postgres.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        using var scope = Services.CreateScope();                // builds the host with the container's connection string
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");                       // no automatic migrations or demo data
        builder.UseSetting("ApiKey", ApiKey);
        builder.UseSetting("ConnectionStrings:ServiceDesk", _postgres.GetConnectionString());
        builder.UseSetting("Razorpay:WebhookSecret", WebhookSecret);   // Razorpay API keys deliberately not set
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IChatClient>();
            services.AddSingleton<IChatClient>(Chat);
        });
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<PostgresApiFactory>
{
    public const string Name = "database";
}

public abstract class DatabaseTest(PostgresApiFactory factory)
{
    protected PostgresApiFactory Factory { get; } = factory;

    protected HttpClient Client(bool withKey = true)
    {
        var client = Factory.CreateClient();
        if (withKey) client.DefaultRequestHeaders.Add("X-Api-Key", PostgresApiFactory.ApiKey);
        return client;
    }

    protected async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = Factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected static string UniqueEmail(string name = "it") => $"{name}.{Guid.NewGuid():N}@example.com";

    protected Task<Customer> AddCustomerAsync(string? email = null, string name = "Test Customer") =>
        Db(async db =>
        {
            var customer = new Customer { Name = name, Email = email ?? UniqueEmail() };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            return customer;
        });

    protected Task<Booking> AddBookingAsync(int customerId, decimal amount, PaymentStatus status = PaymentStatus.Pending,
        DateTime? startsAt = null, DateTime? createdAt = null, string? paymentLinkId = null) =>
        Db(async db =>
        {
            var booking = new Booking
            {
                CustomerId = customerId,
                Amount = amount,
                PaymentStatus = status,
                StartsAt = startsAt ?? DateTime.UtcNow.AddDays(7),
                CreatedAt = createdAt ?? DateTime.UtcNow,
                PaymentLinkId = paymentLinkId,
                PaymentLinkUrl = paymentLinkId is null ? null : "https://rzp.io/i/test"
            };
            db.Bookings.Add(booking);
            await db.SaveChangesAsync();
            return booking;
        });

    protected static DateTime Utc(int y, int mo, int d, int h, int mi, int s = 0) => new(y, mo, d, h, mi, s, DateTimeKind.Utc);
}

// Only the parts of PagedResult the tests read.
public record PageInfo(int Page, int PageSize, int TotalCount);
