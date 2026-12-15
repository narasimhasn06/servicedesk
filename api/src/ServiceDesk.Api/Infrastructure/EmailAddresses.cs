namespace ServiceDesk.Api.Infrastructure;

// One rule for every email the API stores or looks up: trimmed and lower-case.
// Lookups use lower("Email") as well, which is served by the IX_Customers_Email_Lower index,
// so rows saved before this rule existed are still found.
public static class EmailAddresses
{
    public const int MaxLength = 300;   // the Customers.Email column length

    public static string Normalize(string email) => email.Trim().ToLowerInvariant();
}
