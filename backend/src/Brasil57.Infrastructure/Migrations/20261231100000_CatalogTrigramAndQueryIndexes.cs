using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Brasil57.Infrastructure.Migrations;

[DbContext(typeof(StoreDbContext))]
[Migration("20261231100000_CatalogTrigramAndQueryIndexes")]
public sealed class CatalogTrigramAndQueryIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");

        // Trigram GIN indexes for ILIKE '%term%' catalog, part-type, and admin searches.
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_Name_Trgm\" ON \"Products\" USING gin (\"Name\" gin_trgm_ops);");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_Sku_Trgm\" ON \"Products\" USING gin (\"Sku\" gin_trgm_ops);");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_ManufacturerCode_Trgm\" ON \"Products\" USING gin (\"ManufacturerCode\" gin_trgm_ops) WHERE \"ManufacturerCode\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_VehicleMake_Trgm\" ON \"Products\" USING gin (\"VehicleMake\" gin_trgm_ops) WHERE \"VehicleMake\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_ShortDescription_Trgm\" ON \"Products\" USING gin (\"ShortDescription\" gin_trgm_ops) WHERE \"ShortDescription\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_Description_Trgm\" ON \"Products\" USING gin (\"Description\" gin_trgm_ops) WHERE \"Description\" IS NOT NULL;");

        // Portuguese Full-Text Search (tsvector) GIN indexes for stemmed word searches.
        migrationBuilder.Sql(
            "CREATE INDEX IF NOT EXISTS \"IX_Products_SearchVector_Pt\" ON \"Products\" USING gin (" +
            "to_tsvector('portuguese', \"Name\" || ' ' || \"Sku\" || ' ' || coalesce(\"ManufacturerCode\", '') || ' ' || coalesce(\"VehicleMake\", '') || ' ' || coalesce(\"ShortDescription\", '') || ' ' || coalesce(\"Description\", ''))" +
            ");");
        migrationBuilder.Sql(
            "CREATE INDEX IF NOT EXISTS \"IX_PartTypes_SearchVector_Pt\" ON \"PartTypes\" USING gin (" +
            "to_tsvector('portuguese', \"Name\" || ' ' || \"Group\")" +
            ");");

        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Brands_Name_Trgm\" ON \"Brands\" USING gin (\"Name\" gin_trgm_ops);");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Categories_Name_Trgm\" ON \"Categories\" USING gin (\"Name\" gin_trgm_ops);");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_PartTypes_Name_Trgm\" ON \"PartTypes\" USING gin (\"Name\" gin_trgm_ops);");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_PartTypes_Group_Trgm\" ON \"PartTypes\" USING gin (\"Group\" gin_trgm_ops);");

        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Orders_BuyerEmail_Trgm\" ON \"Orders\" USING gin (\"BuyerEmail\" gin_trgm_ops);");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Orders_BuyerName_Trgm\" ON \"Orders\" USING gin (\"BuyerName\" gin_trgm_ops) WHERE \"BuyerName\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_AspNetUsers_Email_Trgm\" ON \"AspNetUsers\" USING gin (\"Email\" gin_trgm_ops) WHERE \"Email\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_AspNetUsers_FullName_Trgm\" ON \"AspNetUsers\" USING gin (\"FullName\" gin_trgm_ops);");

        // Partial B-tree indexes matching fixed predicates and sort orders for /catalog-items* and CatalogQueries.Purchasable.
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_CatalogDiscovery_OrderName\" ON \"Products\" (\"Name\", \"Sku\") WHERE \"CatalogVisible\" AND NOT \"Inactive\" AND \"Sku\" LIKE '57BR-%';");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_CatalogDiscovery_OrderSku\" ON \"Products\" (\"Sku\") WHERE \"CatalogVisible\" AND NOT \"Inactive\" AND \"Sku\" LIKE '57BR-%';");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_CatalogDiscovery_Category\" ON \"Products\" (\"CategoryId\", \"Name\", \"Sku\") WHERE \"CatalogVisible\" AND NOT \"Inactive\" AND \"Sku\" LIKE '57BR-%';");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_CatalogDiscovery_Brand\" ON \"Products\" (\"BrandId\", \"Name\", \"Sku\") WHERE \"CatalogVisible\" AND NOT \"Inactive\" AND \"Sku\" LIKE '57BR-%';");

        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_Purchasable_OrderName\" ON \"Products\" (\"Name\", \"Id\") WHERE \"Published\" AND NOT \"Inactive\" AND \"Price\" > 0 AND \"PriceSourceReference\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_Purchasable_Price\" ON \"Products\" (\"Price\", \"Id\") WHERE \"Published\" AND NOT \"Inactive\" AND \"Price\" > 0 AND \"PriceSourceReference\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_Purchasable_CreatedAt\" ON \"Products\" (\"CreatedAt\" DESC, \"Id\") WHERE \"Published\" AND NOT \"Inactive\" AND \"Price\" > 0 AND \"PriceSourceReference\" IS NOT NULL;");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_Products_Purchasable\" ON \"Products\" (\"CategoryId\", \"BrandId\", \"Price\", \"Name\") WHERE \"Published\" AND NOT \"Inactive\" AND \"Price\" > 0 AND \"PriceSourceReference\" IS NOT NULL;");

        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS \"IX_ProductApplications_Version_Years_Product\" ON \"ProductApplications\" (\"VehicleVersionId\", \"StartYear\", \"EndYear\", \"ProductId\");");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_ProductApplications_Version_Years_Product\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Purchasable\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Purchasable_CreatedAt\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Purchasable_Price\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Purchasable_OrderName\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_CatalogDiscovery_Brand\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_CatalogDiscovery_Category\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_CatalogDiscovery_OrderSku\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_CatalogDiscovery_OrderName\";");

        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_AspNetUsers_FullName_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_AspNetUsers_Email_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Orders_BuyerName_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Orders_BuyerEmail_Trgm\";");

        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_PartTypes_Group_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_PartTypes_Name_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Categories_Name_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Brands_Name_Trgm\";");

        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_PartTypes_SearchVector_Pt\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_SearchVector_Pt\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Description_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_ShortDescription_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_VehicleMake_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_ManufacturerCode_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Sku_Trgm\";");
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Name_Trgm\";");
    }
}
