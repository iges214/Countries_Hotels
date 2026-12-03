using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoName_Hotel.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EmailVerificationInfrastructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccountEmailThrottles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    NextAllowedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    WindowStart = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountEmailThrottles", x => new { x.UserId, x.Purpose });
                    table.ForeignKey(
                        name: "FK_AccountEmailThrottles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EmailVerificationStates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    ActivatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LegacyAccountsConfirmed = table.Column<int>(type: "int", nullable: false),
                    DayStart = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DailyAttempts = table.Column<int>(type: "int", nullable: false),
                    MonthStart = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MonthlyAttempts = table.Column<int>(type: "int", nullable: false),
                    NextSendAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailVerificationStates", x => x.Id);
                    table.CheckConstraint("CK_EmailVerificationStates_Singleton", "[Id] = 1");
                });

            migrationBuilder.InsertData(
                table: "EmailVerificationStates",
                columns: new[] { "Id", "ActivatedAt", "DailyAttempts", "DayStart", "LegacyAccountsConfirmed", "MonthStart", "MonthlyAttempts", "NextSendAt" },
                values: new object[] { 1, null, 0, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), 0, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), 0, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified) });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [EmailVerificationStates] WHERE [ActivatedAt] IS NOT NULL) THROW 51000, 'Email verification is active. Do not remove its activation boundary; use the documented application rollback procedure.', 1;");
            migrationBuilder.DropTable(
                name: "AccountEmailThrottles");

            migrationBuilder.DropTable(
                name: "EmailVerificationStates");
        }
    }
}
