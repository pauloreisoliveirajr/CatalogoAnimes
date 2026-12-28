using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatalogoAnimes.Web.Data.Migrations;

public partial class AddFavorites : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<bool>(name: "IsFavorite", table: "Animes", type: "INTEGER", nullable: false, defaultValue: false);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "IsFavorite", table: "Animes");
}
