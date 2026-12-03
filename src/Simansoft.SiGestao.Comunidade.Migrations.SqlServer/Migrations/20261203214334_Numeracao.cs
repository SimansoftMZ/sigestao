using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simansoft.SiGestao.Comunidade.Migrations.SqlServer.Migrations;

/// <inheritdoc />
public partial class _20261203214334_Numeracao : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Serie",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TipoDocumento = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                Codigo = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                Versao = table.Column<int>(type: "int", nullable: false),
                EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Serie", x => x.Id);
                table.UniqueConstraint("AK_Serie_Empresa", x => new { x.EmpresaId, x.Id });
                table.ForeignKey(
                    name: "FK_Serie_Empresa",
                    column: x => x.EmpresaId,
                    principalTable: "Empresa",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ContadorSerie",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SerieId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Ano = table.Column<int>(type: "int", nullable: false),
                UltimoNumero = table.Column<int>(type: "int", nullable: false),
                UltimaData = table.Column<DateOnly>(type: "date", nullable: false),
                Versao = table.Column<int>(type: "int", nullable: false),
                EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContadorSerie", x => x.Id);
                table.UniqueConstraint("AK_ContadorSerie_Empresa", x => new { x.EmpresaId, x.Id });
                table.ForeignKey(
                    name: "FK_ContadorSerie_Empresa",
                    column: x => x.EmpresaId,
                    principalTable: "Empresa",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ContadorSerie_Serie",
                    columns: x => new { x.EmpresaId, x.SerieId },
                    principalTable: "Serie",
                    principalColumns: new[] { "EmpresaId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ContadorSerie_Serie_Ano",
            table: "ContadorSerie",
            columns: new[] { "EmpresaId", "SerieId", "Ano" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Serie_Empresa_Tipo_Codigo",
            table: "Serie",
            columns: new[] { "EmpresaId", "TipoDocumento", "Codigo" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ContadorSerie");

        migrationBuilder.DropTable(
            name: "Serie");
    }
}
