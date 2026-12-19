using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simansoft.SiGestao.Comunidade.Migrations.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261219152211_FormasEntrada : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ChaveAcesso",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UtilizadorId = table.Column<Guid>(type: "uuid", nullable: false),
                CredencialId = table.Column<byte[]>(type: "bytea", maxLength: 1024, nullable: false),
                ChavePublica = table.Column<byte[]>(type: "bytea", nullable: false),
                Contador = table.Column<long>(type: "bigint", nullable: false),
                Transportes = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                Aaguid = table.Column<byte[]>(type: "bytea", maxLength: 16, nullable: false),
                ElegivelCopia = table.Column<bool>(type: "boolean", nullable: false),
                ComCopia = table.Column<bool>(type: "boolean", nullable: false),
                UtilizadorVerificado = table.Column<bool>(type: "boolean", nullable: false),
                ObjectoAtestacao = table.Column<byte[]>(type: "bytea", nullable: false),
                ClientDataJson = table.Column<byte[]>(type: "bytea", nullable: false),
                Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                CriadaEm = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: false),
                UltimaUtilizacaoEm = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: true),
                Versao = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChaveAcesso", x => x.Id);
                table.ForeignKey(
                    name: "FK_ChaveAcesso_Utilizador",
                    column: x => x.UtilizadorId,
                    principalTable: "Utilizador",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "LoginExterno",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UtilizadorId = table.Column<Guid>(type: "uuid", nullable: false),
                Fornecedor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                ChaveFornecedor = table.Column<byte[]>(type: "bytea", maxLength: 1024, nullable: false),
                Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                CriadoEm = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: false),
                UltimaUtilizacaoEm = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: true),
                RemovidoEm = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: true),
                Versao = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LoginExterno", x => x.Id);
                table.ForeignKey(
                    name: "FK_LoginExterno_Utilizador",
                    column: x => x.UtilizadorId,
                    principalTable: "Utilizador",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ChaveAcesso_CredencialId",
            table: "ChaveAcesso",
            column: "CredencialId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ChaveAcesso_UtilizadorId",
            table: "ChaveAcesso",
            column: "UtilizadorId");

        migrationBuilder.CreateIndex(
            name: "IX_LoginExterno_Chave",
            table: "LoginExterno",
            columns: new[] { "Fornecedor", "ChaveFornecedor" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_LoginExterno_UtilizadorId",
            table: "LoginExterno",
            column: "UtilizadorId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ChaveAcesso");

        migrationBuilder.DropTable(
            name: "LoginExterno");
    }
}
