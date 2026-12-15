using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Contracts;
using ServiceDesk.Api.Models;

namespace ServiceDesk.Api.Tests.Integration;

[Collection(DatabaseCollection.Name)]
public class CustomerAndIntakeTests(PostgresApiFactory factory) : DatabaseTest(factory)
{
    private static object Intake(string email) => new
    {
        name = "Meera Iyer", email, phone = "+91 90000 22222", message = "I'd like help with a career change."
    };

    [Fact]
    public async Task Intake_finds_the_same_customer_whatever_the_case_and_stores_lower_case()
    {
        var local = $"meera.{Guid.NewGuid():N}";
        var client = Client();

        var first = await client.PostAsJsonAsync("/api/leads/intake", Intake($"{local.ToUpperInvariant()}@Example.COM"));
        var second = await client.PostAsJsonAsync("/api/leads/intake", Intake($"{local}@example.com"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var a = (await first.Content.ReadFromJsonAsync<LeadIntakeResponse>())!;
        var b = (await second.Content.ReadFromJsonAsync<LeadIntakeResponse>())!;
        Assert.True(a.IsNewCustomer);
        Assert.False(b.IsNewCustomer);
        Assert.Equal(a.CustomerId, b.CustomerId);
        Assert.NotEqual(a.LeadId, b.LeadId);

        var stored = await Db(db => db.Customers.SingleAsync(c => c.Id == a.CustomerId));
        Assert.Equal($"{local}@example.com", stored.Email);
        var lead = await Db(db => db.Leads.SingleAsync(l => l.Id == a.LeadId));
        Assert.Equal(("website-form", LeadStatus.New), (lead.Source, lead.Status));
    }

    [Fact]
    public async Task Intake_finds_a_customer_saved_with_mixed_case_before_emails_were_normalised()
    {
        var local = $"old.{Guid.NewGuid():N}";
        var old = await AddCustomerAsync($"Old.{local}@Example.com");

        var response = await Client().PostAsJsonAsync("/api/leads/intake", Intake($"old.{local}@example.com"));

        var body = (await response.Content.ReadFromJsonAsync<LeadIntakeResponse>())!;
        Assert.False(body.IsNewCustomer);
        Assert.Equal(old.Id, body.CustomerId);
    }

    [Fact]
    public async Task Create_customer_normalises_the_email_and_refuses_a_case_variant()
    {
        var local = $"arjun.{Guid.NewGuid():N}";
        var client = Client();

        var created = await client.PostAsJsonAsync("/api/customers", new { name = " Arjun Rao ", email = $"{local.ToUpperInvariant()}@Example.com" });
        var duplicate = await client.PostAsJsonAsync("/api/customers", new { name = "Arjun", email = $"{local}@example.com" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var customer = (await created.Content.ReadFromJsonAsync<Customer>())!;
        Assert.Equal(($"{local}@example.com", "Arjun Rao"), (customer.Email, customer.Name));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Update_customer_refuses_another_customers_email_in_any_case()
    {
        var taken = await AddCustomerAsync();
        var other = await AddCustomerAsync();

        var response = await Client().PutAsJsonAsync($"/api/customers/{other.Id}",
            new { name = "Other", email = taken.Email.ToUpperInvariant() });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Database_refuses_two_emails_that_differ_only_in_case()
    {
        var email = UniqueEmail("case");
        await AddCustomerAsync(email);

        await Assert.ThrowsAsync<DbUpdateException>(() => AddCustomerAsync(email.ToUpperInvariant()));
    }

    [Fact]
    public async Task Email_longer_than_the_column_is_a_400_not_a_500()
    {
        var response = await Client().PostAsJsonAsync("/api/customers",
            new { name = "Long", email = new string('a', 296) + "@x.io" });   // 301 characters

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Customer_with_a_lead_cannot_be_deleted_but_one_without_can()
    {
        var withLead = await AddCustomerAsync();
        await Db(async db =>
        {
            db.Leads.Add(new Lead { CustomerId = withLead.Id, Message = "Interested in coaching." });
            return await db.SaveChangesAsync();
        });
        var fresh = await AddCustomerAsync();
        var client = Client();

        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/customers/{withLead.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/customers/{fresh.Id}")).StatusCode);
    }

    [Fact]
    public async Task Paging_is_clamped_to_page_1_and_100_rows()
    {
        var page = await Client().GetFromJsonAsync<PageInfo>("/api/customers?page=0&pageSize=1000");

        Assert.Equal((1, 100), (page!.Page, page.PageSize));
    }
}
