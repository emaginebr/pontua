using Pontua.DTO.Justifications;
using Pontua.DTO.Punches;

namespace Pontua.Domain.Interfaces;

/// <summary>Justificativas de dia — dispensa, feriado e justificativa médica (012, contracts/api.md).</summary>
public interface IDayJustificationService
{
    /// <summary>
    /// O próprio membro pede a justificativa de um dia seu: nasce <c>pending</c> (ou <c>approved</c> se for o dono).
    /// 400 se tipo/nota inválidos, dia fora do vínculo ou que não é de trabalho; 409 se já há ativa no dia.
    /// </summary>
    Task<DayJustificationInfo> CreateForSelfAsync(long companyId, long userId, DayJustificationInsertInfo info);

    /// <summary>
    /// Quem supervisiona o membro justifica um dia dele: nasce <c>approved</c>. 403 se não supervisiona (ou se é ele
    /// mesmo sem ser o dono); 404 membro inexistente; 400/409 como em <see cref="CreateForSelfAsync"/>.
    /// </summary>
    Task<DayJustificationInfo> CreateForMemberAsync(long companyId, long userId, long memberId, DayJustificationInsertInfo info);

    /// <summary>Aprova um pedido aguardando (regra de análise das marcações). 403 sem permissão; 409 se já decidido.</summary>
    Task<DayJustificationInfo> ApproveAsync(long companyId, long userId, long justificationId, ReviewInsertInfo? info);

    /// <summary>Recusa um pedido aguardando, com motivo opcional. 403 sem permissão; 409 se já decidido.</summary>
    Task<DayJustificationInfo> RejectAsync(long companyId, long userId, long justificationId, ReviewInsertInfo? info);

    /// <summary>
    /// O autor cancela o próprio pedido aguardando; quem supervisiona remove um aguardando ou aprovado. Vira
    /// <c>cancelled</c>. 403 sem permissão; 409 se já recusada/cancelada.
    /// </summary>
    Task<DayJustificationInfo> RemoveAsync(long companyId, long userId, long justificationId);
}
