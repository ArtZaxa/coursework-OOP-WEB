using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalServiceDesk.Api.Migrations;

/// <summary>
/// Удаляет одиночные индексы внешних ключей Tickets, которые заменены составными индексами.
/// Составные индексы GroupId + Status и AssigneeId + Status остаются в базе.
/// </summary>
public partial class SyncModelChanges : Migration
{
    /// <summary>Удаляет избыточные одиночные индексы, сохраняя составные индексы для рабочих выборок.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Tickets_AssigneeId",
            table: "Tickets");

        migrationBuilder.DropIndex(
            name: "IX_Tickets_GroupId",
            table: "Tickets");
    }

    /// <summary>Восстанавливает одиночные индексы при откате миграции.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Tickets_AssigneeId",
            table: "Tickets",
            column: "AssigneeId");

        migrationBuilder.CreateIndex(
            name: "IX_Tickets_GroupId",
            table: "Tickets",
            column: "GroupId");
    }
}
