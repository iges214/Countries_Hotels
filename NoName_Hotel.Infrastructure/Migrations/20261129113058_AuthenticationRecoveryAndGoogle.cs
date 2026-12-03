using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoName_Hotel.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AuthenticationRecoveryAndGoogle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CredentialsChangedAtUtc",
                table: "AspNetUsers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GoogleAuthenticationAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NonceHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    BrowserHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    SessionId = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: true),
                    SecurityStampHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConsumedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoogleAuthenticationAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GoogleAuthenticationAttempts_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PasswordRecoveryRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProtectedEmail = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClaimedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordRecoveryRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PasswordRecoveryStates",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ChallengeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProtectedOtpHash = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    Salt = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    OtpExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FailureWindowStart = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FailedAttempts = table.Column<int>(type: "int", nullable: false),
                    SecurityStampHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    GrantHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    GrantExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordRecoveryStates", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_PasswordRecoveryStates_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GoogleAuthenticationAttempts_ExpiresAt",
                table: "GoogleAuthenticationAttempts",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_GoogleAuthenticationAttempts_UserId",
                table: "GoogleAuthenticationAttempts",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_PasswordRecoveryRequests_ClaimedAt_CreatedAt",
                table: "PasswordRecoveryRequests",
                columns: new[] { "ClaimedAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PasswordRecoveryStates_ChallengeId",
                table: "PasswordRecoveryStates",
                column: "ChallengeId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removing this marker after a credential change would re-enable old
            // unstamped JWTs. Keep additive schema during an application rollback.
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [CredentialsChangedAtUtc] IS NOT NULL) THROW 51110, 'Credential revocation metadata is in use; do not downgrade this schema.', 1;");
            migrationBuilder.DropTable(
                name: "GoogleAuthenticationAttempts");

            migrationBuilder.DropTable(
                name: "PasswordRecoveryRequests");

            migrationBuilder.DropTable(
                name: "PasswordRecoveryStates");

            migrationBuilder.DropColumn(
                name: "CredentialsChangedAtUtc",
                table: "AspNetUsers");
        }
    }
}
