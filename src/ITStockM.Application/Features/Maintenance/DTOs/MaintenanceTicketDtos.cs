namespace ITStockM.Application.Features.Maintenance.DTOs;

public sealed record MaintenanceTicketDto(
    int Id,
    int MaterielId,
    string ProblemDescription,
    int? ReportedByEmployeeId,
    string Status,
    string? Priority,
    decimal? Cost,
    DateTime ReportedAt,
    DateTime? ResolvedAt,
    string? Resolution);

public sealed record CreateMaintenanceTicketDto(
    int MaterielId,
    string ProblemDescription,
    int? ReportedByEmployeeId,
    string? Priority);

public sealed record UpdateMaintenanceTicketDto(
    string ProblemDescription,
    int? ReportedByEmployeeId,
    string Status,
    string? Priority,
    decimal? Cost,
    DateTime? ResolvedAt,
    string? Resolution);
