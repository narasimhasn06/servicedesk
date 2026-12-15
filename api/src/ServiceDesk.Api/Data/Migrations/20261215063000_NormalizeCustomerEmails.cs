using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceDesk.Api.Data.Migrations
{
    // SQL-only migration: the EF model doesn't change, so there is no Designer file or snapshot change.
    // 1. Stores every existing email trimmed and lower-case (the API does this on every write from now on).
    // 2. Adds a unique index on lower("Email"): case-insensitive uniqueness, and the index that serves
    //    the API's  lower("Email") = @email  lookups (intake, duplicate checks).
    // If two customers differ only by the case of their email, step 1 fails on the existing unique index
    // and nothing is changed: merge those two customers first, then apply the migration again.
    [DbContext(typeof(AppDbContext))]
    [Migration("20261215063000_NormalizeCustomerEmails")]
    public partial class NormalizeCustomerEmails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Customers"
                SET "Email" = lower(btrim("Email"))
                WHERE "Email" <> lower(btrim("Email"));
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "IX_Customers_Email_Lower" ON "Customers" (lower("Email"));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX IF EXISTS "IX_Customers_Email_Lower";""");
        }
    }
}
