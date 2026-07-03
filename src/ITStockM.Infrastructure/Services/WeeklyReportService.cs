using System.Globalization;
using ITStockM.Application.Common.Interfaces;
using ITStockM.Domain.Entities;
using ITStockM.Domain.Enums;
using ITStockM.Services.Assignments;
using ITStockM.Services.DeliveryOrders;
using ITStockM.Services.Employees;
using ITStockM.Services.Interfaces;
using ITStockM.Services.Materiels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ITStockM.Services.Implementation;

namespace ITStockM.Infrastructure.Services;

public class WeeklyReportService : IWeeklyReportService
{
    private readonly IMaterielService _materielService;
    private readonly IAssignmentService _assignmentService;
    private readonly IDeliveryOrderService _deliveryOrderService;
    private readonly IMaintenanceService _maintenanceService;
    private readonly IEmployeeService _employeeService;
    private readonly IOptions<EmailOptions> _emailOptions;
    private readonly ILogger<WeeklyReportService> _logger;
    private static int? _lastSentWeekNumber;

    private static readonly string[] ManagerRoles = ["Admin", "IT", "Infrastructure", "PDR", "Purchasing"];

    public WeeklyReportService(
        IMaterielService materielService,
        IAssignmentService assignmentService,
        IDeliveryOrderService deliveryOrderService,
        IMaintenanceService maintenanceService,
        IEmployeeService employeeService,
        IOptions<EmailOptions> emailOptions,
        ILogger<WeeklyReportService> logger)
    {
        _materielService = materielService;
        _assignmentService = assignmentService;
        _deliveryOrderService = deliveryOrderService;
        _maintenanceService = maintenanceService;
        _employeeService = employeeService;
        _emailOptions = emailOptions;
        _logger = logger;
    }

    public bool HasPendingWeeklyReport()
    {
        var currentWeek = ISOWeek.GetWeekOfYear(DateTime.UtcNow);
        return currentWeek != _lastSentWeekNumber;
    }

    public void MarkReportSent()
    {
        _lastSentWeekNumber = ISOWeek.GetWeekOfYear(DateTime.UtcNow);
    }

    public async Task<byte[]> GenerateWeeklyReportPdfAsync()
    {
        var data = await GatherReportDataAsync();
        return BuildPdf(data);
    }

    public async Task GenerateAndSendWeeklyReportAsync()
    {
        _logger.LogInformation("Starting weekly report generation");

        var pdf = await GenerateWeeklyReportPdfAsync();
        await SendReportEmailAsync(pdf);

        MarkReportSent();
        _logger.LogInformation("Weekly report generated and sent successfully");
    }

    private async Task<WeeklyReportData> GatherReportDataAsync()
    {
        var now = DateTime.UtcNow;
        var weekStart = now.AddDays(-(int)now.DayOfWeek + (int)DayOfWeek.Monday);
        weekStart = weekStart.Date;
        var weekEnd = weekStart.AddDays(7);

        var matQuery = await _materielService.GetMateriels();
        var allMaterials = await matQuery.ToListAsync();

        var assignQuery = await _assignmentService.GetAssignments();
        var weeklyAssignments = await assignQuery
            .Include(a => a.AssignedEmployee)
            .Include(a => a.AssignmentMateriels)
            .Where(a => a.Date >= weekStart && a.Date < weekEnd)
            .OrderByDescending(a => a.Date)
            .ToListAsync();

        var deliveryQuery = await _deliveryOrderService.GetDeliveryOrders();
        var weeklyDeliveries = await deliveryQuery
            .Include(d => d.DeliveryOrderMateriels)
            .Include(d => d.Employee)
            .Where(d => d.Date >= weekStart && d.Date < weekEnd)
            .OrderByDescending(d => d.Date)
            .ToListAsync();

        var allTickets = await _maintenanceService.GetAllTicketsAsync();
        var ticketsCreated = allTickets.Count(t => t.ReportedAt >= weekStart && t.ReportedAt < weekEnd);
        var ticketsClosed = allTickets.Count(t => t.ResolvedAt >= weekStart && t.ResolvedAt < weekEnd);
        var openTickets = allTickets.Where(t => t.Status == MaintenanceTicketStatus.Open).ToList();

        var lowStockItems = allMaterials
            .Where(m => m.QuantityITStock + m.QuantityPDRStock <= 5 && m.LifecycleStatus != LifecycleStage.Retired)
            .OrderBy(m => m.QuantityITStock + m.QuantityPDRStock)
            .ToList();

        var expiredWarrantyItems = allMaterials
            .Where(m => m.Warranty < now && m.LifecycleStatus != LifecycleStage.Retired)
            .OrderBy(m => m.Warranty)
            .ToList();

        var lowHealthItems = allMaterials
            .Where(m => m.CurrentHealthScore < 50 && m.CurrentHealthScore != null && m.LifecycleStatus != LifecycleStage.Retired)
            .OrderBy(m => m.CurrentHealthScore)
            .ToList();

        return new WeeklyReportData
        {
            WeekStart = weekStart,
            WeekEnd = weekEnd,
            StockItems = allMaterials,
            WeeklyAssignments = weeklyAssignments,
            WeeklyDeliveries = weeklyDeliveries,
            TicketsCreated = ticketsCreated,
            TicketsClosed = ticketsClosed,
            OpenTickets = openTickets,
            LowStockItems = lowStockItems,
            ExpiredWarrantyItems = expiredWarrantyItems,
            LowHealthItems = lowHealthItems
        };
    }

