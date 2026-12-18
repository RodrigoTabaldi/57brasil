using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Brasil57.Infrastructure.Migrations;

[DbContext(typeof(StoreDbContext))]
[Migration("20261218020000_ProductVehicleMake")]
public sealed class ProductVehicleMake : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "VehicleMake",
            table: "Products",
            type: "character varying(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "VehicleMakeSlug",
            table: "Products",
            type: "character varying(80)",
            maxLength: 80,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Products_VehicleMakeSlug",
            table: "Products",
            column: "VehicleMakeSlug");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Products_VehicleMakeSlug",
            table: "Products");

        migrationBuilder.DropColumn(
            name: "VehicleMakeSlug",
            table: "Products");

        migrationBuilder.DropColumn(
            name: "VehicleMake",
            table: "Products");
    }
}
