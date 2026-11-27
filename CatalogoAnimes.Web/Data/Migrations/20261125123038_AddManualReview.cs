using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatalogoAnimes.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddManualReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ManuallyReviewedAt",
                table: "Animes",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManuallyReviewedAt",
                table: "Animes");
        }
    }
}
