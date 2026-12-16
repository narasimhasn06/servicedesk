using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceDesk.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCashPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "Bookings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentNote",
                table: "Bookings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentRecordedBy",
                table: "Bookings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            // Bookings already paid before this migration were all paid through Razorpay
            migrationBuilder.Sql("""UPDATE "Bookings" SET "PaymentMethod" = 'Razorpay' WHERE "PaymentStatus" = 'Paid' AND "PaymentId" IS NOT NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "PaymentMethod", table: "Bookings");
            migrationBuilder.DropColumn(name: "PaymentNote", table: "Bookings");
            migrationBuilder.DropColumn(name: "PaymentRecordedBy", table: "Bookings");
        }
    }
}
