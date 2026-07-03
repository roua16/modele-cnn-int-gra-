using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Extensions.Logging;
using ITStockM.Application.Common.Interfaces;
using ITStockM.Services.DeliveryOrders;
using ITStockM.WebApi.Services;


namespace ITStockM.Components.Layout
{
    public partial class SideLayout : IDisposable
    {

        [Inject]
        protected NavigationManager NavigationManager { get; set; } = default!;

        [Inject]
        protected ProtectedLocalStorage LocalStorage { get; set; } = default!;

        [Inject]
        protected IJSRuntime JS { get; set; } = default!;

        [Inject]
        public IDeliveryOrderService DeliveryOrderService { get; set; } = default!;

        [Inject]
        public AppThemeService AppThemeService { get; set; } = default!;

        [Inject]
        public ILogger<SideLayout> Logger { get; set; } = default!;

        [Inject]
        public IInAppNotificationService InAppNotificationService { get; set; } = default!;

        [Inject]
        public AuthenticationStateProvider AuthStateProvider { get; set; } = default!;

        bool sidebarExpanded = true;

        protected int unreadNotificationCount = 0;

        protected string user = "Guest";

        protected int orderNumbersNF = 0;

        protected bool coreExpanded = true;

        protected bool inventoryExpanded = true;

        protected bool biExpanded = true;

        protected bool purchasingExpanded = true;

        protected bool maintenanceExpanded = true;

        protected bool archivesExpanded = false;

        protected bool aiExpanded = true;

        protected bool adminExpanded = false;

        protected bool IsDarkTheme => AppThemeService.IsDark;

        protected override async Task OnInitializedAsync()
        {
            AppThemeService.ThemeChanged += OnThemeChanged;

            // NOTE: Do NOT call ProtectedLocalStorage here — it uses JS interop which is
            // unavailable during prerendering. All storage reads are deferred to OnAfterRenderAsync.
            try
            {
                var deliveryOrders = await DeliveryOrderService.GetDeliveryOrdersList();
                orderNumbersNF = deliveryOrders.Where(dlo => dlo.OrderNumber == null).Count();
            }
            catch (Exception ex)
            {
                Logger.LogDebug(ex, "Failed to load delivery orders badge count");
                orderNumbersNF = 0;
            }

            try
            {
                var authState = await AuthStateProvider.GetAuthenticationStateAsync();
                var userIdClaim = authState.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (int.TryParse(userIdClaim, out var uid))
                {
                    unreadNotificationCount = await InAppNotificationService.GetUnreadCountAsync(uid);
                }
            }
            catch (Exception ex)
            {
                Logger.LogDebug(ex, "Failed to load notification count");
                unreadNotificationCount = 0;
            }
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (!firstRender)
            {
                return;
            }

            try
            {
                user = await LoadUserNameAsync();

                var persistedSidebarState = await LoadSidebarStateAsync();
                if (persistedSidebarState.HasValue)
                {
                    sidebarExpanded = persistedSidebarState.Value;
                }

                await AppThemeService.InitializeAsync();
                StateHasChanged();
            }
            catch (System.Security.Cryptography.CryptographicException ex)
            {
                // Browser has localStorage entries encrypted with a previous Data Protection key
                // (e.g., after a container restart with a new ephemeral key ring).
                // Clear all stale entries and reload so the user gets a clean session.
                Logger.LogWarning(ex, "Stale Data Protection key in browser storage; clearing and reloading.");
                try
                {
                    await JS.InvokeVoidAsync("localStorage.clear");
                    await JS.InvokeVoidAsync("sessionStorage.clear");
                }
                catch (Exception jsEx)
                {
                    Logger.LogDebug(jsEx, "Could not clear browser storage via JS.");
                }
                NavigationManager.NavigateTo(NavigationManager.Uri, forceLoad: true);
            }
        }

        async Task SidebarToggleClick()
        {
            sidebarExpanded = !sidebarExpanded;
            await PersistSidebarStateAsync(sidebarExpanded);
        }

        protected string MenuGroupStateClass(bool expanded) => expanded ? "menu-group-open" : "menu-group-closed";

