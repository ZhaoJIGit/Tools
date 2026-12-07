using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAutomationConflictPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConflictPolicy",
                table: "Automations",
                type: "TEXT",
                maxLength: 16,
                nullable: false,
                defaultValue: "Skip");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConflictPolicy",
                table: "Automations");
        }
    }
}
