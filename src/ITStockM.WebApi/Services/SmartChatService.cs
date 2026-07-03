using System.Text.RegularExpressions;
using ITStockM.Application.Common.Interfaces;
using ITStockM.Domain.Entities;
using ITStockM.Services.Assignments;
using ITStockM.Services.Employees;
using ITStockM.Services.Interfaces;
using ITStockM.Services.Maintenance;
using ITStockM.Services.Materiels;
using ITStockM.Services.Projects;
using ITStockM.Services.Suppliers;
using Microsoft.EntityFrameworkCore;

namespace ITStockM.WebApi.Services;

public class SmartChatService
{
    private readonly IMaterielService _materielService;
    private readonly IEmployeeService _employeeService;
    private readonly IAssignmentService _assignmentService;
    private readonly IMaintenanceService _maintenanceService;
    private readonly IProjectService _projectService;
    private readonly ISupplierService _supplierService;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<SmartChatService> _logger;

    public SmartChatService(
        IMaterielService materielService,
        IEmployeeService employeeService,
        IAssignmentService assignmentService,
        IMaintenanceService maintenanceService,
        IProjectService projectService,
        ISupplierService supplierService,
        ICurrentUserService currentUserService,
        ILogger<SmartChatService> logger)
    {
        _materielService = materielService;
        _employeeService = employeeService;
        _assignmentService = assignmentService;
        _maintenanceService = maintenanceService;
        _projectService = projectService;
        _supplierService = supplierService;
        _currentUserService = currentUserService;
        _logger = logger;
        _intents = InitializeIntents();
    }

    public async Task<SmartChatResult> ProcessMessageAsync(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return new SmartChatResult("Veuillez entrer un message.");
        }

        var normalized = message.Trim().Normalize().ToLowerInvariant();

        foreach (var intent in _intents)
        {
            var match = intent.Pattern.Match(normalized);
            if (!match.Success) continue;
            try
            {
                return await intent.Handler(normalized, match);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing intent for message: {Message}", message);
                return new SmartChatResult(
                    "Désolé, une erreur s'est produite lors du traitement de votre demande. Veuillez réessayer.");
            }
        }

