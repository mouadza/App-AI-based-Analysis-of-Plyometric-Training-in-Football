using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Project_Stage.Migrations
{
    /// <inheritdoc />
    public partial class UpdateRep : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "AvgLateralCm",
                table: "SessionSummaries",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LateralCm",
                table: "Reps",
                type: "double",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AvgLateralCm",
                table: "SessionSummaries");

            migrationBuilder.DropColumn(
                name: "LateralCm",
                table: "Reps");
        }
    }
}
