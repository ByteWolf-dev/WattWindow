using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Domain.Migrations
{
    /// <inheritdoc />
    public partial class Init : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Achievements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Achievements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PriceSlots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Market = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    StartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PriceEurPerMWh = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    FetchedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceSlots", x => x.Id);
                    table.CheckConstraint("CK_PriceSlot_TimeRange", "\"EndUtc\" > \"StartUtc\"");
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SmartPlugs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CommandTopic = table.Column<string>(type: "text", nullable: false),
                    StateTopic = table.Column<string>(type: "text", nullable: false),
                    IsSimulated = table.Column<bool>(type: "boolean", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmartPlugs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SmartPlugs_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserAchievements",
                columns: table => new
                {
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    AchievementId = table.Column<long>(type: "bigint", nullable: false),
                    AwardedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAchievements", x => new { x.UserId, x.AchievementId });
                    table.ForeignKey(
                        name: "FK_UserAchievements_Achievements_AchievementId",
                        column: x => x.AchievementId,
                        principalTable: "Achievements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserAchievements_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Appliances",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    SmartPlugId = table.Column<long>(type: "bigint", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RuntimeMinutes = table.Column<int>(type: "integer", nullable: false),
                    PowerWatts = table.Column<int>(type: "integer", nullable: false),
                    EarliestStartLocal = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    LatestEndLocal = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    BaselineStartLocal = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Appliances", x => x.Id);
                    table.CheckConstraint("CK_Appliance_Power", "\"PowerWatts\" > 0");
                    table.CheckConstraint("CK_Appliance_Runtime", "\"RuntimeMinutes\" > 0");
                    table.ForeignKey(
                        name: "FK_Appliances_SmartPlugs_SmartPlugId",
                        column: x => x.SmartPlugId,
                        principalTable: "SmartPlugs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appliances_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ScheduledRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ApplianceId = table.Column<long>(type: "bigint", nullable: false),
                    SmartPlugId = table.Column<long>(type: "bigint", nullable: true),
                    StartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    RuntimeMinutes = table.Column<int>(type: "integer", nullable: false),
                    PowerWatts = table.Column<int>(type: "integer", nullable: false),
                    EstimatedCostEur = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    BaselineCostEur = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    BaselineStartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActualStartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ActualEndUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduledRuns", x => x.Id);
                    table.CheckConstraint("CK_ScheduledRun_Power", "\"PowerWatts\" > 0");
                    table.CheckConstraint("CK_ScheduledRun_Runtime", "\"RuntimeMinutes\" > 0");
                    table.CheckConstraint("CK_ScheduledRun_TimeRange", "\"EndUtc\" > \"StartUtc\"");
                    table.ForeignKey(
                        name: "FK_ScheduledRuns_Appliances_ApplianceId",
                        column: x => x.ApplianceId,
                        principalTable: "Appliances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduledRuns_SmartPlugs_SmartPlugId",
                        column: x => x.SmartPlugId,
                        principalTable: "SmartPlugs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SwitchCommands",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ScheduledRunId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    DueAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SwitchCommands", x => x.Id);
                    table.CheckConstraint("CK_SwitchCommand_AttemptCount", "\"AttemptCount\" >= 0");
                    table.ForeignKey(
                        name: "FK_SwitchCommands_ScheduledRuns_ScheduledRunId",
                        column: x => x.ScheduledRunId,
                        principalTable: "ScheduledRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Achievements_Code",
                table: "Achievements",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Appliances_SmartPlugId",
                table: "Appliances",
                column: "SmartPlugId");

            migrationBuilder.CreateIndex(
                name: "IX_Appliances_UserId",
                table: "Appliances",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_PriceSlots_Market_StartUtc",
                table: "PriceSlots",
                columns: new[] { "Market", "StartUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledRuns_ApplianceId_StartUtc",
                table: "ScheduledRuns",
                columns: new[] { "ApplianceId", "StartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledRuns_SmartPlugId_StartUtc",
                table: "ScheduledRuns",
                columns: new[] { "SmartPlugId", "StartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduledRuns_Status_StartUtc",
                table: "ScheduledRuns",
                columns: new[] { "Status", "StartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SmartPlugs_CommandTopic",
                table: "SmartPlugs",
                column: "CommandTopic",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SmartPlugs_UserId",
                table: "SmartPlugs",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SwitchCommands_ScheduledRunId_Action",
                table: "SwitchCommands",
                columns: new[] { "ScheduledRunId", "Action" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SwitchCommands_Status_DueAtUtc",
                table: "SwitchCommands",
                columns: new[] { "Status", "DueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SwitchCommands_Status_NextAttemptAtUtc",
                table: "SwitchCommands",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_UserAchievements_AchievementId",
                table: "UserAchievements",
                column: "AchievementId");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Username",
                table: "Users",
                column: "Username",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PriceSlots");

            migrationBuilder.DropTable(
                name: "SwitchCommands");

            migrationBuilder.DropTable(
                name: "UserAchievements");

            migrationBuilder.DropTable(
                name: "ScheduledRuns");

            migrationBuilder.DropTable(
                name: "Achievements");

            migrationBuilder.DropTable(
                name: "Appliances");

            migrationBuilder.DropTable(
                name: "SmartPlugs");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
