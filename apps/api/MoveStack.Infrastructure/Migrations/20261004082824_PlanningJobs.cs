using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MoveStack.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlanningJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StrategyName",
                table: "Plans",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ErrorDetail",
                table: "OptimizationJobs",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StrategyName",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "ErrorDetail",
                table: "OptimizationJobs");
        }
    }
}
