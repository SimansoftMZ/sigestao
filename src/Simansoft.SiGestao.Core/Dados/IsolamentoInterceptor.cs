using System.Linq.Expressions;
using System.Reflection;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Numeracao;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Recusa, antes de ir à base, as escritas em lote que atribuam <c>EmpresaId</c> ou ignorem o filtro «Empresa», e as queries com tracking que o ignorem (ADR 0015), e as escritas em lote sobre séries e contadores de numeração (ExecuteDelete; ExecuteUpdate, salvo só a <c>Versao</c> da série; ADR 0018) e sobre registos de auditoria (ADR 0024).</summary>
internal sealed class IsolamentoInterceptor : IQueryExpressionInterceptor
{
    internal static readonly IsolamentoInterceptor Instancia = new();

    /// <inheritdoc />
    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(queryExpression);
        ArgumentNullException.ThrowIfNull(eventData);

        var visitante = new Visitante();
        visitante.Visit(queryExpression);

        if (visitante.RecusaPorTipo is { } recusa)
        {
            throw new InvalidOperationException(recusa);
        }

        if (visitante.AtribuiEmpresaId)
        {
            throw new InvalidOperationException("Não é permitido atribuir a empresa numa actualização em lote.");
        }

        if (visitante.FormaDesconhecida)
        {
            throw new InvalidOperationException("Forma não reconhecida de actualização em lote; recusada.");
        }

        if (visitante.IgnoraFiltroEmpresa)
        {
            if (visitante.EscritaEmLote)
            {
                throw new InvalidOperationException("Uma escrita em lote não pode ignorar o filtro da empresa.");
            }

            if (visitante.AsTrackingPresente || !TrackingExteriorSemTracking(queryExpression))
            {
                throw new InvalidOperationException(
                    "Ler entre empresas exige IgnoreQueryFilters([\"Empresa\"]) com AsNoTracking na própria query.");
            }
        }

