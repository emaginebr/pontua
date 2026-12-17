using Pontua.DTO.Approvals;
using Pontua.DTO.Punches;

namespace Pontua.Domain.Interfaces;

/// <summary>Painel de pendências e análise de marcações (FR-022d/e, FR-023 a FR-025).</summary>
public interface IApprovalService
{
    /// <summary>
    /// Painel (R-12): para cada (membro, dia) do intervalo em que o membro estava ativo e dentro do escopo
    /// (responsável: todos; gerente: colaboradores das equipes que gerencia, exceto ele mesmo), situação pela regra
    /// única do <c>DayIssueClassifier</c> (011): <c>pending</c> (alguma marcação pendente, inclusive hoje) &gt;
    /// <c>incomplete</c> (dia passado com marcações ímpares) &gt; <c>missing</c> (dia útil passado sem marcação). Dias
    /// decrescentes, membros por nome. Filtros: tipo, cargo e equipe (<c>teamId</c>: colaboradores atuais; gerente só
    /// com equipe que gerencia → 403). Membro comum → 403.
    /// </summary>
    Task<List<PendingPanelDay>> GetPanelAsync(long companyId, long userId, PanelQuery? query);

    /// <summary>
    /// Aprova uma marcação pendente (FR-024). Gerente analisando a própria marcação ou de membro fora das suas equipes
    /// → 403; já decidida (inclusive por decisão simultânea: atualização condicionada a <c>Pending</c>) → 409
    /// "Esta marcação já foi decidida.". Correção aprovada: a original vira <c>superseded</c> na mesma transação (409 se ela já
    /// não estiver <c>valid</c>/<c>approved</c>).
    /// </summary>
    Task<PunchInfo> ApproveAsync(long companyId, long userId, long punchId, ReviewInsertInfo? info);

    /// <summary>Rejeita uma marcação pendente, com motivo opcional (mesmas permissões de <see cref="ApproveAsync"/>).</summary>
    Task<PunchInfo> RejectAsync(long companyId, long userId, long punchId, ReviewInsertInfo? info);
}
