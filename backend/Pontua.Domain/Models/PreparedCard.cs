using Pontua.DTO.Payments;

namespace Pontua.Domain.Models;

/// <summary>
/// Cartão pronto para uma cobrança (008, R-10), montado por <c>ISavedCardService.PrepareAsync</c> só durante a
/// requisição: digitado, token recém-gerado (<c>saveCard</c>) ou token do cartão salvo (<c>useSavedCard</c>, decifrado
/// aqui). Nunca gravado, logado ou devolvido; <see cref="ToString"/> devolve <c>***</c>.
/// </summary>
public sealed class PreparedCard
{
    /// <summary>O que vai para a porta de pagamento.</summary>
    public GatewayCardPayment Card { get; init; } = new();

    /// <summary>Cobrança com o cartão salvo da empresa (<c>paid_with_saved_card</c>; recusa usa a mensagem do salvo).</summary>
    public bool UsesSavedCard { get; init; }

    /// <summary>Token gerado para salvar o cartão quando a cobrança for aceita (aprovada ou em análise).</summary>
    public GatewayCardToken? NewToken { get; init; }

    /// <summary>Cliente no provedor dono do token.</summary>
    public string? CustomerId { get; init; }

    /// <summary>
    /// <c>cardSaved</c> já decidido antes da cobrança: <c>false</c> quando a tokenização falhou (a compra segue com o
    /// cartão digitado); nulo quando não houve pedido para salvar ou o cartão salvo está desligado.
    /// </summary>
    public bool? CardSaved { get; init; }

    /// <summary>Bandeira conhecida antes da cobrança (cartão salvo ou token novo).</summary>
    public string? Brand { get; init; }

    /// <summary>Final conhecido antes da cobrança (cartão salvo ou token novo).</summary>
    public string? Last4 { get; init; }

    /// <summary>Há um token novo para gravar se a cobrança for aceita.</summary>
    public bool SaveRequested => NewToken != null;

    public override string ToString() => "***";
}
