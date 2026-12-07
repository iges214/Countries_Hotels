using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoName_Hotel.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RequirePaymentReservationLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Freeze the supported states at this migration, as in its generated model.
            // HOLDLOCK retains the preflight's protection until the constraint is replaced.
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT 1 FROM [Bookings] WITH (UPDLOCK, HOLDLOCK)
                    WHERE [Workflow] = 1 AND ([Lifecycle] IS NULL OR [Lifecycle] NOT IN (1,2,3,4,5))
                )
                    THROW 51303, N'Payment-enabled bookings contain a null or unsupported lifecycle. Explicit remediation is required before applying RequirePaymentReservationLifecycle; no records have been changed.', 1;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_WorkflowOwner",
                table: "Bookings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_WorkflowOwner",
                table: "Bookings",
                sql: "([Workflow] = 0 AND [UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL AND [Lifecycle] IS NULL) OR ([Workflow] = 1 AND [Lifecycle] IS NOT NULL AND [Lifecycle] IN (1,2,3,4,5) AND (([UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL) OR ([UserId] IS NULL AND [GuestCheckoutId] IS NOT NULL)))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_WorkflowOwner",
                table: "Bookings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_WorkflowOwner",
                table: "Bookings",
                sql: "([Workflow] = 0 AND [UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL AND [Lifecycle] IS NULL) OR ([Workflow] = 1 AND [Lifecycle] BETWEEN 1 AND 5 AND (([UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL) OR ([UserId] IS NULL AND [GuestCheckoutId] IS NOT NULL)))");
        }
    }
}
