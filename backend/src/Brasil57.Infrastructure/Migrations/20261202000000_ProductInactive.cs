using Brasil57.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Brasil57.Infrastructure.Migrations;

[DbContext(typeof(StoreDbContext))]
[Migration("20261202000000_ProductInactive")]
public partial class ProductInactive : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "Inactive", table: "Products", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.Sql("CREATE UNIQUE INDEX \"IX_Products_NormalizedSku\" ON \"Products\" (lower(btrim(\"Sku\")))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX \"IX_Products_NormalizedSku\"");
        migrationBuilder.DropColumn(name: "Inactive", table: "Products");
    }
}
