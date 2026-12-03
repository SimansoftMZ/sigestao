using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simansoft.SiGestao.Comunidade.Migrations.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261203210005_FusoEmpresa : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Fuso",
            table: "Empresa",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Fuso",
            table: "Empresa");
    }
}
