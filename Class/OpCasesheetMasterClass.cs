using Dapper;
using medico_backend.Model;
using Npgsql;
using System.Data;
using System.Text.RegularExpressions;

namespace medico_backend.Class
{
    public class OpCaseSheetMasterClass
    {
        private readonly string _db_conn;

        public OpCaseSheetMasterClass(IConfiguration configuration)
        {
            _db_conn = configuration.GetConnectionString("conn")!;
        }

        // ═════════════════════════════════════════════════════════
        // M-A-E-N MASTER  (op_master_mane)
        // ═════════════════════════════════════════════════════════
        // each part: whole number, decimal (0.5) or fraction (1/2)
        private static readonly Regex PartRx = new(@"^(\d+(\.\d+)?|\d+/\d+)$", RegexOptions.Compiled);

        public async Task<string> SaveMane(SaveManeRequest req, string tenant_code)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(req.usercode)) return "usercode is required";
                if (string.IsNullOrWhiteSpace(req.pattern_text)) return "pattern_text is required";

                var parts = req.pattern_text.Replace(" ", "").Split('-');
                if (parts.Length != 4 || parts.Any(p => !PartRx.IsMatch(p)))
                    return "Pattern must be in M-A-E-N format, e.g. 1-0-1-0";

                string pattern = string.Join("-", parts);
                string usercode = req.usercode.Trim();

                using IDbConnection db = new NpgsqlConnection(_db_conn);

                bool isNew = string.IsNullOrWhiteSpace(req.mane_id);

