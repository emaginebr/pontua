using Pontua.Domain.Models;
using Pontua.DTO.Auth;

namespace Pontua.Domain.Interfaces;

/// <summary>
/// Validação do email por código de 6 dígitos (007, R-05, FR-008/FR-009/FR-015): HMAC-SHA256 do código com chave
/// derivada do <c>Jwt:Secret</c>, 15 min, 5 tentativas, reenvio ≥ 60 s e ≤ 5 por hora, envio imediato
/// (<c>IEmailOutbox.SendNowAsync</c>). O código nunca é gravado nem registrado em log.
/// </summary>
public interface IEmailVerificationService
{
    /// <summary>Primeiro código, logo após o cadastro. Nunca lança por falha do provedor: devolve <c>false</c>.</summary>
    Task<bool> SendInitialCodeAsync(User user);

    /// <summary>Novo código (o anterior deixa de valer). 409 já validado · 429 limites · 503 provedor fora.</summary>
    Task<EmailVerificationSentInfo> SendCodeAsync(long userId);

    /// <summary>Confere o código e marca o email como validado; devolve o usuário atualizado. 400 com o código do erro.</summary>
    Task<User> ConfirmAsync(long userId, EmailVerificationConfirmInfo info);

    /// <summary>Troca o email ainda não validado e envia código ao novo endereço. 409 em uso/já validado · 429 · 503.</summary>
    Task<EmailVerificationSentInfo> ChangeEmailAsync(long userId, EmailChangeInfo info);
}