        return queryExpression;
    }

    // Segue a cadeia da fonte (Arguments[0]) sem entrar nos lambdas; sem operador de tracking não há garantia.
    private static bool TrackingExteriorSemTracking(Expression raiz)
    {
        while (raiz is MethodCallExpression { Arguments.Count: > 0 } chamada)
        {
            if (chamada.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
            {
                switch (chamada.Method.Name)
                {
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTracking):
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution):
                        return true;
                    case nameof(EntityFrameworkQueryableExtensions.AsTracking):
                        return false;
                }
            }

            raiz = chamada.Arguments[0];
        }

        return false;
    }

    private sealed class Visitante : ExpressionVisitor
    {
        public bool AtribuiEmpresaId { get; private set; }

        public bool IgnoraFiltroEmpresa { get; private set; }

        public bool EscritaEmLote { get; private set; }

        public bool AsTrackingPresente { get; private set; }

        public bool FormaDesconhecida { get; private set; }

        public string? RecusaPorTipo { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression no)
        {
            var metodo = no.Method;
            if (metodo.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
            {
                switch (metodo.Name)
                {
                    case nameof(EntityFrameworkQueryableExtensions.ExecuteDelete):
                        EscritaEmLote = true;
                        RecusaPorTipo ??= RecusaDoTipo(metodo, soVersao: false);
                        break;
                    case nameof(EntityFrameworkQueryableExtensions.ExecuteUpdate):
                        EscritaEmLote = true;
                        AtribuiEmpresaId |= TocaEmpresaId(no, out var soVersao);
                        RecusaPorTipo ??= RecusaDoTipo(metodo, soVersao);
                        FormaDesconhecida |= !FonteSemProjeccao(no.Arguments[0]);
                        break;
                    case nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters):
                        IgnoraFiltroEmpresa |= IgnoraEmpresa(no);
                        break;
                    case nameof(EntityFrameworkQueryableExtensions.AsTracking):
                        AsTrackingPresente = true;
                        break;
                }
            }

            return base.VisitMethodCall(no);
        }

        // O TSource do ExecuteDelete/ExecuteUpdate é o tipo das linhas escritas; um tipo base da série, do contador ou do registo de auditoria também conta.
        private static string? RecusaDoTipo(MethodInfo metodo, bool soVersao)
        {
            var tipo = metodo.GetGenericArguments()[0];
            if (tipo.IsAssignableFrom(typeof(Serie)))
            {
                return tipo == typeof(Serie) && soVersao
                    ? null
                    : "Uma série de numeração não se altera nem se apaga; em lote só se actualiza a Versao.";
            }

            if (tipo.IsAssignableFrom(typeof(ContadorSerie)))
            {
                return "Um contador de série não se altera nem se apaga em lote.";
            }

            return tipo.IsAssignableFrom(typeof(RegistoAuditoria))
                ? "Um registo de auditoria não se altera nem se apaga."
                : null;
        }

        // Uma projecção (Select, Join, ...) dá outro nome às colunas, e o seletor deixava de mostrar o EmpresaId.
        // Na fonte de um ExecuteUpdate só se aceitam operadores que mantêm a entidade.
        private static readonly HashSet<string> OperadoresDaFonte =
        [
            nameof(Queryable.Where), nameof(Queryable.OrderBy), nameof(Queryable.OrderByDescending),
            nameof(Queryable.ThenBy), nameof(Queryable.ThenByDescending), nameof(Queryable.Skip), nameof(Queryable.Take),
            nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters),
            nameof(EntityFrameworkQueryableExtensions.AsNoTracking),
            nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution),
            nameof(EntityFrameworkQueryableExtensions.AsTracking),
            nameof(EntityFrameworkQueryableExtensions.TagWith), nameof(EntityFrameworkQueryableExtensions.TagWithCallSite),
        ];

        private static bool FonteSemProjeccao(Expression fonte)
        {
            while (fonte is MethodCallExpression chamada)
            {
                var tipo = chamada.Method.DeclaringType;
                if ((tipo != typeof(Queryable) && tipo != typeof(EntityFrameworkQueryableExtensions))
                    || !OperadoresDaFonte.Contains(chamada.Method.Name))
                {
                    return false;
                }

                fonte = chamada.Arguments[0];
            }

            return true;
        }

        private static bool IgnoraEmpresa(MethodCallExpression no) =>
            no.Arguments.Count == 1
            || no.Arguments[1] is not ConstantExpression { Value: IEnumerable<string> nomes }
            || nomes.Contains(ModeloExtensions.FiltroEmpresa);

        // No EF Core 11 os setters chegam como new[] { new Tuple(seletor, valor), ... }; só o seletor interessa.
        private bool TocaEmpresaId(MethodCallExpression no, out bool soVersao)
        {
            var empresa = false;
            soVersao = false;
            if (no.Arguments[1] is NewArrayExpression { Expressions: var pares }
                && pares.All(p => p is NewExpression { Arguments.Count: > 0 }))
            {
                soVersao = pares.Count > 0;
                foreach (var par in pares.Cast<NewExpression>())
                {
                    empresa |= SeletorTocaEmpresaId(par.Arguments[0], out var versao);
                    soVersao &= versao;
                }
            }
            else
            {
                FormaDesconhecida = true;
            }

            return empresa;
        }

        // Só se aceita uma lambda (possivelmente num Quote) cujo corpo é uma cadeia de membros sobre o parâmetro.
        private bool SeletorTocaEmpresaId(Expression seletor, out bool soVersao)
        {
            soVersao = false;
            if (seletor is UnaryExpression { NodeType: ExpressionType.Quote, Operand: var interior })
            {
                seletor = interior;
            }

            if (seletor is not LambdaExpression { Parameters: [var parametro], Body: var corpo })
            {
                FormaDesconhecida = true;
                return false;
            }

            soVersao = corpo is MemberExpression { Member.Name: nameof(Entidade.Versao) } direito && direito.Expression == parametro;
            var empresa = false;
            while (corpo is MemberExpression membro)
            {
                empresa |= membro.Member.Name == nameof(EntidadeDeEmpresa.EmpresaId);
                corpo = membro.Expression!;
            }

            FormaDesconhecida |= corpo != parametro;
            return empresa;
        }
    }
}
