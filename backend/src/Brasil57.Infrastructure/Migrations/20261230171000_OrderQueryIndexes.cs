using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Brasil57.Infrastructure.Migrations;

[DbContext(typeof(StoreDbContext))]
[Migration("20261230171000_OrderQueryIndexes")]
public sealed class OrderQueryIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Orders_BuyerAccountId_CreatedAt",
            table: "Orders",
            columns: new[] { "BuyerAccountId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Orders_CreatedAt",
            table: "Orders",
            column: "CreatedAt");

        migrationBuilder.CreateIndex(
            name: "IX_Orders_Status_CreatedAt",
            table: "Orders",
            columns: new[] { "Status", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Orders_SupplierStatus_CreatedAt",
            table: "Orders",
            columns: new[] { "SupplierStatus", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Orders_BuyerAccountId_CreatedAt",
            table: "Orders");

        migrationBuilder.DropIndex(
            name: "IX_Orders_CreatedAt",
            table: "Orders");

        migrationBuilder.DropIndex(
            name: "IX_Orders_Status_CreatedAt",
            table: "Orders");

        migrationBuilder.DropIndex(
            name: "IX_Orders_SupplierStatus_CreatedAt",
            table: "Orders");
    }
}
