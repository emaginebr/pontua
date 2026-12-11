namespace Pontua.Infra.Interfaces.AppServices;

/// <summary>
/// Cifragem de segredos guardados no banco (008, research R-10): hoje só o token do cartão salvo. Registrado apenas com
/// <c>Security:SecretEncryptionKey</c> presente; sem ele o cartão salvo fica desligado. Nenhum método loga o valor em
/// claro nem o cifrado.
/// </summary>
public interface ISecretProtector
{
    /// <summary>Cifra <paramref name="plaintext"/> (nonce novo a cada chamada) e devolve o texto para gravar.</summary>
    string Protect(string plaintext);

    /// <summary>
    /// Decifra o que <see cref="Protect"/> gerou. Texto adulterado, truncado, de outra chave ou em formato inválido →
    /// <c>false</c> (nunca lança e nunca devolve parte do conteúdo).
    /// </summary>
    bool TryUnprotect(string protectedValue, out string plaintext);
}
