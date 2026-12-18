namespace Pontua.Domain.Enums;

/// <summary>
/// Tipo da justificativa de um dia (012, data-model.md): os três têm o mesmo efeito (abono do dia); muda só o motivo
/// exibido. Na API, string camelCase (<c>dayOff</c>, <c>holiday</c>, <c>medical</c>).
/// </summary>
public enum JustificationType
{
    DayOff = 1,
    Holiday = 2,
    Medical = 3
}
