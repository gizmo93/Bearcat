using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Bearcat.Infrastructure.Migrations.Postgres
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
                        .Column<int>(type: "integer", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    OccurredAt = table.Column<DateTime>(
                        type: "timestamp(4) without time zone",
                        precision: 4,
                        nullable: false
                    ),
                    ReleaseId = table.Column<int>(type: "integer", nullable: true),
                    ReleaseCollectionId = table.Column<int>(type: "integer", nullable: true),
                    EntityName = table.Column<string>(
                        type: "character varying(500)",
                        maxLength: 500,
                        nullable: false
                    ),
                    DistributionSiteRegistrationId = table.Column<int>(
                        type: "integer",
                        nullable: true
                    ),
                    DistributionSiteRegistrationName = table.Column<string>(
                        type: "character varying(100)",
                        maxLength: 100,
                        nullable: true
                    ),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Trigger = table.Column<int>(type: "integer", nullable: false),
                    Url = table.Column<string>(
                        type: "character varying(2000)",
                        maxLength: 2000,
                        nullable: true
                    ),
                    ForumPostingRuleName = table.Column<string>(
                        type: "character varying(200)",
                        maxLength: 200,
                        nullable: true
                    ),
                    TargetPath = table.Column<string>(
                        type: "character varying(500)",
                        maxLength: 500,
                        nullable: true
                    ),
                    ErrorMessage = table.Column<string>(
                        type: "character varying(2000)",
                        maxLength: 2000,
                        nullable: true
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ForumPostingActivities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ForumPostingActivities_DistributionSiteRegistrations_Distri~",
                        column: x => x.DistributionSiteRegistrationId,
                        principalTable: "DistributionSiteRegistrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull
                    );
                    table.ForeignKey(
                        name: "FK_ForumPostingActivities_ReleaseCollections_ReleaseCollection~",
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
