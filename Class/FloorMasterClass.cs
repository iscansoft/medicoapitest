using Dapper;
using Dapper.Contrib.Extensions;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class FloorMasterClass
    {
        private readonly string db_conn;

        public FloorMasterClass(IConfiguration configuration)
        {
            db_conn = configuration.GetConnectionString("conn");
        }

        private static async Task<string?> ValidateFloorAsync(
            IDbConnection db, FloorMasterModel data, int? excludeFlrcode)
        {
            if (string.IsNullOrWhiteSpace(data.name))
                return "Floor name is required.";

            if (string.IsNullOrWhiteSpace(data.shortname))
                return "Short name is required.";

            if (data.orderno < 0)
                return "Order no cannot be negative.";

            if (!data.blockcode.HasValue || data.blockcode.Value <= 0)
                return "Block is required.";

            if (!data.branchcode.HasValue || data.branchcode.Value <= 0)
                return "Branch is required.";

            string cleanName = data.name.Trim();
            string cleanShort = data.shortname.Trim();
            data.name = cleanName;
            data.shortname = cleanShort;

            bool nameExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM public.floor_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeFlrcode IS NULL OR flrcode <> @excludeFlrcode)
                      AND LOWER(TRIM(name)) = LOWER(@cleanName)
                )",
                new { data.tenant_code, excludeFlrcode, cleanName });

            if (nameExists)
                return $"Floor name '{cleanName}' already exists.";

            bool shortExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM public.floor_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeFlrcode IS NULL OR flrcode <> @excludeFlrcode)
                      AND shortname IS NOT NULL AND TRIM(shortname) <> ''
                      AND LOWER(TRIM(shortname)) = LOWER(@cleanShort)
                )",
                new { data.tenant_code, excludeFlrcode, cleanShort });

            if (shortExists)
                return $"Short name '{cleanShort}' already exists.";

            return null;
        }

        // ─────────────────────────────────────────
        // INSERT
        // ─────────────────────────────────────────
        public async Task<string> Insert(FloorMasterModel data)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateFloorAsync(db, data, null);
                if (validationError != null)
                    return validationError;

                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                var id = await db.InsertAsync(data);
                data.flrcode = id;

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
        public async Task<string> Update(FloorMasterModel data)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateFloorAsync(db, data, data.flrcode);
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
        public async Task<string> Delete(int flrcode, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string sql = @"UPDATE public.floor_master
                               SET deleted  = true,
                                   ibsdate  = now()
                               WHERE flrcode      = @flrcode
                               AND tenant_code    = @tenant_code";

                await db.ExecuteAsync(sql, new { flrcode, tenant_code });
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
        public async Task<List<FloorMasterModel>> Get(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.floor_master
                           WHERE deleted      = false
                           AND tenant_code    = @tenant_code
                           ORDER BY orderno";

            var res = await db.QueryAsync<FloorMasterModel>(sql, new { tenant_code });
            return res.ToList();
        }

        // ─────────────────────────────────────────
        // GET BY FLRCODE
        // ─────────────────────────────────────────
        public async Task<FloorMasterModel?> GetByFlrcode(int flrcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.floor_master
                           WHERE deleted    = false
                           AND flrcode      = @flrcode
                           AND tenant_code  = @tenant_code";

            var res = await db.QueryFirstOrDefaultAsync<FloorMasterModel>(
                sql, new { flrcode, tenant_code });
            return res;
        }

        // ─────────────────────────────────────────
        // GET BY BRANCH
        // ─────────────────────────────────────────
        public async Task<List<FloorMasterModel>> GetByBranch(int branchcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.floor_master
                           WHERE deleted      = false
                           AND branchcode     = @branchcode
                           AND tenant_code    = @tenant_code
                           ORDER BY orderno";

            var res = await db.QueryAsync<FloorMasterModel>(sql, new { branchcode, tenant_code });
            return res.ToList();
        }
    }
}