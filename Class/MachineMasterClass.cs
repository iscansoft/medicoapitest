using Dapper;
using Dapper.Contrib.Extensions;
using Medico_Backend.Model;
using Npgsql;
using System.Data;

namespace Medico_Backend.Class
{
    public class MachineMasterClass
    {
        private readonly string _db_conn;

        public MachineMasterClass(IConfiguration configuration)
        {
            _db_conn = configuration.GetConnectionString("conn");
        }

        private IDbConnection Connection() => new NpgsqlConnection(_db_conn);

        // ─── Get Next Mccode ──────────────────────────────────────────
        public async Task<int> GetNextMccode(string tenant_code)
        {
            using IDbConnection db = Connection();

            const string sql = @"
                SELECT COALESCE(MAX(mccode), 0) + 1
                FROM machine_master
                WHERE tenant_code = @tenant_code";

            return await db.ExecuteScalarAsync<int>(sql, new { tenant_code });
        }

        // ─── Get All ──────────────────────────────────────────────────
        public async Task<List<MachineMasterModel>> Get(string tenant_code)
        {
            using IDbConnection db = Connection();

            const string sql = @"
                SELECT * FROM machine_master
                WHERE deleted     = false
                AND tenant_code   = @tenant_code
                ORDER BY orderno";

            var res = await db.QueryAsync<MachineMasterModel>(sql, new { tenant_code });
            return res.ToList();
        }

        // ─── Get by Mccode ────────────────────────────────────────────
        public async Task<MachineMasterModel?> GetByMccode(int mccode, string tenant_code)
        {
            using IDbConnection db = Connection();

            const string sql = @"
                SELECT * FROM machine_master
                WHERE deleted     = false
                AND mccode        = @mccode
                AND tenant_code   = @tenant_code";

            return await db.QueryFirstOrDefaultAsync<MachineMasterModel>(
                sql, new { mccode, tenant_code });
        }

        // ─── Validate ─────────────────────────────────────────────────
        private static async Task<string?> ValidateMachineAsync(IDbConnection db, MachineMasterModel? data, string tenant_code, int? excludeMccode)
        {
            if (data == null)
                return "Invalid request data.";

            if (string.IsNullOrWhiteSpace(data.name))
                return "Machine name is required.";

            if (string.IsNullOrWhiteSpace(data.shortname))
                return "Short name is required.";

            if (data.orderno < 0)
                return "Order no cannot be negative.";

            string cleanName = data.name.Trim();
            string cleanShort = data.shortname.Trim();

            var duplicateName = await db.QueryFirstOrDefaultAsync<int?>(@"
                SELECT mccode
                FROM machine_master
                WHERE tenant_code = @tenant_code
                  AND COALESCE(deleted, false) = false
                  AND (@excludeMccode IS NULL OR mccode <> @excludeMccode)
                  AND LOWER(TRIM(name)) = LOWER(@cleanName)
                LIMIT 1;",
                new { tenant_code, excludeMccode, cleanName });

            if (duplicateName.HasValue)
                return $"Machine name '{cleanName}' already exists.";

            var duplicateShort = await db.QueryFirstOrDefaultAsync<int?>(@"
                SELECT mccode
                FROM machine_master
                WHERE tenant_code = @tenant_code
                  AND COALESCE(deleted, false) = false
                  AND (@excludeMccode IS NULL OR mccode <> @excludeMccode)
                  AND shortname IS NOT NULL
                  AND TRIM(shortname) <> ''
                  AND LOWER(TRIM(shortname)) = LOWER(@cleanShort)
                LIMIT 1;",
                new { tenant_code, excludeMccode, cleanShort });

            if (duplicateShort.HasValue)
                return $"Short name '{cleanShort}' already exists.";

            data.name = cleanName;
            data.shortname = cleanShort;
            return null;
        }

        // ─── Insert ───────────────────────────────────────────────────

        public async Task<string> Insert(MachineMasterModel data)
        {
            try
            {
                using IDbConnection db = Connection();

                var validationError = await ValidateMachineAsync(db, data, data?.tenant_code ?? "", null);
                if (validationError != null)
                    return validationError;

                data.mccode = await GetNextMccode(data.tenant_code!);
                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                await db.InsertAsync(data);

                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─── Update ───────────────────────────────────────────────────
        public async Task<string> Update(MachineMasterModel data)
        {
            try
            {
                using IDbConnection db = Connection();

                var validationError = await ValidateMachineAsync(db, data, data?.tenant_code ?? "", data?.mccode);
                if (validationError != null)
                    return validationError;

                data.ibsdate = DateTime.UtcNow;

                bool updated = await db.UpdateAsync(data);

                return updated ? "Success" : "No data found";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─── Soft Delete ──────────────────────────────────────────────
        public async Task<string> Delete(int mccode, string tenant_code)
        {
            try
            {
                using IDbConnection db = Connection();

                const string sql = @"
                    UPDATE machine_master
                    SET deleted     = true,
                        ibsdate     = now()
                    WHERE mccode      = @mccode
                    AND tenant_code   = @tenant_code";

                await db.ExecuteAsync(sql, new { mccode, tenant_code });
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }
}