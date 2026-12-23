using Medico_Backend.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Medico_Backend.Services
{
    public interface IDashboardNotifier
    {
        Task NotifyModuleAsync(string tenantCode, string module, CancellationToken ct = default);
        Task NotifyAllTenantsAsync(string module, CancellationToken ct = default);
    }

    public sealed class DashboardNotifier : IDashboardNotifier
    {
        private readonly IHubContext<DashboardHub> _hub;

        public DashboardNotifier(IHubContext<DashboardHub> hub)
        {
            _hub = hub;
        }

        public Task NotifyModuleAsync(string tenantCode, string module, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(tenantCode))
                return NotifyAllTenantsAsync(module, ct);

            return _hub.Clients
                .Group($"tenant:{tenantCode.Trim()}")
                .SendAsync("DashboardUpdated", module, ct);
        }

        public Task NotifyAllTenantsAsync(string module, CancellationToken ct = default)
        {
            return _hub.Clients.All.SendAsync("DashboardUpdated", module, ct);
        }
    }
}
