using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Contexto da «distro» de teste: só o modelo base.</summary>
public sealed class ContextoApiTeste(DbContextOptions<ContextoApiTeste> opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)
    : SiGestaoDbContext(opcoes, empresaActual, contextoAuditoria);
