using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Brasil57.Infrastructure.Migrations;

[DbContext(typeof(StoreDbContext))]
[Migration("20261202010000_OrderBuyerSnapshot")]
public partial class OrderBuyerSnapshot : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>("BuyerAccountId", "Orders", type: "uuid", nullable: true);
        foreach (var column in new[] { "BuyerName", "BuyerPhone", "ShippingCep", "ShippingStreet", "ShippingNumber", "ShippingComplement", "ShippingNeighborhood", "ShippingCity", "ShippingState" })
            migrationBuilder.AddColumn<string>(column, "Orders", type: "text", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var column in new[] { "BuyerAccountId", "BuyerName", "BuyerPhone", "ShippingCep", "ShippingStreet", "ShippingNumber", "ShippingComplement", "ShippingNeighborhood", "ShippingCity", "ShippingState" })
            migrationBuilder.DropColumn(column, "Orders");
    }
}
