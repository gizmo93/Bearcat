using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bearcat.Infrastructure.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddImportStatusImageIdAndBackfillToLinkTo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StatusImageId",
                table: "LinkCrypterImportContainers",
                type: "TEXT",
                maxLength: 100,
                nullable: true
            );

            migrationBuilder.Sql(
                """
                UPDATE "LinkCrypterContainers"
                SET "StatusImageId" = "ExternalReference"
                WHERE "StatusImageId" IS NULL
                  AND "ExternalReference" IS NOT NULL
                  AND "LinkCrypterRegistrationId" IN (
                      SELECT "Id" FROM "LinkCrypterRegistrations"
                      WHERE "LinkCrypterClassName" = 'ToLinkTo'
                  );
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "LinkCrypterContainers"
                SET "StatusImageId" = NULL
                WHERE "StatusImageId" = "ExternalReference"
                  AND "LinkCrypterRegistrationId" IN (
                      SELECT "Id" FROM "LinkCrypterRegistrations"
                      WHERE "LinkCrypterClassName" = 'ToLinkTo'
                  );
                """
            );

            migrationBuilder.DropColumn(
                name: "StatusImageId",
                table: "LinkCrypterImportContainers"
            );
        }
    }
}
