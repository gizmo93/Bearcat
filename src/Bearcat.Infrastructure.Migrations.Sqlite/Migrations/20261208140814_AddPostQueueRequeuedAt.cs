using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bearcat.Infrastructure.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddPostQueueRequeuedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PostQueueRequeuedAt",
                table: "Releases",
                type: "TEXT",
                precision: 4,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "PostQueueRequeuedAt",
                table: "ReleaseCollections",
                type: "TEXT",
                precision: 4,
                nullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "PostQueueRequeuedAt", table: "Releases");

            migrationBuilder.DropColumn(name: "PostQueueRequeuedAt", table: "ReleaseCollections");
        }
    }
}
