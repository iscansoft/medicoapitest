using Dapper;
using medico_backend.Model;
using Npgsql;
using System.Data;

namespace medico_backend.Class
{
    public static class OpStatusKeys
    {
        public const string Waiting = "WAITING";
        public const string InConsultation = "IN_CONSULTATION";
        public const string Completed = "COMPLETED";
        public const string Cancelled = "CANCELLED";
        public const string Rescheduled = "RESCHEDULED";
        public const string Report = "REPORT";       // NEW
        public const string Booked = "BOOKED";       // NEW
        public const string Arrived = "ARRIVED";     // NEW
    }

    public class OpStatusMasterClass
    {
        private readonly string _db_conn;
        private const int MaxNameLength = 50;

        // Fixed system statuses. Codes never change; names are the defaults.
        private static readonly (string code, string name, int order)[] DefaultStatuses =
    {
        (OpStatusKeys.Waiting,        "Waiting",         1),
        (OpStatusKeys.InConsultation, "In Consultation", 2),
        (OpStatusKeys.Completed,      "Completed",       3),
        (OpStatusKeys.Cancelled,      "Cancelled",       4),
        (OpStatusKeys.Rescheduled,    "Rescheduled",     5),
        (OpStatusKeys.Report,         "Report",          6),   // NEW
        (OpStatusKeys.Booked,         "Booked",          7),   // NEW
        (OpStatusKeys.Arrived,        "Arrived",         8),   // NEW
    };

        public OpStatusMasterClass(IConfiguration configuration)
        {
            _db_conn = configuration.GetConnectionString("conn")!;
        }

        // ---------- helpers ----------

        private static string AllowedCodes =>
            string.Join(", ", DefaultStatuses.Select(s => s.code));

        private static string? NormalizeCode(string? code, string? fallbackName = null)
        {
            var raw = !string.IsNullOrWhiteSpace(code) ? code : fallbackName;
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return raw.Trim().ToUpperInvariant().Replace(' ', '_');
        }

        private static string? NormalizeFixedCode(string? code)
        {
            var c = NormalizeCode(code);
            return DefaultStatuses.Any(s => s.code == c) ? c : null;
        }

        private static OpStatusApiResponse<List<OpStatusResponse>> Err(int http_code, string message) =>
            OpStatusApiResponse<List<OpStatusResponse>>.Error(http_code, message);

        // Tenant's saved statuses (both fixed overrides and custom statuses): code -> row
        private static async Task<Dictionary<string, OpStatusMasterModel>> LoadTenantStatuses(
            IDbConnection db, string tenant_code, IDbTransaction? tx = null)
        {
            var rows = await db.QueryAsync<OpStatusMasterModel>(
                @"SELECT op_status_id, status_key, status_name, sort_order, is_active, is_fixed
                  FROM op_status_master
                  WHERE tenant_code = @tenant_code
                  AND   deleted     = false
                  AND   status_key IS NOT NULL",
                new { tenant_code }, tx);

            return rows
                .Where(r => !string.IsNullOrWhiteSpace(r.status_name) && !string.IsNullOrWhiteSpace(r.status_key))
                .GroupBy(r => r.status_key!.Trim().ToUpperInvariant())
                .ToDictionary(g => g.Key, g => g.First());
        }

