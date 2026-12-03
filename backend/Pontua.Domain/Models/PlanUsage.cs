namespace Pontua.Domain.Models;

/// <summary>
/// Uso da empresa frente aos limites (R-06, R-13): membros ativos, vagas reservadas em convites ativos
/// (<c>max_uses − accepted_count</c>), equipes não excluídas e cargos não arquivados.
/// </summary>
public sealed record PlanUsage(int Members, int ReservedSeats, int Teams, int Positions);
