using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bearcat.Infrastructure.Migrations.Postgres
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
                type: "character varying(100)",
                maxLength: 100,
                nullable: true
            );

            migrationBuilder.Sql(
                """
                UPDATE "LinkCrypterContainers" AS c
                SET "StatusImageId" = c."ExternalReference"
                FROM "LinkCrypterRegistrations" AS r
                WHERE c."LinkCrypterRegistrationId" = r."Id"
                  AND r."LinkCrypterClassName" = 'ToLinkTo'
                  AND c."StatusImageId" IS NULL
                  AND c."ExternalReference" IS NOT NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "LinkCrypterContainers" AS c
                SET "StatusImageId" = NULL
                FROM "LinkCrypterRegistrations" AS r
                WHERE c."LinkCrypterRegistrationId" = r."Id"
                  AND r."LinkCrypterClassName" = 'ToLinkTo'
                  AND c."StatusImageId" = c."ExternalReference";
                """
            );

            migrationBuilder.DropColumn(
                name: "StatusImageId",
                table: "LinkCrypterImportContainers"
            );
        }
    }
}