        // Fixed statuses (with tenant overrides) + custom statuses, ordered by display_no
        private static List<OpStatusResponse> Build(Dictionary<string, OpStatusMasterModel> saved)
        {
            var fixedList = DefaultStatuses.Select(s =>
            {
                saved.TryGetValue(s.code, out var row);
                string display = row != null ? row.status_name.Trim() : s.name;
                int displayNo = row != null && row.sort_order > 0 ? row.sort_order : s.order;
                bool isActive = row?.is_active ?? true;

                return new OpStatusResponse
                {
                    op_status_id = row?.op_status_id,
                    status_code = s.code,
                    default_status_name = s.name,
                    display_status_name = display,
                    display_no = displayNo,
                    is_active = isActive,
                    is_fixed = true,
                    is_customized = !string.Equals(display, s.name, StringComparison.Ordinal) || displayNo != s.order || !isActive
                };
            });

            var customList = saved
                .Where(kv => !DefaultStatuses.Any(d => d.code == kv.Key))
                .Select(kv => new OpStatusResponse
                {
                    op_status_id = kv.Value.op_status_id,
                    status_code = kv.Key,
                    default_status_name = kv.Value.status_name.Trim(),
                    display_status_name = kv.Value.status_name.Trim(),
                    display_no = kv.Value.sort_order > 0 ? kv.Value.sort_order : DefaultStatuses.Length + 1,
                    is_active = kv.Value.is_active,
                    is_fixed = false,
                    is_customized = true
                });

            return fixedList
                .Concat(customList)
                .OrderBy(s => s.display_no)
                .ThenBy(s => s.display_status_name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string? FindDuplicateName(IEnumerable<OpStatusResponse> list)
        {
            return list
                .GroupBy(s => s.display_status_name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(g => g.Count() > 1)?.Key;
        }

        // ---------- GET all ----------

        public async Task<OpStatusApiResponse<List<OpStatusResponse>>> GetAll(string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);
                var saved = await LoadTenantStatuses(db, tenant_code);
                return OpStatusApiResponse<List<OpStatusResponse>>.Success(
                    Build(saved), "Status configurations retrieved successfully");
            }
            catch (Exception ex) { return Err(500, ex.Message); }
        }

        // ---------- GET by code ----------

        public async Task<OpStatusApiResponse<OpStatusResponse>> GetByCode(string tenant_code, string status_code)
        {
            try
            {
                string? code = NormalizeCode(status_code);
                if (code == null)
                    return OpStatusApiResponse<OpStatusResponse>.Error(404,
                        $"Invalid status_code '{status_code}'");

                using IDbConnection db = new NpgsqlConnection(_db_conn);
                var saved = await LoadTenantStatuses(db, tenant_code);
                var item = Build(saved).FirstOrDefault(s => s.status_code == code);

                if (item == null)
                    return OpStatusApiResponse<OpStatusResponse>.Error(404,
                        $"Status '{code}' not found");

                return OpStatusApiResponse<OpStatusResponse>.Success(
                    item, "Status configuration retrieved successfully");
            }
            catch (Exception ex) { return OpStatusApiResponse<OpStatusResponse>.Error(500, ex.Message); }
        }

        // ---------- SAVE / BULK SAVE (shared, one transaction, UPSERT) ----------

        private async Task<OpStatusApiResponse<List<OpStatusResponse>>> SaveMany(
            string tenant_code, List<OpStatusSaveRequest>? items, int? usercode, string okMessage)
        {
            try
            {
                if (items == null || items.Count == 0)
                    return Err(400, "At least one status is required");

                var clean = new Dictionary<string, (string name, int? displayNo, bool? isActive, bool isFixed)>();
                foreach (var item in items)
                {
                    if (item == null)
                        return Err(400, "Invalid status item");

                    string? code = NormalizeCode(item.status_code, item.status_name ?? item.display_status_name);
                    if (code == null)
                        return Err(400, "status_code or status_name is required");
                    if (code.Length > MaxNameLength)
                        return Err(400, $"status_code must be {MaxNameLength} characters or less");

                    string name = !string.IsNullOrWhiteSpace(item.display_status_name)
                        ? item.display_status_name.Trim()
                        : (item.status_name?.Trim() ?? string.Empty);

                    if (name.Length == 0)
                        return Err(400, $"display_status_name is required for {code}");
                    if (name.Length > MaxNameLength)
                        return Err(400, $"display_status_name for {code} must be {MaxNameLength} characters or less");
                    if (item.display_no.HasValue && item.display_no.Value < 1)
                        return Err(400, $"display_no for {code} must be 1 or greater");

                    bool isFixed = DefaultStatuses.Any(s => s.code == code);
                    if (!clean.TryAdd(code, (name, item.display_no, item.is_active, isFixed)))
                        return Err(400, $"Duplicate status_code {code} in request");
                }

                using IDbConnection db = new NpgsqlConnection(_db_conn);
                db.Open();
                using var tx = db.BeginTransaction();

                var merged = await LoadTenantStatuses(db, tenant_code, tx);
                int maxDisplayNo = Math.Max(
                    DefaultStatuses.Max(s => s.order),
                    merged.Values.Any() ? merged.Values.Max(v => v.sort_order) : 0);

                var rowsToSave = new List<object>();
                foreach (var kv in clean)
                {
                    merged.TryGetValue(kv.Key, out var existing);
                    int defaultOrder = DefaultStatuses.FirstOrDefault(s => s.code == kv.Key).order;

                    int resolvedDisplayNo = kv.Value.displayNo
                        ?? (existing != null && existing.sort_order > 0
                            ? existing.sort_order
                            : (defaultOrder > 0 ? defaultOrder : ++maxDisplayNo));

                    bool resolvedActive = kv.Value.isActive ?? existing?.is_active ?? true;

                    merged[kv.Key] = new OpStatusMasterModel
                    {
                        status_key = kv.Key,
                        status_name = kv.Value.name,
                        sort_order = resolvedDisplayNo,
                        is_active = resolvedActive,
                        is_fixed = kv.Value.isFixed
                    };

                    rowsToSave.Add(new
                    {
                        tenant_code,
                        status_key = kv.Key,
                        status_name = kv.Value.name,
                        is_active = resolvedActive,
                        is_fixed = kv.Value.isFixed,
                        sort_order = resolvedDisplayNo,
                        usercode
                    });
                }

                var result = Build(merged);
                var dup = FindDuplicateName(result);
                if (dup != null)
                    return Err(400, $"Display name '{dup}' is used by more than one status");

                await db.ExecuteAsync(
                    @"INSERT INTO op_status_master
                          (status_name, tenant_code, is_active, is_fixed, status_key, sort_order, usercode)
                      VALUES (@status_name, @tenant_code, @is_active, @is_fixed, @status_key, @sort_order, @usercode)
                      ON CONFLICT (tenant_code, status_key)
                      DO UPDATE SET status_name = EXCLUDED.status_name,
                                    is_active   = EXCLUDED.is_active,
                                    is_fixed    = EXCLUDED.is_fixed,
                                    sort_order  = EXCLUDED.sort_order,
                                    deleted     = false,
                                    usercode    = COALESCE(EXCLUDED.usercode, op_status_master.usercode),
                                    updated_at  = now()",
                    rowsToSave, tx);

                tx.Commit();
                return OpStatusApiResponse<List<OpStatusResponse>>.Success(result, okMessage);
            }
            catch (Exception ex) { return Err(500, ex.Message); }
        }

        public Task<OpStatusApiResponse<List<OpStatusResponse>>> Save(string tenant_code, OpStatusSaveRequest? data) =>
            SaveMany(tenant_code,
                     data == null ? null : new List<OpStatusSaveRequest> { data },
                     data?.usercode,
                     "Status configuration saved successfully");

        public Task<OpStatusApiResponse<List<OpStatusResponse>>> BulkSave(string tenant_code, OpStatusBulkSaveRequest? data) =>
            SaveMany(tenant_code, data?.statuses, data?.usercode,
                     "Status configurations saved successfully");

        // ---------- UPDATE by primary key (only display_no and display_status_name, updates updated_at) ----------

        public async Task<OpStatusApiResponse<List<OpStatusResponse>>> UpdateById(
            string tenant_code, OpStatusUpdateRequest? data)
        {
            try
            {
                if (data == null)
                    return Err(400, "Request body is required");

                string name = data.display_status_name?.Trim() ?? string.Empty;
                if (name.Length == 0)
                    return Err(400, "display_status_name is required");
                if (name.Length > MaxNameLength)
                    return Err(400, $"display_status_name must be {MaxNameLength} characters or less");
                if (data.display_no.HasValue && data.display_no.Value < 1)
                    return Err(400, "display_no must be 1 or greater");

                using IDbConnection db = new NpgsqlConnection(_db_conn);

                OpStatusMasterModel? existing = null;
                if (data.op_status_id.HasValue && data.op_status_id.Value > 0)
                {
                    existing = await db.QueryFirstOrDefaultAsync<OpStatusMasterModel>(
                        @"SELECT op_status_id, status_key, status_name, sort_order, is_active, is_fixed
                          FROM op_status_master
                          WHERE op_status_id = @op_status_id
                            AND tenant_code  = @tenant_code
                            AND deleted      = false
                          LIMIT 1",
                        new { op_status_id = data.op_status_id.Value, tenant_code });

                    if (existing == null || string.IsNullOrWhiteSpace(existing.status_key))
                        return Err(404, $"Status with op_status_id {data.op_status_id} not found");
                }

                string? resolvedKey = existing != null
                    ? existing.status_key!.Trim().ToUpperInvariant()
                    : NormalizeCode(data.status_code, data.status_name ?? name);

                if (string.IsNullOrWhiteSpace(resolvedKey))
                    return Err(400, "op_status_id or status_code is required");

                var saved = await LoadTenantStatuses(db, tenant_code);
                if (existing == null && saved.TryGetValue(resolvedKey, out var byKey))
                {
                    existing = byKey;
                }

                int defaultOrder = DefaultStatuses.FirstOrDefault(s => s.code == resolvedKey).order;
                bool isFixed = DefaultStatuses.Any(s => s.code == resolvedKey);
                int maxDisplayNo = Math.Max(
                    DefaultStatuses.Max(s => s.order),
                    saved.Values.Any() ? saved.Values.Max(v => v.sort_order) : 0);

                int newDisplayNo = data.display_no
                    ?? (existing != null && existing.sort_order > 0
                        ? existing.sort_order
                        : (defaultOrder > 0 ? defaultOrder : maxDisplayNo + 1));

                saved[resolvedKey] = new OpStatusMasterModel
                {
                    op_status_id = existing?.op_status_id ?? 0,
                    status_key = resolvedKey,
                    status_name = name,
                    sort_order = newDisplayNo,
                    is_active = existing?.is_active ?? true,
                    is_fixed = isFixed
                };

                var preview = Build(saved);
                var dup = FindDuplicateName(preview);
                if (dup != null)
                    return Err(400, $"Display name '{dup}' is used by more than one status");

                if (existing != null && existing.op_status_id > 0)
                {
                    await db.ExecuteAsync(
                        @"UPDATE op_status_master
                             SET status_name = @status_name,
                                 sort_order  = @sort_order,
                                 usercode    = COALESCE(@usercode, usercode),
                                 updated_at  = now()
                           WHERE op_status_id = @op_status_id
                             AND tenant_code  = @tenant_code
                             AND deleted      = false",
                        new
                        {
                            op_status_id = existing.op_status_id,
                            tenant_code,
                            status_name = name,
                            sort_order = newDisplayNo,
                            data.usercode
                        });
                }
                else
                {
                    int newId = await db.ExecuteScalarAsync<int>(
                        @"INSERT INTO op_status_master
                              (status_name, tenant_code, is_active, is_fixed, status_key, sort_order, usercode, updated_at)
                          VALUES (@status_name, @tenant_code, true, @is_fixed, @status_key, @sort_order, @usercode, now())
                          ON CONFLICT (tenant_code, status_key)
                          DO UPDATE SET status_name = EXCLUDED.status_name,
                                        sort_order  = EXCLUDED.sort_order,
                                        deleted     = false,
                                        usercode    = COALESCE(EXCLUDED.usercode, op_status_master.usercode),
                                        updated_at  = now()
                          RETURNING op_status_id",
                        new
                        {
                            status_name = name,
                            tenant_code,
                            is_fixed = isFixed,
                            status_key = resolvedKey,
                            sort_order = newDisplayNo,
                            data.usercode
                        });

                    var updatedItem = preview.FirstOrDefault(s => s.status_code == resolvedKey);
                    if (updatedItem != null)
                        updatedItem.op_status_id = newId;
                }

                return OpStatusApiResponse<List<OpStatusResponse>>.Success(
                    preview, "Status updated successfully");
            }
            catch (Exception ex) { return Err(500, ex.Message); }
        }

        // ---------- RESET one ----------

        public async Task<OpStatusApiResponse<OpStatusResponse>> Reset(string tenant_code, string status_code)
        {
            try
            {
                string? code = NormalizeFixedCode(status_code);
                if (code == null)
                    return OpStatusApiResponse<OpStatusResponse>.Error(404,
                        $"Invalid status_code. Allowed: {AllowedCodes}");

                using IDbConnection db = new NpgsqlConnection(_db_conn);

                var saved = await LoadTenantStatuses(db, tenant_code);
                saved.Remove(code);

                var preview = Build(saved);
                var dup = FindDuplicateName(preview);
                if (dup != null)
                    return OpStatusApiResponse<OpStatusResponse>.Error(400,
                        $"Cannot reset: '{dup}' is already used by another status");

                await db.ExecuteAsync(
                    @"DELETE FROM op_status_master
                      WHERE tenant_code = @tenant_code
                      AND   status_key  = @status_key
                      AND   is_fixed    = true",
                    new { tenant_code, status_key = code });

                return OpStatusApiResponse<OpStatusResponse>.Success(
                    preview.First(s => s.status_code == code),
                    "Status reset to default successfully");
            }
            catch (Exception ex) { return OpStatusApiResponse<OpStatusResponse>.Error(500, ex.Message); }
        }

        // ---------- RESET all ----------

        public async Task<OpStatusApiResponse<List<OpStatusResponse>>> ResetAll(string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);

                await db.ExecuteAsync(
                    @"DELETE FROM op_status_master
                      WHERE tenant_code = @tenant_code
                      AND   is_fixed    = true
                      AND   status_key  = ANY(@codes)",
                    new { tenant_code, codes = DefaultStatuses.Select(s => s.code).ToArray() });

                var remaining = await LoadTenantStatuses(db, tenant_code);
                return OpStatusApiResponse<List<OpStatusResponse>>.Success(
                    Build(remaining),
                    "All statuses reset to default successfully");
            }
            catch (Exception ex) { return Err(500, ex.Message); }
        }

