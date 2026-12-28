using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedDeviceSimulator.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDynamicRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DynamicRules",
                columns: table => new
                {
                    ProfileId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    RuleId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    DeviceType = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Address = table.Column<int>(type: "INTEGER", nullable: false),
                    IntervalMs = table.Column<int>(type: "INTEGER", nullable: false),
                    Params = table.Column<string>(type: "TEXT", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    RowVersion = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DynamicRules", x => new { x.ProfileId, x.RuleId });
                    table.ForeignKey(
                        name: "FK_DynamicRules_SimulatorProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "SimulatorProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DynamicRules_ProfileId_Position",
                table: "DynamicRules",
                columns: new[] { "ProfileId", "Position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DynamicRules");
        }
    }
}
