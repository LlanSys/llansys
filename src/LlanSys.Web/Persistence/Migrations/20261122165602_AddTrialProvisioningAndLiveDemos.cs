using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LlanSys.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrialProvisioningAndLiveDemos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccessUrl",
                table: "trial_requests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalReference",
                table: "trial_requests",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProvisioningAttempts",
                table: "trial_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProvisioningError",
                table: "trial_requests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReminderSentAt",
                table: "trial_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TrialEndsAt",
                table: "trial_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LiveDemoNote",
                table: "products",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LiveDemoUrl",
                table: "products",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_trial_requests_Status_TrialEndsAt",
                table: "trial_requests",
                columns: new[] { "Status", "TrialEndsAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_trial_requests_Status_TrialEndsAt",
                table: "trial_requests");

            migrationBuilder.DropColumn(
                name: "AccessUrl",
                table: "trial_requests");

            migrationBuilder.DropColumn(
                name: "ExternalReference",
                table: "trial_requests");

            migrationBuilder.DropColumn(
                name: "ProvisioningAttempts",
                table: "trial_requests");

            migrationBuilder.DropColumn(
                name: "ProvisioningError",
                table: "trial_requests");

            migrationBuilder.DropColumn(
                name: "ReminderSentAt",
                table: "trial_requests");

            migrationBuilder.DropColumn(
                name: "TrialEndsAt",
                table: "trial_requests");

            migrationBuilder.DropColumn(
                name: "LiveDemoNote",
                table: "products");

            migrationBuilder.DropColumn(
                name: "LiveDemoUrl",
                table: "products");
        }
    }
}
