using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PaperTrade.Onboarding.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOnboardingConcurrencyToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "onboarding",
                table: "applications",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "onboarding",
                table: "applications");
        }
    }
}
