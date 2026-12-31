using Dapper;
using Npgsql;

namespace Medico_Backend.Services
{
    /// <summary>
    /// Lightweight background watcher that detects changes in core clinical and inventory
    /// tables every few seconds and pushes targeted module updates over SignalR.
    /// </summary>
    public sealed class DashboardChangeWatcher : BackgroundService
    {
        private readonly string _dbConn;
        private readonly string _invConn;
        private readonly IDashboardNotifier _notifier;
        private readonly ILogger<DashboardChangeWatcher> _logger;
        private readonly Dictionary<string, string> _lastFingerprints = new(StringComparer.OrdinalIgnoreCase);

        public DashboardChangeWatcher(
            IConfiguration configuration,
            IDashboardNotifier notifier,
            ILogger<DashboardChangeWatcher> logger)
        {
            _dbConn = configuration.GetConnectionString("conn") ?? "";
            var env = configuration["Environment"] ?? "live";
            _invConn = configuration[$"Environments:{env}:ConnectionStrings:inventory_conn"]
                ?? configuration.GetConnectionString("inventory_conn")
                ?? _dbConn;
            _notifier = notifier;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Seed initial baseline without firing notifications on startup.
            await PollOnceAsync(notifyOnDiff: false, stoppingToken);

            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
            while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
            {
                await PollOnceAsync(notifyOnDiff: true, stoppingToken);
            }
        }

        private async Task PollOnceAsync(bool notifyOnDiff, CancellationToken ct)
        {
            var changedModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(_dbConn))
            {
                try
                {
                    await using var db = new NpgsqlConnection(_dbConn);
                    await db.OpenAsync(ct);

                    await CheckFingerprintAsync(db, "op", @"
                        SELECT CONCAT_WS('|',
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at)::text, '') FROM public.op_registration),
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at)::text, '') FROM public.appointment_booking),
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at)::text, '') FROM public.doctor_current_status)
                        )", changedModules, notifyOnDiff);

                    await CheckFingerprintAsync(db, "ip", @"
                        SELECT CONCAT_WS('|',
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at)::text, '') FROM public.ip_registration),
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(created_at)::text, '') FROM public.bed_status)
                        )", changedModules, notifyOnDiff);

                    await CheckFingerprintAsync(db, "ot", @"
                        SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at)::text, '')
                        FROM public.ot_schedule", changedModules, notifyOnDiff);

                    await CheckFingerprintAsync(db, "lab", @"
                        SELECT CONCAT_WS('|',
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(created_at)::text, '') FROM public.lab_request_master),
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(created_at)::text, '') FROM public.lab_request_specimentransfer)
                        )", changedModules, notifyOnDiff);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "DashboardChangeWatcher main DB poll skipped");
                }
            }

            if (!string.IsNullOrWhiteSpace(_invConn))
            {
                try
                {
                    await using var invDb = new NpgsqlConnection(_invConn);
                    await invDb.OpenAsync(ct);

                    await CheckFingerprintAsync(invDb, "pharmacy", @"
                        SELECT CONCAT_WS('|',
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(createddate)::text, '') FROM public.sales_master),
                            (SELECT COUNT(*) || ':' || COALESCE(MAX(createddate)::text, '') FROM public.purchase_master),
                            (SELECT COUNT(*) || ':' || COALESCE(SUM(closingstock)::text, '') FROM public.stock_master)
                        )", changedModules, notifyOnDiff);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "DashboardChangeWatcher inventory DB poll skipped");
                }
            }

            foreach (var module in changedModules)
            {
                try
                {
                    await _notifier.NotifyAllTenantsAsync(module, ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "DashboardChangeWatcher notify failed for {Module}", module);
                }
            }
        }

        private async Task CheckFingerprintAsync(
            NpgsqlConnection db,
            string module,
            string sql,
            HashSet<string> changedModules,
            bool notifyOnDiff)
        {
            try
            {
                var fp = await db.ExecuteScalarAsync<string>(sql) ?? "";
                if (_lastFingerprints.TryGetValue(module, out var prev))
                {
                    if (notifyOnDiff && !string.Equals(prev, fp, StringComparison.Ordinal))
                    {
                        changedModules.Add(module);
                    }
                }
                _lastFingerprints[module] = fp;
            }
            catch
            {
                // Keep watcher resilient if any table schema differs across environments.
            }
        }
    }
}
