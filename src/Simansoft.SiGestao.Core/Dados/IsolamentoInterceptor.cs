using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Recusa, antes de ir à base, as escritas em lote que atribuam <c>EmpresaId</c> ou ignorem o filtro «Empresa», e as queries com tracking que o ignorem (ADR 0015).</summary>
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

        if (visitante.AtribuiEmpresaId)
        {
            throw new InvalidOperationException("Não é permitido atribuir a empresa numa actualização em lote.");
        }

        if (visitante.IgnoraFiltroEmpresa)
        {
            if (visitante.EscritaEmLote)
            {
                throw new InvalidOperationException("Uma escrita em lote não pode ignorar o filtro da empresa.");
            }

            var semTracking = visitante.Tracking
                ?? eventData.Context?.ChangeTracker.QueryTrackingBehavior == QueryTrackingBehavior.NoTracking;
            if (!semTracking)
            {
                throw new InvalidOperationException(
                    "Ler entre empresas exige IgnoreQueryFilters([\"Empresa\"]) com AsNoTracking na própria query.");
            }
        }

        return queryExpression;
    }

    private sealed class Visitante : ExpressionVisitor
    {
        public bool AtribuiEmpresaId { get; private set; }

        public bool IgnoraFiltroEmpresa { get; private set; }

        public bool EscritaEmLote { get; private set; }

        /// <summary>Verdadeiro se o operador de tracking mais exterior é sem tracking; nulo se não houver operador.</summary>
        public bool? Tracking { get; private set; }

        private bool _trackingFixado;

        protected override Expression VisitMethodCall(MethodCallExpression no)
        {
            var metodo = no.Method;
            if (metodo.DeclaringType == typeof(EntityFrameworkQueryableExtensions))
            {
                switch (metodo.Name)
                {
                    case nameof(EntityFrameworkQueryableExtensions.ExecuteDelete):
                        EscritaEmLote = true;
                        break;
                    case nameof(EntityFrameworkQueryableExtensions.ExecuteUpdate):
                        EscritaEmLote = true;
                        AtribuiEmpresaId |= TocaEmpresaId(no);
                        break;
                    case nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters):
                        IgnoraFiltroEmpresa |= IgnoraEmpresa(no);
                        break;
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTracking):
                    case nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution):
                        FixarTracking(true);
                        break;
                    case nameof(EntityFrameworkQueryableExtensions.AsTracking):
                        FixarTracking(false);
                        break;
                }
            }

            return base.VisitMethodCall(no);
        }

        // A visita é de fora para dentro, por isso o primeiro operador de tracking encontrado é o mais exterior.
        private void FixarTracking(bool semTracking)
        {
            if (!_trackingFixado)
            {
                _trackingFixado = true;
                Tracking = semTracking;
            }
        }

        private static bool IgnoraEmpresa(MethodCallExpression no) =>
            no.Arguments.Count == 1
            || (no.Arguments[1] is ConstantExpression { Value: IEnumerable<string> nomes }
                && nomes.Contains(ModeloExtensions.FiltroEmpresa));

        // No EF Core 11 os setters chegam como new[] { new Tuple(seletor, valor), ... }; só o seletor interessa.
        private static bool TocaEmpresaId(MethodCallExpression no)
        {
            var procura = new ProcuraEmpresaId();
            if (no.Arguments[1] is NewArrayExpression { Expressions: var pares })
            {
                foreach (var par in pares.OfType<NewExpression>())
                {
                    procura.Visit(par.Arguments[0]);
                }
            }

            return procura.Encontrou;
        }
    }

    private sealed class ProcuraEmpresaId : ExpressionVisitor
    {
        public bool Encontrou { get; private set; }

        protected override Expression VisitMember(MemberExpression no)
        {
            if (no.Member.Name == nameof(EntidadeDeEmpresa.EmpresaId))
            {
                Encontrou = true;
            }

            return base.VisitMember(no);
        }
    }
}
