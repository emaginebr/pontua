using Pontua.DTO.Payments;

namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Porta neutra dos avisos do provedor de pagamento (008, R-05): o controller conhece só o nome do header do token, a
/// autenticação (tempo constante) e o corpo já convertido para <see cref="PaymentWebhookInfo"/>. Formato e nome do
/// provedor ficam na implementação (camada de integração).
/// </summary>
public interface IPaymentWebhookAppService
{
    /// <summary>Header que traz o token do aviso.</summary>
    string TokenHeaderName { get; }

    /// <summary>Token confere com o configurado (comparação em tempo constante). Sem token configurado → <c>false</c>.</summary>
    bool IsAuthentic(string? presentedToken);

    /// <summary>Converte o corpo bruto do aviso; inválido ou vazio → <c>null</c> (nunca lança).</summary>
    PaymentWebhookInfo? Parse(ReadOnlySpan<byte> body);
}
