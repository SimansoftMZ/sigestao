using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simansoft.SiGestao.Comunidade.Migrations.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261211093550_Identidade : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Perfil",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Administrador = table.Column<bool>(type: "boolean", nullable: false),
                Versao = table.Column<int>(type: "integer", nullable: false),
                EmpresaId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Perfil", x => x.Id);
                table.UniqueConstraint("AK_Perfil_Empresa", x => new { x.EmpresaId, x.Id });
                table.ForeignKey(
                    name: "FK_Perfil_Empresa",
                    column: x => x.EmpresaId,
                    principalTable: "Empresa",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Utilizador",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                EmailNormalizado = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Activo = table.Column<bool>(type: "boolean", nullable: false),
                AdministradorInstalacao = table.Column<bool>(type: "boolean", nullable: false),
                CarimboSeguranca = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                HashPalavraPasse = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                TentativasFalhadas = table.Column<int>(type: "integer", nullable: false),
                BloqueadoAte = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: true),
                MudarPalavraPasse = table.Column<bool>(type: "boolean", nullable: false),
                Versao = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Utilizador", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PerfilPermissao",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                PerfilId = table.Column<Guid>(type: "uuid", nullable: false),
                Permissao = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Versao = table.Column<int>(type: "integer", nullable: false),
                EmpresaId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PerfilPermissao", x => x.Id);
                table.UniqueConstraint("AK_PerfilPermissao_Empresa", x => new { x.EmpresaId, x.Id });
                table.ForeignKey(
                    name: "FK_PerfilPermissao_Empresa",
                    column: x => x.EmpresaId,
                    principalTable: "Empresa",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_PerfilPermissao_Perfil",
                    columns: x => new { x.EmpresaId, x.PerfilId },
                    principalTable: "Perfil",
                    principalColumns: new[] { "EmpresaId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Acesso",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UtilizadorId = table.Column<Guid>(type: "uuid", nullable: false),
                PerfilId = table.Column<Guid>(type: "uuid", nullable: false),
                Versao = table.Column<int>(type: "integer", nullable: false),
                EmpresaId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Acesso", x => x.Id);
                table.UniqueConstraint("AK_Acesso_Empresa", x => new { x.EmpresaId, x.Id });
                table.ForeignKey(
                    name: "FK_Acesso_Empresa",
                    column: x => x.EmpresaId,
                    principalTable: "Empresa",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Acesso_Perfil",
                    columns: x => new { x.EmpresaId, x.PerfilId },
                    principalTable: "Perfil",
                    principalColumns: new[] { "EmpresaId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Acesso_Utilizador",
                    column: x => x.UtilizadorId,
                    principalTable: "Utilizador",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Acesso_Empresa_Utilizador",
            table: "Acesso",
            columns: new[] { "EmpresaId", "UtilizadorId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Acesso_Perfil",
            table: "Acesso",
            columns: new[] { "EmpresaId", "PerfilId" });

        migrationBuilder.CreateIndex(
            name: "IX_Acesso_UtilizadorId",
            table: "Acesso",
            column: "UtilizadorId");

        migrationBuilder.CreateIndex(
            name: "IX_Perfil_EmpresaId_Nome",
            table: "Perfil",
            columns: new[] { "EmpresaId", "Nome" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PerfilPermissao_PerfilPerm",
            table: "PerfilPermissao",
            columns: new[] { "EmpresaId", "PerfilId", "Permissao" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Utilizador_EmailNormalizado",
            table: "Utilizador",
            column: "EmailNormalizado",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Acesso");

        migrationBuilder.DropTable(
            name: "PerfilPermissao");

        migrationBuilder.DropTable(
            name: "Utilizador");

        migrationBuilder.DropTable(
            name: "Perfil");
    }
}
