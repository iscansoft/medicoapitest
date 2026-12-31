using Dapper;
using Dapper.Contrib.Extensions;
using Npgsql;
using System.Data;
using static medico_backend.Model.CustomVitalsModel;

namespace medico_backend.Class
{
    public class CustomVitalsClass
    {
        private readonly string _db_conn;

        public CustomVitalsClass(IConfiguration configuration)
        {
            _db_conn = configuration.GetConnectionString("conn")!;
        }

        private static readonly string[] AllowedTypes = { "NUMBER", "TEXT", "BOOLEAN", "DATE" };

        private static DateTime UtcNow() =>
            DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);

        private static bool SameTenant(string? a, string? b) =>
            string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        // ═════════════════════════════════════════
        // FIELD MASTER
        // ═════════════════════════════════════════

        public async Task<string> SaveField(VitalsFieldModel f, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);

                if (f == null) return "Invalid request data";

                f.data_type = (f.data_type ?? "").Trim().ToUpper();

                if (string.IsNullOrWhiteSpace(f.field_name)) return "field_name is required";
                if (string.IsNullOrWhiteSpace(f.data_type)) return "data_type is required";
                if (!AllowedTypes.Contains(f.data_type))
                    return "Invalid data_type. Allowed: " + string.Join(", ", AllowedTypes);
                if (f.display_order < 0)
                    return "display_order cannot be negative";
                if (f.normal_min.HasValue && f.normal_max.HasValue && f.normal_min > f.normal_max)
                    return "normal_min cannot be greater than normal_max";

                string cleanFieldName = f.field_name.Trim();
                int? excludeFieldId = f.field_id > 0 ? f.field_id : null;
                bool nameExists = await db.ExecuteScalarAsync<bool>(@"
                    SELECT EXISTS (
                        SELECT 1 FROM vitals_field_master
                        WHERE tenant_code = @tenant_code
                          AND COALESCE(isdeleted, false) = false
                          AND (@excludeFieldId IS NULL OR field_id <> @excludeFieldId)
                          AND LOWER(TRIM(field_name)) = LOWER(@cleanFieldName)
                    )",
                    new { tenant_code, excludeFieldId, cleanFieldName });

                if (nameExists)
                    return $"field_name '{cleanFieldName}' already exists";

                // ── UPDATE ──
                if (f.field_id > 0)
                {
                    var existing = await db.GetAsync<VitalsFieldModel>(f.field_id);
                    if (existing == null || existing.isdeleted || !SameTenant(existing.tenant_code, tenant_code))
                        return "Field not found";

                    existing.field_name = f.field_name.Trim();
                    existing.data_type = f.data_type;
                    existing.normal_min = f.normal_min;
                    existing.normal_max = f.normal_max;
                    existing.display_order = f.display_order;
                    existing.updated_at = UtcNow();

                    bool ok = await db.UpdateAsync(existing);
                    return ok ? $"Success|FieldId:{existing.field_id}" : "Update failed";
                }

                // ── CREATE ──
                f.field_name = f.field_name.Trim();
                f.tenant_code = tenant_code;
                f.isdeleted = false;
                f.created_at = UtcNow();
                f.updated_at = UtcNow();

                int id = await db.InsertAsync(f);
                return $"Success|FieldId:{id}";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public async Task<List<VitalsFieldModel>> GetFields(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var res = await db.QueryAsync<VitalsFieldModel>(@"
                SELECT field_id, field_name, data_type,
                       normal_min, normal_max, display_order, tenant_code,
                       isdeleted, created_at, updated_at
                FROM vitals_field_master
                WHERE tenant_code=@tenant_code AND isdeleted=false
                ORDER BY display_order, field_id",
                new { tenant_code });
            return res.ToList();
        }

        public async Task<string> DeleteField(int field_id, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);

                var existing = await db.GetAsync<VitalsFieldModel>(field_id);
                if (existing == null || existing.isdeleted || !SameTenant(existing.tenant_code, tenant_code))
                    return "Field not found";

                existing.isdeleted = true;
                existing.updated_at = UtcNow();

                bool ok = await db.UpdateAsync(existing);
                return ok ? "Success" : "Delete failed";
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ═════════════════════════════════════════
        // ENTRY
        // ═════════════════════════════════════════

        // Validates one value against its field definition.
        private static (string? error, decimal? num, bool abnormal) ValidateValue(VitalsFieldModel f, string raw)
        {
            raw = raw.Trim();
            switch (f.data_type)
            {
                case "NUMBER":
                    if (!decimal.TryParse(raw, System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture, out var n))
                        return ($"{f.field_name}: '{raw}' is not a valid number", null, false);
                    bool abn = (f.normal_min.HasValue && n < f.normal_min) ||
                               (f.normal_max.HasValue && n > f.normal_max);
                    return (null, n, abn);

                case "BOOLEAN":
                    if (!bool.TryParse(raw, out _))
                        return ($"{f.field_name}: must be true or false", null, false);
                    return (null, null, false);

                case "DATE":
                    if (!DateTime.TryParse(raw, out _))
                        return ($"{f.field_name}: invalid date", null, false);
                    return (null, null, false);

                default: // TEXT
                    return (null, null, false);
            }
        }

        public async Task<string> SaveEntry(SaveCustomVitalsRequest req, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);
                db.Open();

                bool hasOp = req.op_id.HasValue && req.op_id != Guid.Empty;
                bool hasIp = req.ip_id.HasValue && req.ip_id != Guid.Empty;
                bool isUpdate = req.entry_id.HasValue && req.entry_id != Guid.Empty;

                if (!isUpdate && !hasOp && !hasIp) return "Either op_id or ip_id is required";
                if (req.values == null || req.values.Count == 0) return "At least one value is required";

