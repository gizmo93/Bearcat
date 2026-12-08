using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bearcat.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddReleaseDownloadCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DownloadCount",
                table: "Releases",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );

            migrationBuilder.Sql(
                """
                UPDATE "Releases" AS "Release"
                SET "DownloadCount" = "ReleaseDownloadCounts"."DownloadCount"
                FROM (
                    SELECT
                        "UploadConfig"."ReleaseId",
                        SUM("UploadDownloadCounts"."HighestFileDownloadCount") AS "DownloadCount"
                    FROM (
                        SELECT
                            "UploadedFile"."UploadId",
                            MAX("UploadedFile"."DownloadCount") AS "HighestFileDownloadCount"
                        FROM "UploadedFiles" AS "UploadedFile"
                        WHERE "UploadedFile"."DownloadCount" IS NOT NULL
                        GROUP BY "UploadedFile"."UploadId"
                    ) AS "UploadDownloadCounts"
                    INNER JOIN "Uploads" AS "Upload" ON "Upload"."Id" = "UploadDownloadCounts"."UploadId"
                    INNER JOIN "UploadConfigs" AS "UploadConfig" ON "UploadConfig"."Id" = "Upload"."UploadConfigId"
                    GROUP BY "UploadConfig"."ReleaseId"
                ) AS "ReleaseDownloadCounts"
                WHERE "ReleaseDownloadCounts"."ReleaseId" = "Release"."Id";
                """
            );

            migrationBuilder.CreateIndex(
                name: "IX_Releases_DownloadCount",
                table: "Releases",
                column: "DownloadCount"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Releases_DownloadCount", table: "Releases");

            migrationBuilder.DropColumn(name: "DownloadCount", table: "Releases");
        }
    }
}
