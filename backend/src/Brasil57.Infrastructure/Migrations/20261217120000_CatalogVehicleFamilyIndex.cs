using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Brasil57.Infrastructure.Migrations;

[DbContext(typeof(StoreDbContext))]
[Migration("20261217120000_CatalogVehicleFamilyIndex")]
public sealed class CatalogVehicleFamilyIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("CREATE INDEX \"IX_Products_VehicleFamilies_Gin\" ON \"Products\" USING gin (\"VehicleFamilies\");");

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_VehicleFamilies_Gin\";");
}
