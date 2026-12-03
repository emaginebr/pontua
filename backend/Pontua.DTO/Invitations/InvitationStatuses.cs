namespace Pontua.DTO.Invitations;

/// <summary>Situação derivada do convite (data-model.md › invitations): revoked > expired > used > active.</summary>
public static class InvitationStatuses
{
    public const string ACTIVE = "active";
    public const string USED = "used";
    public const string EXPIRED = "expired";
    public const string REVOKED = "revoked";

    public static readonly IReadOnlyList<string> ALL = new[] { ACTIVE, USED, EXPIRED, REVOKED };
}
