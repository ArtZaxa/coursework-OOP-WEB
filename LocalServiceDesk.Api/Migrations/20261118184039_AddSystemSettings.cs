using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LocalServiceDesk.Api.Migrations
{
    /// <inheritdoc />
    /// <summary>Добавляет таблицу глобальных настроек и начальную настройку публичной регистрации.</summary>
public partial class AddSystemSettings : Migration
    {
        /// <inheritdoc />
        /// <summary>Создаёт таблицу настроек и добавляет исходную строку AllowPublicRegistration.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SystemSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AllowPublicRegistration = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemSettings", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "SystemSettings",
                columns: new[] { "Id", "AllowPublicRegistration", "UpdatedAt", "UpdatedById" },
                values: new object[] { 1, true, new DateTime(2026, 11, 18, 0, 0, 0, 0, DateTimeKind.Utc), null });
        }

        /// <inheritdoc />
        /// <summary>Удаляет таблицу глобальных настроек.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SystemSettings");
        }
    }
}
