using System;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Core.Data;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FaxTracker.Api.Services
{
    public sealed class DischargeBackgroundService : BackgroundService
    {
        private readonly SoldierRepository _soldiers;
        private readonly ILogger<DischargeBackgroundService> _logger;

        public DischargeBackgroundService(SoldierRepository soldiers, ILogger<DischargeBackgroundService> logger)
        {
            _soldiers = soldiers ?? throw new ArgumentNullException(nameof(soldiers));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await RunOnceAsync(stoppingToken).ConfigureAwait(false);

            while (!stoppingToken.IsCancellationRequested)
            {
                var now = DateTime.Now;
                var nextRun = now.Date.AddDays(1).AddMinutes(5);
                var delay = nextRun - now;
                if (delay < TimeSpan.FromMinutes(1))
                    delay = TimeSpan.FromMinutes(1);

                try
                {
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
        }

        private async Task RunOnceAsync(CancellationToken cancellationToken)
        {
            try
            {
                using (AuditRepository.UseContext("system", "api-server"))
                {
                    var count = await _soldiers.DischargeDueAsync(cancellationToken).ConfigureAwait(false);
                    if (count > 0)
                        _logger.LogInformation("Automatically discharged {Count} due soldier(s).", count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Scheduled soldier discharge check failed.");
            }
        }
    }
}
