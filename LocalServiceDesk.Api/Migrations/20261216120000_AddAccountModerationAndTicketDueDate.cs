using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalServiceDesk.Api.Migrations;

/// <summary>
/// Добавляет аудит решений Root Administrator и необязательный срок выполнения задачи.
/// </summary>
public partial class AddAccountModerationAndTicketDueDate : Migration
{
    /// <summary>Создаёт таблицу истории модерации и поле DueAt для задач.</summary>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Срок выполнения необязателен, поэтому существующие задачи получают NULL.
        migrationBuilder.AddColumn<DateTime>(
            name: "DueAt",
            table: "Tickets",
            type: "timestamp with time zone",
            nullable: true);

        // Запись аудита хранит оба аккаунта и переход состояния без удаления истории.
        migrationBuilder.CreateTable(
            name: "AccountModerationHistories",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TargetUserId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                ActionType = table.Column<int>(type: "integer", nullable: false),
                PreviousStatus = table.Column<int>(type: "integer", nullable: false),
                NewStatus = table.Column<int>(type: "integer", nullable: false),
                Reason = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccountModerationHistories", item => item.Id);
                table.ForeignKey(
                    name: "FK_AccountModerationHistories_AspNetUsers_ActorUserId",
                    column: item => item.ActorUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AccountModerationHistories_AspNetUsers_TargetUserId",
                    column: item => item.TargetUserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AccountModerationHistories_ActorUserId_CreatedAt",
            table: "AccountModerationHistories",
            columns: new[] { "ActorUserId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AccountModerationHistories_TargetUserId_CreatedAt",
            table: "AccountModerationHistories",
            columns: new[] { "TargetUserId", "CreatedAt" });
    }

    /// <summary>Удаляет добавленные таблицу и поле при откате миграции.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AccountModerationHistories");
        migrationBuilder.DropColumn(name: "DueAt", table: "Tickets");
    }
}
