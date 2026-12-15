using ServiceDesk.Api.Infrastructure;

namespace ServiceDesk.Api.Tests;

public class EmailAddressesTests
{
    [Theory]
    [InlineData("Priya.Sharma@Example.COM", "priya.sharma@example.com")]
    [InlineData("  meera@example.com \t", "meera@example.com")]
    [InlineData("arjun@example.com", "arjun@example.com")]
    public void Emails_are_trimmed_and_lower_cased(string input, string expected) =>
        Assert.Equal(expected, EmailAddresses.Normalize(input));
}
