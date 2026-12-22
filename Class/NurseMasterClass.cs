using Dapper;
using Dapper.Contrib.Extensions;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class NurseMasterClass
    {
        private readonly string db_conn;

        public NurseMasterClass(IConfiguration configuration)
        {
            db_conn = configuration.GetConnectionString("conn");
        }

        private static async Task<string?> ValidateNurseAsync(
            IDbConnection db, NurseMasterModel data, int? excludeNcode)
        {
            if (string.IsNullOrWhiteSpace(data.nursename))
                return "Nurse name is required.";

            if (string.IsNullOrWhiteSpace(data.shortname))
                return "Short name is required.";

            if (data.ncontact.HasValue && (data.ncontact.Value < 0 || data.ncontact.Value != Math.Truncate(data.ncontact.Value)))
                return "Mobile number must contain only digits.";

            string cleanName = data.nursename.Trim();
            string cleanShort = data.shortname.Trim();
            data.nursename = cleanName;
            data.shortname = cleanShort;

            bool nameExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM public.nurse_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeNcode IS NULL OR ncode <> @excludeNcode)
                      AND LOWER(TRIM(nursename)) = LOWER(@cleanName)
                )",
                new { data.tenant_code, excludeNcode, cleanName });

            if (nameExists)
                return $"Nurse name '{cleanName}' already exists.";

            bool shortExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM public.nurse_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeNcode IS NULL OR ncode <> @excludeNcode)
                      AND shortname IS NOT NULL AND TRIM(shortname) <> ''
                      AND LOWER(TRIM(shortname)) = LOWER(@cleanShort)
                )",
                new { data.tenant_code, excludeNcode, cleanShort });

            if (shortExists)
                return $"Short name '{cleanShort}' already exists.";

            return null;
        }

        // ─────────────────────────────────────────
        // INSERT
        // ─────────────────────────────────────────
        public async Task<string> Insert(NurseMasterModel data)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateNurseAsync(db, data, null);
                if (validationError != null)
                    return validationError;

                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                var id = await db.InsertAsync(data);
                data.ncode = id;

                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // UPDATE
        // ─────────────────────────────────────────
        public async Task<string> Update(NurseMasterModel data)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateNurseAsync(db, data, data.ncode);
                if (validationError != null)
                    return validationError;

                data.ibsdate = DateTime.UtcNow;

                var res = await db.UpdateAsync(data);
                return res ? "Success" : "No data found";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // SOFT DELETE
        // ─────────────────────────────────────────
        public async Task<string> Delete(int ncode, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string sql = @"UPDATE public.nurse_master
                               SET deleted  = true,
                                   ibsdate  = now()
                               WHERE ncode        = @ncode
                               AND tenant_code    = @tenant_code";

                await db.ExecuteAsync(sql, new { ncode, tenant_code });
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // GET ALL
        // ─────────────────────────────────────────
        public async Task<List<NurseMasterModel>> Get(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.nurse_master
                           WHERE (deleted IS NULL OR deleted = false)
                           AND tenant_code    = @tenant_code
                           ORDER BY nursename";

            var res = await db.QueryAsync<NurseMasterModel>(sql, new { tenant_code });
            return res.ToList();
        }

        // ─────────────────────────────────────────
        // GET BY NCODE
        // ─────────────────────────────────────────
        public async Task<NurseMasterModel?> GetByNcode(int ncode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.nurse_master
                           WHERE (deleted IS NULL OR deleted = false)
                           AND ncode        = @ncode
                           AND tenant_code  = @tenant_code";

            var res = await db.QueryFirstOrDefaultAsync<NurseMasterModel>(
                sql, new { ncode, tenant_code });
            return res;
        }

        // ─────────────────────────────────────────
        // GET BY TYPE (e.g. Staff Nurse, Head Nurse)
        // ─────────────────────────────────────────
        public async Task<List<NurseMasterModel>> GetByType(string ntype, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.nurse_master
                           WHERE (deleted IS NULL OR deleted = false)
                           AND ntype          = @ntype
                           AND tenant_code    = @tenant_code
                           ORDER BY nursename";

            var res = await db.QueryAsync<NurseMasterModel>(sql, new { ntype, tenant_code });
            return res.ToList();
        }

        // ─────────────────────────────────────────
        // SEARCH (by name or contact)
        // ─────────────────────────────────────────
        public async Task<List<NurseMasterModel>> Search(string key, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.nurse_master
                           WHERE (deleted IS NULL OR deleted = false)
                           AND tenant_code    = @tenant_code
                           AND (nursename ILIKE @key OR ncontact::text ILIKE @key)";

            var res = await db.QueryAsync<NurseMasterModel>(sql, new { tenant_code, key = $"%{key}%" });
            return res.ToList();
        }
    }
}