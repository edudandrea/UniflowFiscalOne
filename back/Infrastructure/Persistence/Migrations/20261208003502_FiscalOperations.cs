using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace back.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FiscalOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fiscal");

            migrationBuilder.CreateTable(
                name: "companies",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    TaxId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fiscal_companies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "documents",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccessKey = table.Column<string>(type: "text", nullable: false),
                    CompanyTaxId = table.Column<string>(type: "text", nullable: false),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Direction = table.Column<int>(type: "integer", nullable: false),
                    Total = table.Column<decimal>(type: "numeric", nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Xml = table.Column<string>(type: "text", nullable: false),
                    Analysis = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_documents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "simulations",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    OperationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Direction = table.Column<int>(type: "integer", nullable: false),
                    Base = table.Column<decimal>(type: "numeric", nullable: false),
                    Payable = table.Column<decimal>(type: "numeric", nullable: true),
                    Input = table.Column<string>(type: "jsonb", nullable: false),
                    Result = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_simulations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "tax_rules",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<int>(type: "integer", nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    DestinationState = table.Column<string>(type: "text", nullable: true),
                    DestinationCityCode = table.Column<int>(type: "integer", nullable: true),
                    Ncm = table.Column<string>(type: "text", nullable: true),
                    Classification = table.Column<string>(type: "text", nullable: true),
                    Cfop = table.Column<string>(type: "text", nullable: true),
                    Rate = table.Column<decimal>(type: "numeric", nullable: false),
                    Reduction = table.Column<decimal>(type: "numeric", nullable: false),
                    LegalBasis = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tax_rules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "workspace_items",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InternalCode = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Data = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workspace_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "audit_findings",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Item = table.Column<int>(type: "integer", nullable: false),
                    Severity = table.Column<string>(type: "text", nullable: false),
                    Message = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Resolution = table.Column<string>(type: "text", nullable: true),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_findings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_audit_findings_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "fiscal",
                        principalTable: "documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "credits",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tax = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_credits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_credits_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "fiscal",
                        principalTable: "documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "workspace_costs",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Total = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workspace_costs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_workspace_costs_workspace_items_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "catalog",
                        principalTable: "workspace_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "credit_events",
                schema: "fiscal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreditId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_credit_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_credit_events_credits_CreditId",
                        column: x => x.CreditId,
                        principalSchema: "fiscal",
                        principalTable: "credits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_findings_CompanyId_Status",
                schema: "fiscal",
                table: "audit_findings",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_findings_DocumentId",
                schema: "fiscal",
                table: "audit_findings",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_companies_TaxId",
                schema: "fiscal",
                table: "companies",
                column: "TaxId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_credit_events_CompanyId_CreditId_RecordedAt",
                schema: "fiscal",
                table: "credit_events",
                columns: new[] { "CompanyId", "CreditId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_credit_events_CreditId",
                schema: "fiscal",
                table: "credit_events",
                column: "CreditId");

            migrationBuilder.CreateIndex(
                name: "IX_credits_CompanyId_Status",
                schema: "fiscal",
                table: "credits",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_credits_DocumentId",
                schema: "fiscal",
                table: "credits",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_documents_CompanyId_AccessKey",
                schema: "fiscal",
                table: "documents",
                columns: new[] { "CompanyId", "AccessKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_documents_CompanyId_ImportedAt",
                schema: "fiscal",
                table: "documents",
                columns: new[] { "CompanyId", "ImportedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_simulations_CompanyId_RecordedAt",
                schema: "fiscal",
                table: "simulations",
                columns: new[] { "CompanyId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_tax_rules_CompanyId_Code_StartsOn_EndsOn",
                schema: "fiscal",
                table: "tax_rules",
                columns: new[] { "CompanyId", "Code", "StartsOn", "EndsOn" });

            migrationBuilder.CreateIndex(
                name: "IX_workspace_costs_ItemId_RecordedAt",
                schema: "catalog",
                table: "workspace_costs",
                columns: new[] { "ItemId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_workspace_items_InternalCode",
                schema: "catalog",
                table: "workspace_items",
                column: "InternalCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_findings",
                schema: "fiscal");

            migrationBuilder.DropTable(
                name: "companies",
                schema: "fiscal");

            migrationBuilder.DropTable(
                name: "credit_events",
                schema: "fiscal");

            migrationBuilder.DropTable(
                name: "simulations",
                schema: "fiscal");

            migrationBuilder.DropTable(
                name: "tax_rules",
                schema: "fiscal");

            migrationBuilder.DropTable(
                name: "workspace_costs",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "credits",
                schema: "fiscal");

            migrationBuilder.DropTable(
                name: "workspace_items",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "documents",
                schema: "fiscal");
        }
    }
}