                int dup = await db.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1) FROM op_master_mane
                      WHERE tenant_code = @tenant_code AND isdeleted = false
                      AND   pattern_text = @pattern
                      AND   (@mane_id IS NULL OR mane_id <> CAST(@mane_id AS uuid))",
                    new { tenant_code, pattern, mane_id = isNew ? null : req.mane_id });
                if (dup > 0) return "This pattern already exists";

                if (isNew)
                {
                    var id = await db.ExecuteScalarAsync<string>(
                        @"INSERT INTO op_master_mane
                          (mane_id, pattern_text, morning, afternoon, evening, night,
                           usercode, isdeleted, entereddate, ibsdate, tenant_code)
                          VALUES
                          (gen_random_uuid(), @pattern, @m, @a, @e, @n,
                           @usercode, false, NOW(), CURRENT_DATE, @tenant_code)
                          RETURNING mane_id::text",
                        new { pattern, m = parts[0], a = parts[1], e = parts[2], n = parts[3], usercode, tenant_code });
                    return $"Success|ManeId:{id}";
                }

                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_mane
                      SET pattern_text = @pattern, morning = @m, afternoon = @a,
                          evening = @e, night = @n, usercode = @usercode
                      WHERE mane_id = CAST(@mane_id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { pattern, m = parts[0], a = parts[1], e = parts[2], n = parts[3], usercode, mane_id = req.mane_id, tenant_code });

                return rows > 0 ? $"Success|ManeId:{req.mane_id}" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public async Task<List<ManeViewModel>> GetManeList(string tenant_code, string? search)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var rows = await db.QueryAsync<ManeViewModel>(
                @"SELECT mane_id::text AS mane_id, pattern_text, morning, afternoon, evening, night,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_mane
                  WHERE  tenant_code = @tenant_code AND isdeleted = false
                  AND    (@search IS NULL OR pattern_text ILIKE @like)
                  ORDER  BY pattern_text",
                new
                {
                    tenant_code,
                    search = string.IsNullOrWhiteSpace(search) ? null : search,
                    like = $"%{search}%"
                });
            return rows.ToList();
        }

        public async Task<ManeViewModel?> GetMane(string mane_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            return await db.QueryFirstOrDefaultAsync<ManeViewModel>(
                @"SELECT mane_id::text AS mane_id, pattern_text, morning, afternoon, evening, night,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_mane
                  WHERE  mane_id = CAST(@mane_id AS uuid)
                  AND    tenant_code = @tenant_code AND isdeleted = false",
                new { mane_id, tenant_code });
        }

        public async Task<string> DeleteMane(DeleteMasterRequest req, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);
                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_mane
                      SET isdeleted = true, usercode = @usercode
                      WHERE mane_id = CAST(@id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { req.id, usercode = req.usercode?.Trim(), tenant_code });
                return rows > 0 ? "Success" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ═════════════════════════════════════════════════════════
        // FREQUENCY MASTER  (op_master_frequency)
        // ═════════════════════════════════════════════════════════
        public async Task<string> SaveFrequency(SaveFrequencyRequest req, string tenant_code)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(req.usercode)) return "usercode is required";
                string rawName = !string.IsNullOrWhiteSpace(req.frequency_name) ? req.frequency_name : (req.name ?? "");
                if (string.IsNullOrWhiteSpace(rawName)) return "frequency_name is required";

                string name = rawName.Trim();
                string usercode = req.usercode.Trim();
                string? targetId = !string.IsNullOrWhiteSpace(req.frequency_id) ? req.frequency_id : req.id;
                bool isNew = string.IsNullOrWhiteSpace(targetId);

                using IDbConnection db = new NpgsqlConnection(_db_conn);

                int dup = await db.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1) FROM op_master_frequency
                      WHERE tenant_code = @tenant_code AND isdeleted = false
                      AND   LOWER(frequency_name) = LOWER(@name)
                      AND   (@frequency_id IS NULL OR frequency_id <> CAST(@frequency_id AS uuid))",
                    new { tenant_code, name, frequency_id = isNew ? null : targetId });
                if (dup > 0) return "This frequency already exists";

                if (isNew)
                {
                    var id = await db.ExecuteScalarAsync<string>(
                        @"INSERT INTO op_master_frequency
                          (frequency_id, frequency_name, description,
                           usercode, isdeleted, entereddate, ibsdate, tenant_code)
                          VALUES
                          (gen_random_uuid(), @name, @description,
                           @usercode, false, NOW(), CURRENT_DATE, @tenant_code)
                          RETURNING frequency_id::text",
                        new { name, req.description, usercode, tenant_code });
                    return $"Success|FrequencyId:{id}";
                }

                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_frequency
                      SET frequency_name = @name, description = @description,
                          usercode = @usercode, ibsdate = CURRENT_DATE
                      WHERE frequency_id = CAST(@frequency_id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { name, req.description, usercode, frequency_id = targetId, tenant_code });

                return rows > 0 ? $"Success|FrequencyId:{targetId}" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public async Task<List<FrequencyViewModel>> GetFrequencyList(
            string tenant_code, string? search, bool includeDeleted = false)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var rows = await db.QueryAsync<FrequencyViewModel>(
                @"SELECT frequency_id::text AS frequency_id, frequency_name, description,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_frequency
                  WHERE  tenant_code = @tenant_code
                  AND    (@includeDeleted = true OR isdeleted = false)
                  AND    (@search IS NULL OR frequency_name ILIKE @like)
                  ORDER  BY frequency_name",
                new
                {
                    tenant_code,
                    includeDeleted,
                    search = string.IsNullOrWhiteSpace(search) ? null : search,
                    like = $"%{search}%"
                });
            return rows.ToList();
        }

        public async Task<FrequencyViewModel?> GetFrequency(string frequency_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            return await db.QueryFirstOrDefaultAsync<FrequencyViewModel>(
                @"SELECT frequency_id::text AS frequency_id, frequency_name, description,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_frequency
                  WHERE  frequency_id = CAST(@frequency_id AS uuid)
                  AND    tenant_code = @tenant_code AND isdeleted = false",
                new { frequency_id, tenant_code });
        }

        public async Task<string> DeleteFrequency(DeleteMasterRequest req, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);
                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_frequency
                      SET isdeleted = true, usercode = @usercode, ibsdate = CURRENT_DATE
                      WHERE frequency_id = CAST(@id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { req.id, usercode = req.usercode?.Trim(), tenant_code });
                return rows > 0 ? "Success" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ═════════════════════════════════════════════════════════
        // TIME MASTER  (op_master_time)
        // ═════════════════════════════════════════════════════════
        public async Task<string> SaveTime(SaveTimeRequest req, string tenant_code)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(req.usercode)) return "usercode is required";
                string rawName = !string.IsNullOrWhiteSpace(req.time_name) ? req.time_name : (req.name ?? "");
                if (string.IsNullOrWhiteSpace(rawName)) return "time_name is required";

                string name = rawName.Trim();
                string usercode = req.usercode.Trim();
                string? targetId = !string.IsNullOrWhiteSpace(req.time_id) ? req.time_id : req.id;
                bool isNew = string.IsNullOrWhiteSpace(targetId);

                using IDbConnection db = new NpgsqlConnection(_db_conn);

                int dup = await db.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1) FROM op_master_time
                      WHERE tenant_code = @tenant_code AND isdeleted = false
                      AND   LOWER(time_name) = LOWER(@name)
                      AND   (@time_id IS NULL OR time_id <> CAST(@time_id AS uuid))",
                    new { tenant_code, name, time_id = isNew ? null : targetId });
                if (dup > 0) return "This time already exists";

                if (isNew)
                {
                    var id = await db.ExecuteScalarAsync<string>(
                        @"INSERT INTO op_master_time
                          (time_id, time_name, description,
                           usercode, isdeleted, entereddate, ibsdate, tenant_code)
                          VALUES
                          (gen_random_uuid(), @name, @description,
                           @usercode, false, NOW(), CURRENT_DATE, @tenant_code)
                          RETURNING time_id::text",
                        new { name, req.description, usercode, tenant_code });
                    return $"Success|TimeId:{id}";
                }

                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_time
                      SET time_name = @name, description = @description,
                          usercode = @usercode, ibsdate = CURRENT_DATE
                      WHERE time_id = CAST(@time_id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { name, req.description, usercode, time_id = targetId, tenant_code });

                return rows > 0 ? $"Success|TimeId:{targetId}" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public async Task<List<TimeViewModel>> GetTimeList(
            string tenant_code, string? search, bool includeDeleted = false)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var rows = await db.QueryAsync<TimeViewModel>(
                @"SELECT time_id::text AS time_id, time_name, description,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_time
                  WHERE  tenant_code = @tenant_code
                  AND    (@includeDeleted = true OR isdeleted = false)
                  AND    (@search IS NULL OR time_name ILIKE @like)
                  ORDER  BY time_name",
                new
                {
                    tenant_code,
                    includeDeleted,
                    search = string.IsNullOrWhiteSpace(search) ? null : search,
                    like = $"%{search}%"
                });
            return rows.ToList();
        }

        public async Task<TimeViewModel?> GetTime(string time_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            return await db.QueryFirstOrDefaultAsync<TimeViewModel>(
                @"SELECT time_id::text AS time_id, time_name, description,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_time
                  WHERE  time_id = CAST(@time_id AS uuid)
                  AND    tenant_code = @tenant_code AND isdeleted = false",
                new { time_id, tenant_code });
        }

        public async Task<string> DeleteTime(DeleteMasterRequest req, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);
                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_time
                      SET isdeleted = true, usercode = @usercode, ibsdate = CURRENT_DATE
                      WHERE time_id = CAST(@id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { req.id, usercode = req.usercode?.Trim(), tenant_code });
                return rows > 0 ? "Success" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ═════════════════════════════════════════════════════════
        // DOSAGE MASTER  (op_master_dosage)
        // ═════════════════════════════════════════════════════════
        public async Task<string> SaveDosage(SaveDosageRequest req, string tenant_code)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(req.usercode)) return "usercode is required";
                string rawName = !string.IsNullOrWhiteSpace(req.dosage_name) ? req.dosage_name : (req.name ?? "");
                if (string.IsNullOrWhiteSpace(rawName)) return "dosage_name is required";

                string name = rawName.Trim();
                string usercode = req.usercode.Trim();
                string? targetId = !string.IsNullOrWhiteSpace(req.dosage_id) ? req.dosage_id : req.id;
                bool isNew = string.IsNullOrWhiteSpace(targetId);

                using IDbConnection db = new NpgsqlConnection(_db_conn);

                int dup = await db.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1) FROM op_master_dosage
                      WHERE tenant_code = @tenant_code AND isdeleted = false
                      AND   LOWER(dosage_name) = LOWER(@name)
                      AND   (@dosage_id IS NULL OR dosage_id <> CAST(@dosage_id AS uuid))",
                    new { tenant_code, name, dosage_id = isNew ? null : targetId });
                if (dup > 0) return "This dosage already exists";

                if (isNew)
                {
                    var id = await db.ExecuteScalarAsync<string>(
                        @"INSERT INTO op_master_dosage
                          (dosage_id, dosage_name, description,
                           usercode, isdeleted, entereddate, ibsdate, tenant_code)
                          VALUES
                          (gen_random_uuid(), @name, @description,
                           @usercode, false, NOW(), CURRENT_DATE, @tenant_code)
                          RETURNING dosage_id::text",
                        new { name, req.description, usercode, tenant_code });
                    return $"Success|DosageId:{id}";
                }

                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_dosage
                      SET dosage_name = @name, description = @description,
                          usercode = @usercode, ibsdate = CURRENT_DATE
                      WHERE dosage_id = CAST(@dosage_id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { name, req.description, usercode, dosage_id = targetId, tenant_code });

                return rows > 0 ? $"Success|DosageId:{targetId}" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public async Task<List<DosageViewModel>> GetDosageList(
            string tenant_code, string? search, bool includeDeleted = false)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var rows = await db.QueryAsync<DosageViewModel>(
                @"SELECT dosage_id::text AS dosage_id, dosage_name, description,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_dosage
                  WHERE  tenant_code = @tenant_code
                  AND    (@includeDeleted = true OR isdeleted = false)
                  AND    (@search IS NULL OR dosage_name ILIKE @like)
                  ORDER  BY dosage_name",
                new
                {
                    tenant_code,
                    includeDeleted,
                    search = string.IsNullOrWhiteSpace(search) ? null : search,
                    like = $"%{search}%"
                });
            return rows.ToList();
        }

        public async Task<DosageViewModel?> GetDosage(string dosage_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            return await db.QueryFirstOrDefaultAsync<DosageViewModel>(
                @"SELECT dosage_id::text AS dosage_id, dosage_name, description,
                         usercode, isdeleted, entereddate, ibsdate::timestamp AS ibsdate, tenant_code
                  FROM   op_master_dosage
                  WHERE  dosage_id = CAST(@dosage_id AS uuid)
                  AND    tenant_code = @tenant_code AND isdeleted = false",
                new { dosage_id, tenant_code });
        }

        public async Task<string> DeleteDosage(DeleteMasterRequest req, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_db_conn);
                int rows = await db.ExecuteAsync(
                    @"UPDATE op_master_dosage
                      SET isdeleted = true, usercode = @usercode, ibsdate = CURRENT_DATE
                      WHERE dosage_id = CAST(@id AS uuid)
                      AND   tenant_code = @tenant_code AND isdeleted = false",
                    new { req.id, usercode = req.usercode?.Trim(), tenant_code });
                return rows > 0 ? "Success" : "Record not found";
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}