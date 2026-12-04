using Pontua.DTO.Common;
using Pontua.DTO.Companies;
using Pontua.DTO.Invitations;

namespace Pontua.Domain.Interfaces;

/// <summary>Convites reutilizáveis por link (FR-013, FR-014, R-13).</summary>
public interface IInvitationService
{
    /// <summary>
    /// Convites criados no intervalo, do mais recente para o mais antigo (responsável: todos; gerente: os das equipes
    /// que gerencia; membro comum → 403), opcionalmente filtrados pela situação (<c>active</c>, <c>expired</c>,
    /// <c>revoked</c>) e pela equipe (gerente com equipe que não gerencia → 403).
    /// </summary>
    Task<List<InvitationInfo>> ListAsync(long companyId, long userId, DateRangeQuery? query, string? status, long? teamId = null);

    /// <summary>
    /// Gera um convite para o cargo, com equipe opcional (responsável) ou obrigatória e gerenciada (gerente: sem
    /// <c>teamId</c> → 400; equipe de outro gerente → 403); validade padrão de 7 dias; cargo ou equipe inexistente → 404.
    /// </summary>
    Task<InvitationInfo> CreateAsync(long companyId, long userId, InvitationInsertInfo info);

    /// <summary>Revoga o convite (responsável: qualquer um; gerente: só os das suas equipes); já revogado → sem efeito.</summary>
    Task RevokeAsync(long companyId, long userId, long invitationId);

    /// <summary>
    /// 007 (R-09): reenvia o email do convite (mesmas permissões da revogação). Sem email → 409
    /// <c>invitation_without_email</c>; revogado/expirado/esgotado → 409 <c>invitation_not_active</c>; menos de 60 s do
    /// envio anterior → 429 <c>invitation_email_too_soon</c> com <c>retryAfterSeconds</c>.
    /// </summary>
    Task<InvitationInfo> SendEmailAsync(long companyId, long userId, long invitationId);

    /// <summary>Dados públicos do convite (nome da empresa, cargo, equipe, situação); token inexistente → 404.</summary>
    Task<InvitationPublicInfo> GetPublicAsync(string token);

    /// <summary>
    /// Aceita o convite: novo membro ou reativação com o cargo do convite, incluído na equipe do convite (se houver e
    /// não estiver excluída). Membro ativo → 409; convite expirado ou
    /// revogado → 422; token inexistente → 404.
    /// </summary>
    /// <remarks>
    /// 007 (R-09): conta com email não validado e diferente do convite → 403 <c>email_not_verified</c>; igual → o email
    /// passa a validado e o resultado traz <c>auth</c> (token novo sem a restrição); nos demais casos <c>auth</c> é nulo.
    /// </remarks>
    Task<InvitationAcceptResult> AcceptAsync(string token, long userId);
}
