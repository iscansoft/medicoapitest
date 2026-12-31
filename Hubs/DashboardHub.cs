using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Medico_Backend.Hubs
{
    [AllowAnonymous]
    public class DashboardHub : Hub
    {
        public async Task JoinTenant(string tenantCode)
        {
            if (!string.IsNullOrWhiteSpace(tenantCode))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, $"tenant:{tenantCode.Trim()}");
            }
        }

        public async Task LeaveTenant(string tenantCode)
        {
            if (!string.IsNullOrWhiteSpace(tenantCode))
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"tenant:{tenantCode.Trim()}");
            }
        }
    }
}
