using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bearcat.Infrastructure.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddForumPostingActivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ForumPostingActivities",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OccurredAt = table.Column<DateTime>(
                        type: "TEXT",
                        precision: 4,
                        nullable: false
                    ),
                    ReleaseId = table.Column<int>(type: "INTEGER", nullable: true),
                    ReleaseCollectionId = table.Column<int>(type: "INTEGER", nullable: true),
                    EntityName = table.Column<string>(
                        type: "TEXT",
                        maxLength: 500,
                        nullable: false
                    ),
                    DistributionSiteRegistrationId = table.Column<int>(
                        type: "INTEGER",
                        nullable: true
                    ),
                    DistributionSiteRegistrationName = table.Column<string>(
                        type: "TEXT",
                        maxLength: 100,
                        nullable: true
                    ),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Trigger = table.Column<int>(type: "INTEGER", nullable: false),
                    Url = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    ForumPostingRuleName = table.Column<string>(
                        type: "TEXT",
                        maxLength: 200,
                        nullable: true
                    ),
                    TargetPath = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    ErrorMessage = table.Column<string>(
                        type: "TEXT",
                        maxLength: 2000,
                        nullable: true
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ForumPostingActivities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ForumPostingActivities_DistributionSiteRegistrations_DistributionSiteRegistrationId",
                        column: x => x.DistributionSiteRegistrationId,
                        principalTable: "DistributionSiteRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull
                    );
                    table.ForeignKey(
                        name: "FK_ForumPostingActivities_ReleaseCollections_ReleaseCollectionId",
                        column: x => x.ReleaseCollectionId,
                        principalTable: "ReleaseCollections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull
                    );
                    table.ForeignKey(
                        name: "FK_ForumPostingActivities_Releases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "Releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_ForumPostingActivities_DistributionSiteRegistrationId",
                table: "ForumPostingActivities",
                column: "DistributionSiteRegistrationId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ForumPostingActivities_OccurredAt",
                table: "ForumPostingActivities",
                column: "OccurredAt"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ForumPostingActivities_ReleaseCollectionId",
                table: "ForumPostingActivities",
                column: "ReleaseCollectionId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ForumPostingActivities_ReleaseId",
                table: "ForumPostingActivities",
                column: "ReleaseId"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "ForumPostingActivities");
        }
    }
}
