using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace back.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FiscalReferenceDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "references",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Authority = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_references", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_references_CompanyId_Kind_Code_StartsOn",
                schema: "fiscal",
                table: "references",
                columns: new[] { "CompanyId", "Kind", "Code", "StartsOn" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "references",
                schema: "fiscal");
        }
    }
}