        protected void ToggleMenuGroup(string group)
        {
            if (!sidebarExpanded)
            {
                return;
            }

            var shouldOpen = !IsMenuGroupOpen(group);

            if (!shouldOpen)
            {
                SetMenuGroupState(group, false);
                return;
            }

            coreExpanded = false;
            inventoryExpanded = false;
            biExpanded = false;
            purchasingExpanded = false;
            maintenanceExpanded = false;
            archivesExpanded = false;
            aiExpanded = false;
            adminExpanded = false;

            SetMenuGroupState(group, true);
        }

        private bool IsMenuGroupOpen(string group)
        {
            return group switch
            {
                "core" => coreExpanded,
                "inventory" => inventoryExpanded,
                "bi" => biExpanded,
                "purchasing" => purchasingExpanded,
                "maintenance" => maintenanceExpanded,
                "archives" => archivesExpanded,
                "ai" => aiExpanded,
                "admin" => adminExpanded,
                _ => false
            };
        }

        private void SetMenuGroupState(string group, bool expanded)
        {
            switch (group)
            {
                case "core":
                    coreExpanded = expanded;
                    break;
                case "inventory":
                    inventoryExpanded = expanded;
                    break;
                case "bi":
                    biExpanded = expanded;
                    break;
                case "purchasing":
                    purchasingExpanded = expanded;
                    break;
                case "maintenance":
                    maintenanceExpanded = expanded;
                    break;
                case "archives":
                    archivesExpanded = expanded;
                    break;
                case "ai":
                    aiExpanded = expanded;
                    break;
                case "admin":
                    adminExpanded = expanded;
                    break;
            }
        }

        private void OnThemeChanged()
        {
            _ = InvokeAsync(StateHasChanged);
        }

        private async Task<string> LoadUserNameAsync()
        {
            try
            {
                return (await LocalStorage.GetAsync<UserSession>("UserSession")).Value?.FullName ?? "Guest";
            }
            catch (JSDisconnectedException)
            {
                Logger.LogDebug("JS disconnected while loading user display name from local storage.");
                return "Guest";
            }
            catch (InvalidOperationException ex) when (IsPrerenderingInteropException(ex))
            {
                Logger.LogDebug(ex, "User display name unavailable during prerender.");
                return "Guest";
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                Logger.LogDebug("Data Protection key mismatch reading user session; treating as guest.");
                return "Guest";
            }
        }

        private async Task<bool?> LoadSidebarStateAsync()
        {
            try
            {
                var sidebarState = await LocalStorage.GetAsync<bool>("sidebarExpanded");
                return sidebarState.Success ? sidebarState.Value : null;
            }
            catch (JSDisconnectedException)
            {
                Logger.LogDebug("JS disconnected while loading sidebar state from local storage.");
                return null;
            }
            catch (InvalidOperationException ex) when (IsPrerenderingInteropException(ex))
            {
                Logger.LogDebug(ex, "Sidebar state unavailable during prerender.");
                return null;
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // Stale sidebar preference encrypted with old key — use default.
                Logger.LogDebug("Data Protection key mismatch reading sidebar state; using default.");
                return null;
            }
        }

        private async Task PersistSidebarStateAsync(bool expanded)
        {
            try
            {
                await LocalStorage.SetAsync("sidebarExpanded", expanded);
            }
            catch (JSDisconnectedException)
            {
                Logger.LogDebug("JS disconnected while persisting sidebar state.");
            }
            catch (InvalidOperationException ex) when (IsPrerenderingInteropException(ex))
            {
                Logger.LogDebug(ex, "Sidebar state persistence skipped during prerender.");
            }
        }

        private static bool IsPrerenderingInteropException(InvalidOperationException exception)
        {
            return exception.Message.Contains("prerender", StringComparison.OrdinalIgnoreCase) ||
                   exception.Message.Contains("JavaScript interop calls cannot be issued", StringComparison.OrdinalIgnoreCase);
        }

        public void Dispose()
        {
            AppThemeService.ThemeChanged -= OnThemeChanged;
        }
    }
}
