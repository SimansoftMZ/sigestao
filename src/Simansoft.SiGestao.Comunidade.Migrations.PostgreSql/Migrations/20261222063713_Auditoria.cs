using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simansoft.SiGestao.Comunidade.Migrations.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261222063713_Auditoria : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RegistoAuditoria",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Momento = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: false),
                EmpresaId = table.Column<Guid>(type: "uuid", nullable: true),
                AutorId = table.Column<Guid>(type: "uuid", nullable: true),
                AfectadoId = table.Column<Guid>(type: "uuid", nullable: true),
                Origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                Correlacao = table.Column<Guid>(type: "uuid", nullable: false),
                Accao = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Entidade = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                EntidadeId = table.Column<Guid>(type: "uuid", nullable: true),
                Dados = table.Column<string>(type: "text", nullable: false),
                Versao = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RegistoAuditoria", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RegAud_Afectado_Momento",
            table: "RegistoAuditoria",
            columns: new[] { "AfectadoId", "Momento" });

        migrationBuilder.CreateIndex(
            name: "IX_RegAud_Empresa_Momento",
            table: "RegistoAuditoria",
            columns: new[] { "EmpresaId", "Momento" });

        migrationBuilder.CreateIndex(
            name: "IX_RegAud_Entidade",
            table: "RegistoAuditoria",
            column: "EntidadeId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RegistoAuditoria");
    }
}
