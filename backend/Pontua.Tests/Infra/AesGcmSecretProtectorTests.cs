using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Pontua.DTO.Settings;
using Pontua.Infra.AppServices;

namespace Pontua.Tests.Infra;

/// <summary>T052 (008, research R-10): AES-256-GCM do token do cartão salvo.</summary>
public class AesGcmSecretProtectorTests
{
    private static readonly byte[] KEY = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private static readonly byte[] OTHER_KEY = Enumerable.Range(101, 32).Select(i => (byte)i).ToArray();
    private const string TOKEN = "tok_8d2f1c6a-4b1e-4e7a-9a0f-cc12ab34ef56";

    private static AesGcmSecretProtector Sut(byte[]? key = null) => new(key ?? KEY);

    [Fact]
    public void Protect_ThenUnprotect_ShouldRoundTrip()
    {
        var sut = Sut();

        var cipher = sut.Protect(TOKEN);

        sut.TryUnprotect(cipher, out var plain).Should().BeTrue();
        plain.Should().Be(TOKEN);
    }

    [Fact]
    public void Protect_ShouldUseANewNonceEveryTime_AndNeverContainThePlaintext()
    {
        var sut = Sut();

        var first = sut.Protect(TOKEN);
        var second = sut.Protect(TOKEN);

        first.Should().NotBe(second);
        Convert.FromBase64String(first).Take(AesGcmSecretProtector.NONCE_BYTES)
            .Should().NotEqual(Convert.FromBase64String(second).Take(AesGcmSecretProtector.NONCE_BYTES));
        first.Should().NotContain(TOKEN);
        Encoding.UTF8.GetString(Convert.FromBase64String(first)).Should().NotContain(TOKEN);
    }

    [Fact]
    public void Protect_ShouldProduceNonceTagAndCipher()
    {
        var bytes = Convert.FromBase64String(Sut().Protect(TOKEN));

        bytes.Length.Should().Be(AesGcmSecretProtector.NONCE_BYTES + AesGcmSecretProtector.TAG_BYTES + Encoding.UTF8.GetByteCount(TOKEN));
    }

    [Theory]
    [InlineData(0)]   // nonce
    [InlineData(12)]  // tag
    [InlineData(30)]  // cifra
    public void TryUnprotect_ShouldFail_WhenTampered(int position)
    {
        var sut = Sut();
        var bytes = Convert.FromBase64String(sut.Protect(TOKEN));
        bytes[position] ^= 0x01;

        sut.TryUnprotect(Convert.ToBase64String(bytes), out var plain).Should().BeFalse();
        plain.Should().BeEmpty();
    }

    [Fact]
    public void TryUnprotect_ShouldFail_WithAnotherKey()
    {
        var cipher = Sut().Protect(TOKEN);

        Sut(OTHER_KEY).TryUnprotect(cipher, out var plain).Should().BeFalse();
        plain.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("não é base64!")]
    [InlineData("AAAA")] // curto demais
    public void TryUnprotect_ShouldFail_OnInvalidInput(string value)
    {
        Sut().TryUnprotect(value, out var plain).Should().BeFalse();
        plain.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_ShouldReadTheKeyFromSecuritySettings()
    {
        var settings = new SecuritySettings { SecretEncryptionKey = Convert.ToBase64String(KEY) };

        var sut = new AesGcmSecretProtector(Options.Create(settings));

        Sut().TryUnprotect(sut.Protect(TOKEN), out var plain).Should().BeTrue("mesma chave, mesmo resultado");
        plain.Should().Be(TOKEN);
    }

    [Fact]
    public void Constructor_ShouldRefuseAMissingOrWrongSizedKey()
    {
        var missing = () => new AesGcmSecretProtector(Options.Create(new SecuritySettings()));
        var shortKey = () => new AesGcmSecretProtector(new byte[16]);

        missing.Should().Throw<InvalidOperationException>().Which.Message.Should().NotContain("=");
        shortKey.Should().Throw<ArgumentException>();
    }
}