        // ---------- DELETE tenant custom status (default statuses cannot be deleted) ----------

        public async Task<OpStatusApiResponse<List<OpStatusResponse>>> DeleteCustom(string tenant_code, string status_code)
        {
            try
            {
                string? code = NormalizeCode(status_code);
                if (code == null)
                    return Err(400, "status_code is required");

                if (DefaultStatuses.Any(s => s.code == code))
                    return Err(400, $"Default status '{code}' cannot be deleted. Use reset to restore its default name.");

                using IDbConnection db = new NpgsqlConnection(_db_conn);
                int affected = await db.ExecuteAsync(
                    @"UPDATE op_status_master
                         SET deleted    = true,
                             is_active  = false,
                             updated_at = now()
                       WHERE tenant_code = @tenant_code
                         AND status_key  = @status_key
                         AND is_fixed    = false
                         AND deleted     = false",
                    new { tenant_code, status_key = code });

                if (affected == 0)
                    return Err(404, $"Custom status '{code}' not found for this tenant");

                var remaining = await LoadTenantStatuses(db, tenant_code);
                return OpStatusApiResponse<List<OpStatusResponse>>.Success(
                    Build(remaining),
                    "Custom status deleted successfully");
            }
            catch (Exception ex) { return Err(500, ex.Message); }
        }

        // ---------- For OP Registration: code -> display name ----------

        public async Task<Dictionary<string, string>> GetDisplayMap(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var saved = await LoadTenantStatuses(db, tenant_code);

            return Build(saved)
                .Where(s => s.is_active)
                .ToDictionary(
                    s => s.status_code,
                    s => s.display_status_name,
                    StringComparer.OrdinalIgnoreCase);
        }
    }
}