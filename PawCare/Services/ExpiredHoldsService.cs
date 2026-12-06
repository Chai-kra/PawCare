using Microsoft.EntityFrameworkCore;
using PawCare.Models;

namespace PawCare.Services;

public class ExpiredHoldsService(IServiceScopeFactory scopes, ILogger<ExpiredHoldsService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<Database>();
                var cutoff = DateTime.Now.AddMinutes(-BookingRules.HoldMinutes);
                await db.Appointments
                    .Where(a => a.Status == AppointmentStatus.PendingPayment && a.CreatedAt < cutoff)
                    .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AppointmentStatus.Expired), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not expire old booking holds.");
            }


            await Task.Delay(TimeSpan.FromMinutes(1), ct);
        }
    }
}
