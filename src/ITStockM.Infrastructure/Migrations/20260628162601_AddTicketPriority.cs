using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ITStockM.Infrastructure.Migrations
{
    public partial class AddTicketPriority : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Priority",
                schema: "dbo",
                table: "MaintenanceTicket",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Priority",
                schema: "dbo",
                table: "MaintenanceTicket");
        }
    }
}
