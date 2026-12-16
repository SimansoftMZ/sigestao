using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Simansoft.SiGestao.Comunidade.Migrations.PostgreSql.Migrations;

/// <inheritdoc />
public partial class _20261216180019_AutoRegisto : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "EmailConfirmado",
            table: "Utilizador",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "Convite",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                EmailNormalizado = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                PerfilId = table.Column<Guid>(type: "uuid", nullable: true),
                ConvidadoPorId = table.Column<Guid>(type: "uuid", nullable: false),
                ExpiraEm = table.Column<DateTime>(type: "timestamp(6) with time zone", precision: 6, nullable: false),
                Estado = table.Column<int>(type: "integer", nullable: false),
                Versao = table.Column<int>(type: "integer", nullable: false),
                EmpresaId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Convite", x => x.Id);
                table.UniqueConstraint("AK_Convite_Empresa", x => new { x.EmpresaId, x.Id });
                table.ForeignKey(
                    name: "FK_Convite_ConvidadoPor",
                    column: x => x.ConvidadoPorId,
                    principalTable: "Utilizador",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Convite_Empresa",
                    column: x => x.EmpresaId,
                    principalTable: "Empresa",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Convite_Perfil",
                    columns: x => new { x.EmpresaId, x.PerfilId },
                    principalTable: "Perfil",
                    principalColumns: new[] { "EmpresaId", "Id" });
            });

        migrationBuilder.CreateIndex(
            name: "IX_Convite_ConvidadoPorId",
            table: "Convite",
            column: "ConvidadoPorId");

        migrationBuilder.CreateIndex(
            name: "IX_Convite_Empresa_Email",
            table: "Convite",
            columns: new[] { "EmpresaId", "EmailNormalizado" });

        migrationBuilder.CreateIndex(
            name: "IX_Convite_Perfil",
            table: "Convite",
            columns: new[] { "EmpresaId", "PerfilId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Convite");

        migrationBuilder.DropColumn(
            name: "EmailConfirmado",
            table: "Utilizador");
    }
}
