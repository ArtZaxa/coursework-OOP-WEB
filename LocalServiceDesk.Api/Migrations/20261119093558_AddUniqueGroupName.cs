using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocalServiceDesk.Api.Migrations
{
    /// <inheritdoc />
    /// <summary>Добавляет уникальность названия рабочей группы.</summary>
public partial class AddUniqueGroupName : Migration
    {
        /// <inheritdoc />
        /// <summary>Создаёт уникальный индекс по названию группы.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_WorkGroups_Name",
                table: "WorkGroups",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        /// <summary>Удаляет уникальный индекс названия группы.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WorkGroups_Name",
                table: "WorkGroups");
        }
    }
}