        return new SmartChatResult(GetDefaultHelpMessage());
    }

    private static string GetUserDisplayName()
    {
        return "vous";
    }

    private readonly List<IntentDefinition> _intents;

    private List<IntentDefinition> InitializeIntents()
    {
        return
        [
            new IntentDefinition(new Regex(@"^(bonjour|salut|hello|hey|coucou|bonsoir|hi|salu)\b"),
                async (_, _) => new SmartChatResult(
                    "Bonjour ! Je suis l'assistant virtuel ITStockM. 🤖\n\n" +
                    "Je peux vous aider à :\n" +
                    "• Rechercher du matériel, des employés\n" +
                    "• Voir les stocks, les affectations\n" +
                    "• Suivre les tickets de maintenance\n" +
                    "• Naviguer dans l'application\n\n" +
                    "Tapez **\"aide\"** pour voir toutes mes capacités.")),

            new IntentDefinition(new Regex(@"(aide|help|que (fais|peux)|commandes|capacités|capacites|que sais-tu|what can you|comment|utilisation)"),
                async (_, _) => new SmartChatResult(GetHelpMessage())),

            new IntentDefinition(new Regex(@"(combien|nombre|total).*(matériel|matériels|article|articles|assets|actifs|équipement|equipement)"),
                async (_, _) =>
                {
                    var query = await _materielService.GetMateriels();
                    var total = await query.CountAsync();
                    var itStock = await query.SumAsync(m => m.QuantityITStock);
                    var pdrStock = await query.SumAsync(m => m.QuantityPDRStock);
                    var retired = await query.CountAsync(m => m.LifecycleStatus == "Retired");
                    return new SmartChatResult(
                        $"📊 **Inventaire global**\n\n" +
                        $"• Total d'articles référencés : **{total}**\n" +
                        $"• Stock IT : **{itStock}** unités\n" +
                        $"• Stock PDR : **{pdrStock}** unités\n" +
                        $"• Articles retirés : **{retired}**");
                }),

            new IntentDefinition(new Regex(@"(liste|affiche|montre|tous?|toutes?|lister|voir).*(matériel|matériels|article|inventaire|équipement|equipement|stock)"),
                async (_, _) =>
                {
                    var query = await _materielService.GetMateriels();
                    var items = await query
                        .OrderBy(m => m.MaterielName)
                        .Take(15)
                        .ToListAsync();
                    if (items.Count == 0)
                        return new SmartChatResult("Aucun matériel trouvé.");
                    var response = "**Liste du matériel** (15 premiers) :\n\n";
                    foreach (var item in items)
                    {
                        response += $"• **{item.MaterielName}** ({item.Type}) - Stock IT: {item.QuantityITStock}, PDR: {item.QuantityPDRStock}\n";
                    }
                    response += $"\n*Tapez \"cherche [nom]\" pour rechercher un matériel spécifique.*";
                    return new SmartChatResult(response);
                }),

            new IntentDefinition(new Regex(@"(stock bas|rupture|épuisé|epuise|plus de stock|réapprovisionner|reaugmenter|manquant|faible stock)"),
                async (_, _) =>
                {
                    var query = await _materielService.GetMateriels();
                    var lowStockItems = await query
                        .Where(m => m.QuantityITStock + m.QuantityPDRStock <= 2)
                        .OrderBy(m => m.QuantityITStock + m.QuantityPDRStock)
                        .ToListAsync();
                    if (lowStockItems.Count == 0)
                        return new SmartChatResult("✅ Tous les articles ont un stock suffisant.");
                    var response = "⚠️ **Articles en stock faible** :\n\n";
                    foreach (var item in lowStockItems)
                    {
                        var total = item.QuantityITStock + item.QuantityPDRStock;
                        response += $"• **{item.MaterielName}** - Stock total: **{total}** (IT: {item.QuantityITStock}, PDR: {item.QuantityPDRStock})\n";
                    }
                    response += $"\n{lowStockItems.Count} article(s) nécessitent un réapprovisionnement.";
                    return new SmartChatResult(response);
                }),

            new IntentDefinition(new Regex(@"(stock|quantité|quantite|disponible|combien)\s+(?:de|d'|du|des|d)?\s*(.+)|combien\s*.+\s*(?:de|d'|du|des|d)?\s*(.+)"),
                async (_, match) =>
                {
                    var searchTerm = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
                    if (string.IsNullOrWhiteSpace(searchTerm))
                        return new SmartChatResult("Quel article souhaitez-vous consulter ?");
                    var query = await _materielService.GetMateriels();
                    var items = await query
                        .Where(m => m.MaterielName.Contains(searchTerm))
                        .ToListAsync();
                    if (items.Count == 0)
                    {
                        var allItems = await query.OrderBy(m => m.MaterielName).Select(m => m.MaterielName).ToListAsync();
                        var suggestions = allItems.Where(n => n.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).Take(5).ToList();
                        var msg = $"Aucun article trouvé pour \"{searchTerm.Trim()}\".";
                        if (suggestions.Count > 0)
                            msg += $"\n\nSuggestions : {string.Join(", ", suggestions)}";
                        return new SmartChatResult(msg);
                    }
                    var response = $"**Stock pour \"{searchTerm.Trim()}\"** :\n\n";
                    foreach (var item in items)
                    {
                        var warrantyStatus = item.Warranty > DateTime.UtcNow ? "✅ Sous garantie" : "⚠️ Garantie expirée";
                        response += $"• **{item.MaterielName}**\n" +
                                    $"  - Stock IT : **{item.QuantityITStock}**\n" +
                                    $"  - Stock PDR : **{item.QuantityPDRStock}**\n" +
                                    $"  - En réparation : **{item.Repairing_Quantity}**\n" +
                                    $"  - Irréparable : **{item.IrreparableQuantity}**\n" +
                                    $"  - Statut : {item.LifecycleStatus ?? "N/A"}\n" +
                                    $"  - Garantie : {item.Warranty:dd/MM/yyyy} ({warrantyStatus})\n\n";
                    }
                    return new SmartChatResult(response);
                }),

            new IntentDefinition(new Regex(@"(cherche|trouve|recherche|rechercher)\s+(.+)|matériel\s+(.+)"),
                async (_, match) =>
                {
                    var searchTerm = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
                    if (string.IsNullOrWhiteSpace(searchTerm))
                        return new SmartChatResult("Que souhaitez-vous rechercher ?");
                    var query = await _materielService.GetMateriels();
                    var items = await query
                        .Where(m => m.MaterielName.Contains(searchTerm) || m.Type.Contains(searchTerm))
                        .Take(10)
                        .ToListAsync();
                    if (items.Count == 0)
                        return new SmartChatResult($"Aucun résultat pour \"{searchTerm.Trim()}\".");
                    var response = $"🔍 **Résultats pour \"{searchTerm.Trim()}\"** :\n\n";
                    foreach (var item in items)
                    {
                        response += $"• **{item.MaterielName}** ({item.Type})" +
                                    $" - S/N: {item.SerialNumber ?? "N/A"}" +
                                    $" - Stock: {item.QuantityITStock + item.QuantityPDRStock}" +
                                    $" - État: {item.LifecycleStatus ?? "N/A"}\n";
                    }
                    return new SmartChatResult(response);
                }),

            new IntentDefinition(new Regex(@"affectation|affectations|assignment|assignments|liste affectation|liste assignment"),
                async (_, _) =>
                {
                    var query = await _assignmentService.GetAssignments();
                    var items = await query
                        .Include(a => a.AssignedTo)
                        .Include(a => a.AssignmentMateriels)
                        .ThenInclude(am => am.Materiel)
                        .OrderByDescending(a => a.Date)
                        .Take(10)
                        .ToListAsync();
                    if (items.Count == 0)
                        return new SmartChatResult("Aucune affectation trouvée.");
                    var response = "📋 **Dernières affectations** (10 dernières) :\n\n";
                    foreach (var item in items)
                    {
                        var employeeName = item.AssignedEmployee?.FullName ?? "N/A";
                        var materielCount = item.AssignmentMateriels?.Count ?? 0;
                        response += $"• **{item.Descipriton ?? "N/A"}** - {employeeName} ({materielCount} matériel(s)) - {item.Date:dd/MM/yyyy}\n";
                    }
                    response += "\n*Consultez la page des affectations pour plus de détails.*";
                    return new SmartChatResult(response, "/assignments");
                }),

            new IntentDefinition(new Regex(@"(employé|employe|employee|employés|employes|collègue|collègues|utilisateur)\s+(.+)|cherche.*employé?(.+)"),
                async (_, match) =>
                {
                    var searchTerm = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
                    if (string.IsNullOrWhiteSpace(searchTerm))
                        return new SmartChatResult("Quel employé souhaitez-vous rechercher ?");
                    var employees = await _employeeService.GetEmployeesList();
                    var results = employees
                        .Where(e => (e.FullName?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ?? false)
                                 || (e.Email?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ?? false)
                                 || (e.Service?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ?? false))
                        .Take(10)
                        .ToList();
                    if (results.Count == 0)
                        return new SmartChatResult($"Aucun employé trouvé pour \"{searchTerm.Trim()}\".");
                    var response = $"👤 **Employés trouvés pour \"{searchTerm.Trim()}\"** :\n\n";
                    foreach (var emp in results)
                    {
                        response += $"• **{emp.FullName}** - {emp.Post} - {emp.Service} - {emp.Email ?? "N/A"} (Rôle: {emp.Role})\n";
                    }
                    return new SmartChatResult(response);
                }),

            new IntentDefinition(new Regex(@"(maintenance|ticket|tickets|réparation|reparation|panne|reparer|maintenance)"),
                async (_, _) =>
                {
                    var openCount = await _maintenanceService.GetOpenTicketCountAsync();
                    var allTickets = await _maintenanceService.GetAllTicketsAsync();
                    var count = allTickets.Count();
                    return new SmartChatResult(
                        $"🔧 **Service Maintenance**\n\n" +
                        $"• Tickets ouverts : **{openCount}**\n" +
                        $"• Total des tickets : **{count}**\n\n" +
                        "*Tapez \"tickets ouverts\" pour voir le détail.*",
                        "/maintenance");
                }),

            new IntentDefinition(new Regex(@"(ticket.*(ouvert|en cours|open)|combien.*maintenance|voir.*ticket|liste.*ticket)"),
                async (_, _) =>
                {
                    var tickets = await _maintenanceService.GetAllTicketsAsync();
                    var openTickets = tickets.Where(t => t.Status == Domain.Enums.MaintenanceTicketStatus.Open).Take(10).ToList();
                    if (openTickets.Count == 0)
                        return new SmartChatResult("✅ Aucun ticket de maintenance ouvert actuellement.");
                    var response = $"🔧 **Tickets de maintenance ouverts** ({openTickets.Count}) :\n\n";
                    foreach (var ticket in openTickets)
                    {
                        var materiel = ticket.Materiel?.MaterielName ?? $"ID {ticket.MaterielId}";
                        response += $"• **#{ticket.Id}** - {materiel}\n" +
                                    $"  Problème: {ticket.ProblemDescription?.Truncate(100)}\n" +
                                    $"  Signalé le: {ticket.ReportedAt:dd/MM/yyyy HH:mm}\n\n";
                    }
                    return new SmartChatResult(response, "/maintenance");
                }),

            new IntentDefinition(new Regex(@"(qui suis-je|mon rôle|mon role|mes infos|mes informations|mon profil|profil|informations personnelles|qui je suis)"),
                async (_, _) =>
                {
                    var isAuth = _currentUserService.IsAuthenticated;
                    if (!isAuth)
                        return new SmartChatResult("Vous n'êtes pas connecté.");
                    var userName = _currentUserService.UserName ?? "Utilisateur";
                    return new SmartChatResult(
                        $"👤 **Vos informations**\n\n" +
                        $"• Nom d'utilisateur : **{userName}**\n" +
                        $"• ID : **{_currentUserService.UserId ?? "N/A"}**\n" +
                        $"• Authentifié : ✅ Oui\n\n" +
                        $"*Consultez la page Employés pour plus de détails.*");
                }),

            new IntentDefinition(new Regex(@"(va (sur|vers|à|au|aux|dans|a la|sur la)|ouvre|navigue|affiche page|acceder|redirige|va voir)(.*)"),
                async (_, match) =>
                {
                    var destination = match.Groups[3].Value.Trim();
                    if (string.IsNullOrWhiteSpace(destination))
                        return new SmartChatResult("Où souhaitez-vous aller ? (ex: \"va vers dashboard\", \"ouvre maintenance\")");
                    var route = ResolvePageRoute(destination);
                    if (route == null)
                        return new SmartChatResult($"Désolé, je n'ai pas trouvé la page \"{destination}\".\n\nPages disponibles : dashboard, matériels, affectations, maintenance, employés, projets, fournisseurs, demandes, livraisons, infrastructure.");
                    return new SmartChatResult($"Je vous redirige vers **{GetPageName(route)}**...", route);
                }),

            new IntentDefinition(new Regex(@"(statistiques|dashboard|stat|stats|tableau de bord|kpi|chiffres)"),
                async (_, _) =>
                {
                    var matQuery = await _materielService.GetMateriels();
                    var totalMateriels = await matQuery.CountAsync();
                    var totalItStock = await matQuery.SumAsync(m => m.QuantityITStock);
                    var totalPdrStock = await matQuery.SumAsync(m => m.QuantityPDRStock);
                    var assignQuery = await _assignmentService.GetAssignments();
                    var recentAssignments = await assignQuery.CountAsync(a => a.Date >= DateTime.UtcNow.AddMonths(-1));
                    var openTickets = await _maintenanceService.GetOpenTicketCountAsync();
                    return new SmartChatResult(
                        $"📊 **Tableau de bord ITStockM**\n\n" +
                        $"• Matériels référencés : **{totalMateriels}**\n" +
                        $"• Stock IT : **{totalItStock}** unités\n" +
                        $"• Stock PDR : **{totalPdrStock}** unités\n" +
                        $"• Affectations (30j) : **{recentAssignments}**\n" +
                        $"• Tickets ouverts : **{openTickets}**\n\n" +
                        "*Consultez le tableau de bord pour plus de détails.*",
                        "/");
                }),

            new IntentDefinition(new Regex(@"(projets|project|projects|liste.*projets|voir les projets)"),
                async (_, _) =>
                {
                    var projects = await _projectService.GetProjectsList();
                    if (projects.Count == 0)
                        return new SmartChatResult("Aucun projet trouvé.");
                    var response = "📁 **Projets** :\n\n";
                    foreach (var p in projects.Take(10))
                    {
                        response += $"• **{p.ProjectName}** (ID: {p.Id})\n";
                    }
                    return new SmartChatResult(response, "/admin/projects");
                }),

            new IntentDefinition(new Regex(@"(fournisseurs?|supplier|suppliers|liste.*fournisseur|voir fournisseur)"),
                async (_, _) =>
                {
                    var suppliers = await _supplierService.GetSuppliersList();
                    if (suppliers.Count == 0)
                        return new SmartChatResult("Aucun fournisseur trouvé.");
                    var response = "🏢 **Fournisseurs** :\n\n";
                    foreach (var s in suppliers.Take(10))
                    {
                        response += $"• **{s.SupplierName}** - {s.Email ?? "N/A"} - {s.PhoneNumber ?? "N/A"}\n";
                    }
                    return new SmartChatResult(response, "/admin/suppliers");
                }),

            new IntentDefinition(new Regex(@"(garantie|warranty|expiration|expire|hors garantie|sous garantie)"),
                async (_, _) =>
                {
                    var query = await _materielService.GetMateriels();
                    var expired = await query.Where(m => m.Warranty < DateTime.UtcNow).CountAsync();
                    var expiringSoon = await query.Where(m => m.Warranty > DateTime.UtcNow && m.Warranty < DateTime.UtcNow.AddMonths(3)).CountAsync();
                    var total = await query.CountAsync();
                    return new SmartChatResult(
                        $"📅 **État des garanties**\n\n" +
                        $"• Total articles : **{total}**\n" +
                        $"• Garantie expirée : **{expired}** articles\n" +
                        $"• Expire dans 3 mois : **{expiringSoon}** articles\n\n" +
                        "*Consultez l'inventaire pour voir les détails par article.*");
                }),

            new IntentDefinition(new Regex(@"(merci|thanks|thank you|merci beaucoup)"),
                async (_, _) => new SmartChatResult(
                    "De rien ! 😊 N'hésitez pas si vous avez d'autres questions.\n\n" +
                    "Tapez **\"aide\"** pour voir tout ce que je peux faire.")),
        ];
    }

    private static string GetHelpMessage()
    {
        return
            "🤖 **Assistant ITStockM - Aide**\n\n" +
            "Voici ce que je peux faire pour vous :\n\n" +
            "**🔍 Recherche & Consultation**\n" +
            "• \"cherche [nom]\" - Rechercher du matériel\n" +
            "• \"stock [nom]\" - Voir le stock d'un article\n" +
            "• \"liste matériels\" - Voir tout l'inventaire\n" +
            "• \"stock bas\" - Articles en faible stock\n" +
            "• \"employé [nom]\" - Rechercher un employé\n\n" +
            "**📋 Affectations & Maintenance**\n" +
            "• \"affectations\" - Voir les affectations\n" +
            "• \"maintenance\" - État de la maintenance\n" +
            "• \"tickets ouverts\" - Tickets en cours\n\n" +
            "**📊 Statistiques**\n" +
            "• \"stats\" / \"dashboard\" - Tableau de bord\n" +
            "• \"combien de matériels\" - Inventaire global\n" +
            "• \"garantie\" - État des garanties\n\n" +
            "**🧭 Navigation**\n" +
            "• \"va vers [page]\" - Accéder à une page\n" +
            "• \"projets\" - Liste des projets\n" +
            "• \"fournisseurs\" - Liste des fournisseurs\n\n" +
            "**👤 Compte**\n" +
            "• \"qui suis-je\" - Mes informations\n\n" +
            "Pages disponibles : dashboard, matériels, affectations, maintenance, employés, projets, fournisseurs, demandes, livraisons, infrastructure, lansweeper";
    }

    private static string GetDefaultHelpMessage()
    {
        return
            "Je n'ai pas compris votre demande. 🤔\n\n" +
            "Tapez **\"aide\"** pour voir la liste de mes commandes.\n\n" +
            "Exemples :\n" +
            "• \"cherche ordinateur\"\n" +
            "• \"stock écran\"\n" +
            "• \"affectations\"\n" +
            "• \"va vers maintenance\"";
    }

    private static string? ResolvePageRoute(string input)
    {
        var normalized = input.Trim().ToLowerInvariant()
            .Replace("é", "e").Replace("è", "e").Replace("ê", "e")
            .Replace("à", "a").Replace("â", "a")
            .Replace("ù", "u").Replace("û", "u")
            .Replace("ô", "o").Replace("ö", "o")
            .Replace("î", "i").Replace("ï", "i")
            .Replace("ç", "c");

        var pageMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["dashboard"] = "/",
            ["accueil"] = "/",
            ["tableau de bord"] = "/",
            ["matériels"] = "/materials/it-stock",
            ["materiels"] = "/materials/it-stock",
            ["inventaire"] = "/materials/it-stock",
            ["stock it"] = "/materials/it-stock",
            ["stock pdr"] = "/materials/pdr-stock",
            ["affectations"] = "/assignments",
            ["assignments"] = "/assignments",
            ["missions"] = "/assignments/missions",
            ["archive missions"] = "/assignments/missions/archive",
            ["affectations archives"] = "/assignments/archive",
            ["maintenance"] = "/maintenance",
            ["tickets"] = "/maintenance",
            ["employés"] = "/admin/employees",
            ["employes"] = "/admin/employees",
            ["utilisateurs"] = "/admin/employees",
            ["projets"] = "/admin/projects",
            ["projects"] = "/admin/projects",
            ["fournisseurs"] = "/admin/suppliers",
            ["suppliers"] = "/admin/suppliers",
            ["commandes"] = "/delivery-orders",
            ["livraisons"] = "/delivery-orders",
            ["bons de livraison"] = "/delivery-orders",
            ["demandes"] = "/requests",
            ["requêtes"] = "/requests",
            ["requetes"] = "/requests",
            ["infrastructure"] = "/infra",
            ["infra"] = "/infra",
            ["achats"] = "/purchasing",
            ["achat"] = "/purchasing",
            ["purchasing"] = "/purchasing",
            ["lansweeper"] = "/lansweeper",
            ["classification"] = "/ai-image-classification",
            ["ia"] = "/ai-image-classification",
            ["docs"] = "/docs",
            ["documentation"] = "/docs",
        };

        foreach (var kvp in pageMappings)
        {
            if (normalized.Contains(kvp.Key))
                return kvp.Value;
        }
        return null;
    }

    private static string GetPageName(string route)
    {
        return route switch
        {
            "/" => "Tableau de bord",
            "/materials/it-stock" => "Stock IT",
            "/materials/pdr-stock" => "Stock PDR",
            "/assignments" => "Affectations",
            "/assignments/archive" => "Archives des affectations",
            "/assignments/missions" => "Missions",
            "/maintenance" => "Maintenance",
            "/admin/employees" => "Gestion des employés",
            "/admin/projects" => "Gestion des projets",
            "/admin/suppliers" => "Gestion des fournisseurs",
            "/delivery-orders" => "Bons de livraison",
            "/requests" => "Demandes",
            "/infra" => "Infrastructure",
            "/purchasing" => "Achats",
            "/lansweeper" => "LanSweeper",
            "/ai-image-classification" => "Classification IA",
            "/docs" => "Documentation",
            _ => route
        };
    }

    private record IntentDefinition(Regex Pattern, Func<string, Match, Task<SmartChatResult>> Handler);
}

public class SmartChatResult
{
    public string Response { get; }
    public string? NavigateTo { get; }

    public SmartChatResult(string response, string? navigateTo = null)
    {
        Response = response;
        NavigateTo = navigateTo;
    }
}

public static class StringExtensions
{
    public static string Truncate(this string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength] + "...";
    }
}
