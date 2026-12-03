using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bearcat.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class MakeUploadConfigLinkCrypterRegistrationUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM "UploadConfigLinkCrypters"
                WHERE "Id" IN (
                    SELECT "Id"
                    FROM (
                        SELECT
                            "LinkCrypters"."Id",
                            row_number() OVER (
                                PARTITION BY
                                    "LinkCrypters"."UploadConfigId",
                                    "LinkCrypters"."LinkCrypterRegistrationId",
                                    CASE WHEN "LinkCrypters"."ContainerScope" = 2 THEN 1 ELSE 0 END
                                ORDER BY
                                    CASE
                                        WHEN EXISTS (
                                            SELECT 1
                                            FROM "LinkCrypterContainers"
                                            WHERE "LinkCrypterContainers"."UploadConfigLinkCrypterId" = "LinkCrypters"."Id"
                                        )
                                        THEN 0
                                        ELSE 1
                                    END,
                                    "LinkCrypters"."Id"
                            ) AS "RowNumber"
                        FROM "UploadConfigLinkCrypters" AS "LinkCrypters"
                    ) AS "RankedLinkCrypters"
                    WHERE "RankedLinkCrypters"."RowNumber" > 1
                )
                """
            );

            migrationBuilder.Sql(
                """
                DELETE FROM "UploadConfigLinkCrypterTemplates"
                WHERE "Id" IN (
                    SELECT "Id"
                    FROM (
                        SELECT
                            "Id",
                            row_number() OVER (
                                PARTITION BY
                                    "UploadConfigTemplateId",
                                    "LinkCrypterRegistrationId",
                                    CASE WHEN "ContainerScope" = 2 THEN 1 ELSE 0 END
                                ORDER BY "Id"
                            ) AS "RowNumber"
                        FROM "UploadConfigLinkCrypterTemplates"
                    ) AS "RankedLinkCrypterTemplates"
                    WHERE "RankedLinkCrypterTemplates"."RowNumber" > 1
                )
                """
            );

            migrationBuilder.CreateIndex(
                name: "IX_UploadConfigLinkCrypterTemplates_CollectionRegistration",
                table: "UploadConfigLinkCrypterTemplates",
                columns: new[] { "UploadConfigTemplateId", "LinkCrypterRegistrationId" },
                unique: true,
                filter: "\"ContainerScope\" = 2"
            );

            migrationBuilder.CreateIndex(
                name: "IX_UploadConfigLinkCrypterTemplates_NonCollectionRegistration",
                table: "UploadConfigLinkCrypterTemplates",
                columns: new[] { "UploadConfigTemplateId", "LinkCrypterRegistrationId" },
                unique: true,
                filter: "\"ContainerScope\" <> 2"
            );

            migrationBuilder.CreateIndex(
                name: "IX_UploadConfigLinkCrypters_CollectionRegistration",
                table: "UploadConfigLinkCrypters",
                columns: new[] { "UploadConfigId", "LinkCrypterRegistrationId" },
                unique: true,
                filter: "\"ContainerScope\" = 2"
            );

            migrationBuilder.CreateIndex(
                name: "IX_UploadConfigLinkCrypters_NonCollectionRegistration",
                table: "UploadConfigLinkCrypters",
                columns: new[] { "UploadConfigId", "LinkCrypterRegistrationId" },
                unique: true,
                filter: "\"ContainerScope\" <> 2"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UploadConfigLinkCrypterTemplates_CollectionRegistration",
                table: "UploadConfigLinkCrypterTemplates"
            );

            migrationBuilder.DropIndex(
                name: "IX_UploadConfigLinkCrypterTemplates_NonCollectionRegistration",
                table: "UploadConfigLinkCrypterTemplates"
            );

            migrationBuilder.DropIndex(
                name: "IX_UploadConfigLinkCrypters_CollectionRegistration",
                table: "UploadConfigLinkCrypters"
            );

            migrationBuilder.DropIndex(
                name: "IX_UploadConfigLinkCrypters_NonCollectionRegistration",
                table: "UploadConfigLinkCrypters"
            );
        }
    }
}