                if (hasOp)
                {
                    var op = await db.QueryFirstOrDefaultAsync(
                        @"SELECT op_id FROM op_registration
                          WHERE op_id=@op_id AND tenant_code=@tenant_code AND isdeleted=false",
                        new { req.op_id, tenant_code });
                    if (op == null) return "OP Registration not found";
                }

                if (hasIp)
                {
                    var ip = await db.QueryFirstOrDefaultAsync(
                        @"SELECT ip_id FROM ip_registration
                          WHERE ip_id=@ip_id AND tenant_code=@tenant_code AND isdeleted=false",
                        new { req.ip_id, tenant_code });
                    if (ip == null) return "IP Registration not found";
                }

                if (req.values.GroupBy(v => v.field_id).Any(g => g.Count() > 1))
                    return "Duplicate field_id in values";

                var fields = (await GetFields(tenant_code)).ToDictionary(x => x.field_id);

                var rowsToInsert = new List<VitalValueModel>();
                foreach (var v in req.values)
                {
                    if (!fields.TryGetValue(v.field_id, out var f))
                        return $"Field id {v.field_id} not found";

                    if (string.IsNullOrWhiteSpace(v.value))
                        continue; // blank = skip

                    var (err, num, abnormal) = ValidateValue(f, v.value);
                    if (err != null) return err;

                    rowsToInsert.Add(new VitalValueModel
                    {
                        field_id = f.field_id,
                        field_name = f.field_name,
                        value_text = v.value.Trim(),
                        value_number = num,
                        is_abnormal = abnormal
                    });
                }

                if (rowsToInsert.Count == 0) return "No values to save";

                using var tx = db.BeginTransaction();
                try
                {
                    Guid entryId;

                    if (isUpdate)
                    {
                        entryId = req.entry_id!.Value;

                        var entry = await db.GetAsync<CustomVitalsEntryModel>(entryId, tx);
                        if (entry == null || entry.isdeleted || !SameTenant(entry.tenant_code, tenant_code))
                        {
                            tx.Rollback();
                            return "Vitals entry not found";
                        }

                        entry.usercode = req.usercode ?? entry.usercode;
                        entry.updated_at = UtcNow();
                        await db.UpdateAsync(entry, tx);

                        await db.ExecuteAsync(
                            "DELETE FROM patient_vitals_custom_value WHERE entry_id=@entry_id",
                            new { entry_id = entryId }, tx);
                    }
                    else
                    {
                        var entry = new CustomVitalsEntryModel
                        {
                            entry_id = Guid.NewGuid(),
                            op_id = hasOp ? req.op_id : null,
                            op_no = req.op_no,
                            ip_id = hasIp ? req.ip_id : null,
                            ip_no = req.ip_no,
                            custid = req.custid,
                            dcode = req.dcode,
                            usercode = req.usercode,
                            tenant_code = tenant_code,
                            isdeleted = false,
                            created_at = UtcNow(),
                            updated_at = UtcNow()
                        };

                        await db.InsertAsync(entry, tx);
                        entryId = entry.entry_id;
                    }

                    foreach (var r in rowsToInsert) r.entry_id = entryId;
                    await db.InsertAsync(rowsToInsert, tx);   // Contrib bulk insert (inside the transaction)

                    tx.Commit();
                    return $"Success|EntryId:{entryId}";
                }
                catch { tx.Rollback(); throw; }
            }
            catch (Exception ex) { return ex.Message; }
        }

        private async Task AttachValues(IDbConnection db, List<CustomVitalsEntryModel> entries)
        {
            if (entries.Count == 0) return;

            var ids = entries.Select(e => e.entry_id).ToArray();
            var vals = await db.QueryAsync<VitalValueModel>(@"
                SELECT value_id, entry_id, field_id, field_name,
                       value_text, value_number, is_abnormal
                FROM patient_vitals_custom_value
                WHERE entry_id = ANY(@ids)
                ORDER BY value_id", new { ids });

            var lookup = vals.ToLookup(v => v.entry_id);
            foreach (var e in entries) e.values = lookup[e.entry_id].ToList();
        }

        public async Task<CustomVitalsEntryModel?> GetEntryById(Guid entry_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            var e = await db.GetAsync<CustomVitalsEntryModel>(entry_id);
            if (e == null || e.isdeleted || !SameTenant(e.tenant_code, tenant_code))
                return null;

            await AttachValues(db, new List<CustomVitalsEntryModel> { e });
            return e;
        }

        public async Task<List<CustomVitalsEntryModel>> GetAllEntries(
            string tenant_code, Guid? op_id = null, Guid? ip_id = null, decimal? custid = null)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            var list = (await db.QueryAsync<CustomVitalsEntryModel>(@"
                SELECT entry_id, op_id, op_no, ip_id, ip_no, custid, dcode,
                       usercode, tenant_code, isdeleted, created_at, updated_at
                FROM patient_vitals_custom_entry
                WHERE isdeleted=false AND tenant_code=@tenant_code
                AND (@op_id  IS NULL OR op_id  = @op_id)
                AND (@ip_id  IS NULL OR ip_id  = @ip_id)
                AND (@custid IS NULL OR custid = @custid)
                ORDER BY created_at DESC",
                new { tenant_code, op_id, ip_id, custid })).ToList();

            await AttachValues(db, list);
            return list;
        }

        public async Task<string> DeleteEntry(Guid entry_id, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);

                var entry = await db.GetAsync<CustomVitalsEntryModel>(entry_id);
                if (entry == null || entry.isdeleted || !SameTenant(entry.tenant_code, tenant_code))
                    return "Vitals entry not found";

                entry.isdeleted = true;
                entry.updated_at = UtcNow();

                bool ok = await db.UpdateAsync(entry);
                return ok ? "Success" : "Delete failed";
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}