    private byte[] BuildPdf(WeeklyReportData data)
    {
        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily("Arial"));

                page.Header().Element(h => ComposeHeader(h, data));
                page.Content().Element(c => ComposeContent(c, data));
                page.Footer().Element(ComposeFooter);
            });
        }).GeneratePdf();
    }

    private void ComposeHeader(IContainer container, WeeklyReportData data)
    {
        container.Column(col =>
        {
            col.Item().Row(row =>
            {
                row.AutoItem().Column(c =>
                {
                    c.Item().Text("ASTEELFLASH").Bold().FontSize(20).FontColor(Colors.Blue.Medium);
                    c.Item().Text("IT Stock Management").FontSize(11).FontColor(Colors.Grey.Medium);
                });
                row.RelativeItem();
                row.AutoItem().Column(c =>
                {
                    c.Item().AlignRight().Text("Rapport Hebdomadaire").Bold().FontSize(14).FontColor(Colors.Blue.Medium);
                    c.Item().AlignRight().Text($"Semaine du {data.WeekStart:dd/MM/yyyy} au {data.WeekEnd:dd/MM/yyyy}").FontSize(9).FontColor(Colors.Grey.Medium);
                    c.Item().AlignRight().Text($"Généré le {DateTime.UtcNow:dd/MM/yyyy à HH:mm}").FontSize(9).FontColor(Colors.Grey.Medium);
                });
            });

            col.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Colors.Blue.Medium);
        });
    }

    private void ComposeContent(IContainer container, WeeklyReportData data)
    {
        container.Column(col =>
        {
            col.Item().Element(c => ComposeSummaryCards(c, data));
            col.Item().PaddingVertical(5);
            col.Item().Element(c => ComposeStockTable(c, data));
            col.Item().PaddingVertical(5);
            col.Item().Element(c => ComposeWeeklyMovements(c, data));
            col.Item().PaddingVertical(5);
            col.Item().Element(c => ComposeCriticalItems(c, data));
        });
    }

    private void ComposeSummaryCards(IContainer container, WeeklyReportData data)
    {
        var totalItems = data.StockItems.Count;
        var totalItStock = data.StockItems.Sum(m => m.QuantityITStock);
        var totalPdrStock = data.StockItems.Sum(m => m.QuantityPDRStock);
        var openTicketCount = data.OpenTickets.Count;

        container.Row(row =>
        {
            row.RelativeItem().Padding(4).Element(c => SummaryCard(c, "Articles", totalItems.ToString("N0"), Colors.Blue.Medium));
            row.RelativeItem().Padding(4).Element(c => SummaryCard(c, "Stock IT", totalItStock.ToString("N0"), Colors.Green.Medium));
            row.RelativeItem().Padding(4).Element(c => SummaryCard(c, "Stock PDR", totalPdrStock.ToString("N0"), Colors.Orange.Medium));
            row.RelativeItem().Padding(4).Element(c => SummaryCard(c, "Tickets Ouverts", openTicketCount.ToString(), Colors.Red.Medium));
        });
    }

    private static void SummaryCard(IContainer container, string label, string value, string color)
    {
        var bgColor = color switch
        {
            "#2196F3" => "#E3F2FD",
            "#4CAF50" => "#E8F5E9",
            "#FF9800" => "#FFF3E0",
            "#F44336" => "#FFEBEE",
            _ => "#F5F5F5"
        };
        container.Border(1).BorderColor(color).Background(bgColor).Padding(12).Column(col =>
        {
            col.Item().Text(value).Bold().FontSize(22).FontColor(color);
            col.Item().Text(label).FontSize(9).FontColor("#616161");
        });
    }

    private void ComposeStockTable(IContainer container, WeeklyReportData data)
    {
        container.Column(col =>
        {
            col.Item().Text("1. ÉTAT DU STOCK").Bold().FontSize(13).FontColor(Colors.Blue.Medium);
            col.Item().PaddingVertical(4);

            var displayedItems = data.StockItems
                .OrderBy(m => m.MaterielName)
                .Take(30)
                .ToList();

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cd =>
                {
                    cd.RelativeColumn(3);
                    cd.RelativeColumn();
                    cd.RelativeColumn();
                    cd.RelativeColumn();
                    cd.RelativeColumn(2);
                });

                table.Header(h =>
                {
                    h.Cell().Background(Colors.Blue.Medium).Padding(6).Text("Matériel").Bold().FontSize(9).FontColor(Colors.White);
                    h.Cell().Background(Colors.Blue.Medium).Padding(6).Text("Stock IT").Bold().FontSize(9).FontColor(Colors.White).AlignRight();
                    h.Cell().Background(Colors.Blue.Medium).Padding(6).Text("Stock PDR").Bold().FontSize(9).FontColor(Colors.White).AlignRight();
                    h.Cell().Background(Colors.Blue.Medium).Padding(6).Text("Total").Bold().FontSize(9).FontColor(Colors.White).AlignRight();
                    h.Cell().Background(Colors.Blue.Medium).Padding(6).Text("Statut").Bold().FontSize(9).FontColor(Colors.White).AlignCenter();
                });

                foreach (var item in displayedItems)
                {
                    var total = item.QuantityITStock + item.QuantityPDRStock;
                    var bgColor = total <= 5 ? "#FFEBEE" : total <= 10 ? "#FFF3E0" : Colors.White;
                    var status = item.LifecycleStatus ?? "N/A";
                    var statusColor = status == "Retired" ? Colors.Red.Medium : status == "UnderMaintenance" ? Colors.Orange.Medium : Colors.Green.Medium;

                    table.Cell().Background(bgColor).Padding(5).Text(item.MaterielName).FontSize(8);
                    table.Cell().Background(bgColor).Padding(5).Text(item.QuantityITStock.ToString()).FontSize(8).AlignRight();
                    table.Cell().Background(bgColor).Padding(5).Text(item.QuantityPDRStock.ToString()).FontSize(8).AlignRight();
                    table.Cell().Background(bgColor).Padding(5).Text(total.ToString()).FontSize(8).AlignRight().Bold();
                    table.Cell().Background(bgColor).Padding(5).AlignCenter().Text(status).FontSize(8).FontColor(statusColor).Bold();
                }
            });

            if (displayedItems.Count < data.StockItems.Count)
            {
                col.Item().PaddingVertical(4).AlignRight().Text($"... et {data.StockItems.Count - displayedItems.Count} autres articles").FontSize(8).FontColor(Colors.Grey.Medium);
            }
        });
    }

    private void ComposeWeeklyMovements(IContainer container, WeeklyReportData data)
    {
        container.Column(col =>
        {
            col.Item().Text("2. MOUVEMENTS DE LA SEMAINE").Bold().FontSize(13).FontColor(Colors.Blue.Medium);
            col.Item().PaddingVertical(4);

            col.Item().Row(row =>
            {
                row.RelativeItem().Padding(3).Border(1).BorderColor("#E0E0E0").Padding(8).Column(c =>
                {
                    c.Item().Text("Affectations").Bold().FontSize(10);
                    c.Item().Text($"{data.WeeklyAssignments.Count} nouvelle(s)").FontSize(9).FontColor(Colors.Blue.Medium);
                });
                row.RelativeItem().Padding(3).Border(1).BorderColor("#E0E0E0").Padding(8).Column(c =>
                {
                    c.Item().Text("Livraisons").Bold().FontSize(10);
                    c.Item().Text($"{data.WeeklyDeliveries.Count} nouveau(x)").FontSize(9).FontColor(Colors.Green.Medium);
                });
                row.RelativeItem().Padding(3).Border(1).BorderColor("#E0E0E0").Padding(8).Column(c =>
                {
                    c.Item().Text("Tickets créés").Bold().FontSize(10);
                    c.Item().Text($"{data.TicketsCreated}").FontSize(9).FontColor(Colors.Orange.Medium);
                });
                row.RelativeItem().Padding(3).Border(1).BorderColor("#E0E0E0").Padding(8).Column(c =>
                {
                    c.Item().Text("Tickets résolus").Bold().FontSize(10);
                    c.Item().Text($"{data.TicketsClosed}").FontSize(9).FontColor(Colors.Green.Medium);
                });
            });

            if (data.WeeklyAssignments.Count > 0)
            {
                col.Item().PaddingVertical(6).Text("Affectations de la semaine :").Bold().FontSize(10);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn(2);
                        cd.RelativeColumn(2);
                        cd.RelativeColumn();
                        cd.RelativeColumn();
                    });

                    table.Header(h =>
                    {
                        h.Cell().Background("#EEEEEE").Padding(4).Text("Description").Bold().FontSize(8);
                        h.Cell().Background("#EEEEEE").Padding(4).Text("Employé").Bold().FontSize(8);
                        h.Cell().Background("#EEEEEE").Padding(4).Text("Matériels").Bold().FontSize(8).AlignRight();
                        h.Cell().Background("#EEEEEE").Padding(4).Text("Date").Bold().FontSize(8).AlignRight();
                    });

                    foreach (var a in data.WeeklyAssignments)
                    {
                        table.Cell().Padding(4).Text(a.Descipriton ?? "N/A").FontSize(8);
                        table.Cell().Padding(4).Text(a.AssignedEmployee?.FullName ?? "N/A").FontSize(8);
                        table.Cell().Padding(4).Text((a.AssignmentMateriels?.Count ?? 0).ToString()).FontSize(8).AlignRight();
                        table.Cell().Padding(4).Text(a.Date.ToString("dd/MM/yy")).FontSize(8).AlignRight();
                    }
                });
            }
        });
    }

    private void ComposeCriticalItems(IContainer container, WeeklyReportData data)
    {
        container.Column(col =>
        {
            col.Item().Text("3. MATÉRIEL CRITIQUE").Bold().FontSize(13).FontColor(Colors.Red.Medium);
            col.Item().PaddingVertical(4);

            col.Item().Row(row =>
            {
                row.RelativeItem().Padding(3).Border(1).BorderColor("#EF9A9A").Padding(8).Column(c =>
                {
                    c.Item().Text("Stock faible").Bold().FontSize(10).FontColor(Colors.Red.Medium);
                    c.Item().Text($"{data.LowStockItems.Count} article(s)").FontSize(9);
                });
                row.RelativeItem().Padding(3).Border(1).BorderColor("#FFCC80").Padding(8).Column(c =>
                {
                    c.Item().Text("Garantie expirée").Bold().FontSize(10).FontColor(Colors.Orange.Medium);
                    c.Item().Text($"{data.ExpiredWarrantyItems.Count} article(s)").FontSize(9);
                });
                row.RelativeItem().Padding(3).Border(1).BorderColor("#EF9A9A").Padding(8).Column(c =>
                {
                    c.Item().Text("Tickets ouverts").Bold().FontSize(10).FontColor(Colors.Red.Medium);
                    c.Item().Text($"{data.OpenTickets.Count}").FontSize(9);
                });
                row.RelativeItem().Padding(3).Border(1).BorderColor("#FFCC80").Padding(8).Column(c =>
                {
                    c.Item().Text("Santé < 50").Bold().FontSize(10).FontColor(Colors.Orange.Medium);
                    c.Item().Text($"{data.LowHealthItems.Count} article(s)").FontSize(9);
                });
            });

            if (data.LowStockItems.Count > 0)
            {
                col.Item().PaddingVertical(6);
                col.Item().Text("Articles en stock faible (total ≤ 5) :").Bold().FontSize(10).FontColor(Colors.Red.Medium);
                col.Item().PaddingVertical(3);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn(3);
                        cd.RelativeColumn();
                        cd.RelativeColumn();
                        cd.RelativeColumn();
                    });

                    table.Header(h =>
                    {
                        h.Cell().Background("#FFCDD2").Padding(4).Text("Matériel").Bold().FontSize(8);
                        h.Cell().Background("#FFCDD2").Padding(4).Text("Stock IT").Bold().FontSize(8).AlignRight();
                        h.Cell().Background("#FFCDD2").Padding(4).Text("Stock PDR").Bold().FontSize(8).AlignRight();
                        h.Cell().Background("#FFCDD2").Padding(4).Text("Total").Bold().FontSize(8).AlignRight();
                    });

                    foreach (var item in data.LowStockItems.Take(10))
                    {
                        table.Cell().Padding(4).Text(item.MaterielName).FontSize(8);
                        table.Cell().Padding(4).Text(item.QuantityITStock.ToString()).FontSize(8).AlignRight();
                        table.Cell().Padding(4).Text(item.QuantityPDRStock.ToString()).FontSize(8).AlignRight();
                        table.Cell().Padding(4).Text((item.QuantityITStock + item.QuantityPDRStock).ToString()).FontSize(8).AlignRight().Bold();
                    }
                });
            }

            if (data.OpenTickets.Count > 0)
            {
                col.Item().PaddingVertical(6);
                col.Item().Text("Tickets de maintenance ouverts :").Bold().FontSize(10).FontColor(Colors.Red.Medium);
                col.Item().PaddingVertical(3);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn();
                        cd.RelativeColumn(3);
                        cd.RelativeColumn();
                        cd.RelativeColumn();
                    });

                    table.Header(h =>
                    {
                        h.Cell().Background("#FFCDD2").Padding(4).Text("#").Bold().FontSize(8);
                        h.Cell().Background("#FFCDD2").Padding(4).Text("Matériel").Bold().FontSize(8);
                        h.Cell().Background("#FFCDD2").Padding(4).Text("Problème").Bold().FontSize(8);
                        h.Cell().Background("#FFCDD2").Padding(4).Text("Signalé le").Bold().FontSize(8).AlignRight();
                    });

                    foreach (var ticket in data.OpenTickets.Take(10))
                    {
                        table.Cell().Padding(4).Text($"#{ticket.Id}").FontSize(8);
                        table.Cell().Padding(4).Text(ticket.Materiel?.MaterielName ?? $"ID {ticket.MaterielId}").FontSize(8);
                        table.Cell().Padding(4).Text(ticket.ProblemDescription.Length > 60 ? ticket.ProblemDescription[..60] + "..." : ticket.ProblemDescription).FontSize(8);
                        table.Cell().Padding(4).Text(ticket.ReportedAt.ToString("dd/MM/yy")).FontSize(8).AlignRight();
                    }
                });
            }

            if (data.ExpiredWarrantyItems.Count > 0)
            {
                col.Item().PaddingVertical(6);
                col.Item().Text("Garanties expirées :").Bold().FontSize(10).FontColor(Colors.Orange.Medium);
                col.Item().PaddingVertical(3);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn(3);
                        cd.RelativeColumn();
                        cd.RelativeColumn();
                    });

                    table.Header(h =>
                    {
                        h.Cell().Background("#FFE0B2").Padding(4).Text("Matériel").Bold().FontSize(8);
                        h.Cell().Background("#FFE0B2").Padding(4).Text("Garantie").Bold().FontSize(8).AlignRight();
                        h.Cell().Background("#FFE0B2").Padding(4).Text("Expirée depuis").Bold().FontSize(8).AlignRight();
                    });

                    foreach (var item in data.ExpiredWarrantyItems.Take(10))
                    {
                        var daysOver = (DateTime.UtcNow - item.Warranty).Days;
                        table.Cell().Padding(4).Text(item.MaterielName).FontSize(8);
                        table.Cell().Padding(4).Text(item.Warranty.ToString("dd/MM/yyyy")).FontSize(8).AlignRight();
                        table.Cell().Padding(4).Text($"{daysOver} jours").FontSize(8).AlignRight();
                    }
                });
            }
        });
    }

    private void ComposeFooter(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().LineHorizontal(1).LineColor("#E0E0E0");
            col.Item().PaddingVertical(4).Row(row =>
            {
                row.AutoItem().Text("Rapport généré automatiquement par ITStockM").FontSize(7).FontColor(Colors.Grey.Medium);
                row.RelativeItem();
                row.AutoItem().Text($"Asteelflash © {DateTime.UtcNow.Year}").FontSize(7).FontColor(Colors.Grey.Medium);
            });
        });
    }

    private async Task SendReportEmailAsync(byte[] pdfBytes)
    {
        var opts = _emailOptions.Value;
        var managers = await GetManagerEmailsAsync();

        if (managers.Count == 0)
        {
            if (!string.IsNullOrWhiteSpace(opts.AdminEmail))
                managers.Add(opts.AdminEmail);
            else
            {
                _logger.LogWarning("No manager emails found and AdminEmail not configured. Skipping email.");
                return;
            }
        }

        var weekLabel = $"{DateTime.UtcNow.AddDays(-(int)DateTime.UtcNow.DayOfWeek + (int)DayOfWeek.Monday):dd/MM/yyyy}";
        var subject = $"[ITStockM] Rapport Hebdomadaire - Semaine du {weekLabel}";

        var body = $@"
<html>
<body style='font-family: Arial, sans-serif; padding: 20px;'>
    <h2 style='color: #0055a4;'>Rapport Hebdomadaire ITStockM</h2>
    <p>Bonjour,</p>
    <p>Veuillez trouver ci-joint le rapport hebdomadaire de gestion des stocks IT.</p>
    <p><strong>Période :</strong> Semaine du {weekLabel}</p>
    <p><strong>Généré le :</strong> {DateTime.UtcNow:dd/MM/yyyy à HH:mm} UTC</p>
    <hr style='border: 1px solid #eee;' />
    <p style='color: #666; font-size: 12px;'>
        Ce message est généré automatiquement par ITStockM - Asteelflash.<br/>
        Merci de ne pas répondre à cet email.
    </p>
</body>
</html>";

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress("ITStockM Reports", opts.FromEmail));
        foreach (var email in managers)
        {
            try { message.To.Add(MailboxAddress.Parse(email)); }
            catch { _logger.LogWarning("Skipping invalid manager email: {Email}", email); }
        }
        message.Subject = subject;

        var builder = new BodyBuilder
        {
            HtmlBody = body
        };
        builder.Attachments.Add($"Rapport_Hebdomadaire_{weekLabel.Replace("/", "-")}.pdf", pdfBytes, new ContentType("application", "pdf"));
        message.Body = builder.ToMessageBody();

        try
        {
            using var client = new SmtpClient();
            var ssl = opts.SmtpPort switch
            {
                465 => SecureSocketOptions.SslOnConnect,
                25 => SecureSocketOptions.None,
                _ => SecureSocketOptions.StartTls
            };

            await client.ConnectAsync(opts.SmtpServer, opts.SmtpPort, ssl);
            if (!string.IsNullOrEmpty(opts.Password))
                await client.AuthenticateAsync(opts.FromEmail, opts.Password);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);

            _logger.LogInformation("Weekly report PDF sent to {Count} manager(s): {Emails}", managers.Count, string.Join(", ", managers));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send weekly report email");
            throw;
        }
    }

    private async Task<List<string>> GetManagerEmailsAsync()
    {
        var employees = await _employeeService.GetEmployeesList();
        return employees
            .Where(e => e.Email != null && ManagerRoles.Contains(e.Role))
            .Select(e => e.Email!)
            .Distinct()
            .ToList();
    }

    internal class WeeklyReportData
    {
        public DateTime WeekStart { get; set; }
        public DateTime WeekEnd { get; set; }
        public List<Materiel> StockItems { get; set; } = [];
        public List<Assignment> WeeklyAssignments { get; set; } = [];
        public List<DeliveryOrder> WeeklyDeliveries { get; set; } = [];
        public int TicketsCreated { get; set; }
        public int TicketsClosed { get; set; }
        public List<MaintenanceTicket> OpenTickets { get; set; } = [];
        public List<Materiel> LowStockItems { get; set; } = [];
        public List<Materiel> ExpiredWarrantyItems { get; set; } = [];
        public List<Materiel> LowHealthItems { get; set; } = [];
    }
}
