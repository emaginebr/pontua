using Pontua.Domain.Enums;

namespace Pontua.Domain.Models;

/// <summary>Feriado aplicado a um membro num dia (014, R-01): preenchido pelo resolver em <see cref="ResolvedSchedule.Holiday"/>.</summary>
public sealed record HolidayRef(long HolidayId, string Name, HolidayScope Scope);
