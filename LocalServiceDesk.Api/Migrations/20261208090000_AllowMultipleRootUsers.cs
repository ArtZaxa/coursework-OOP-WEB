using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalServiceDesk.Api.Migrations;

/// <summary>
/// Удаляет ограничение, которое ранее разрешало только одну Root-учётную запись.
/// </summary>
public partial class AllowMultipleRootUsers : Migration
{
    /// <summary>Удаляет частичный индекс, ограничивавший количество Root-аккаунтов.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Частичный уникальный индекс больше не нужен: Root-аккаунтов может быть несколько.
        migrationBuilder.DropIndex(
            name: "IX_ApplicationUser_RootOnly",
            table: "AspNetUsers");
    }

    /// <summary>Возвращает прежний индекс для баз, в которых осталась одна Root-запись.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Откат возвращает прежнее ограничение и невозможен, если в базе уже есть несколько Root.
        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_RootOnly",
            table: "AspNetUsers",
            column: "SystemRole",
            unique: true,
            filter: "\"SystemRole\" = 1");
    }
}
