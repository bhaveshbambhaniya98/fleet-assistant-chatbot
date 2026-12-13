using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FleetAssistant.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageToolCalls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ToolCalls",
                table: "Messages",
                type: "longtext",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ToolCalls",
                table: "Messages");
        }
    }
}
