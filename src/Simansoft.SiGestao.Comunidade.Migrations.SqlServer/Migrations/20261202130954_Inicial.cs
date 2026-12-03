using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simansoft.SiGestao.Comunidade.Migrations.SqlServer.Migrations;

/// <inheritdoc />
public partial class _20261202130954_Inicial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Empresa",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Nome = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Pais = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false),
                NumeroFiscal = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Versao = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Empresa", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Empresa_Pais_NumeroFiscal",
            table: "Empresa",
            columns: new[] { "Pais", "NumeroFiscal" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Empresa");
    }
}
