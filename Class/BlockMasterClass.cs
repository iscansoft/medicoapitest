using Dapper;
using Dapper.Contrib.Extensions;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class BlockMasterClass
    {
        private readonly string db_conn;

        public BlockMasterClass(IConfiguration configuration)
        {
            db_conn = configuration.GetConnectionString("conn");
        }

        private static async Task<string?> ValidateBlockAsync(
            IDbConnection db, BlockMasterModel data, int? excludeBlockcode)
        {
            if (excludeBlockcode.HasValue && excludeBlockcode.Value <= 0)
                return "Block code is required.";

            if (string.IsNullOrWhiteSpace(data.name))
                return "Block name is required.";

            if (string.IsNullOrWhiteSpace(data.shortname))
                return "Short name is required.";

            if (data.orderno < 0)
                return "Order no cannot be negative.";

            if (!data.branchcode.HasValue || data.branchcode.Value <= 0)
                return "Branch is required.";

            string cleanName = data.name.Trim();
            string cleanShort = data.shortname.Trim();
            data.name = cleanName;
            data.shortname = cleanShort;

            bool nameExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM public.block_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeBlockcode IS NULL OR blockcode <> @excludeBlockcode)
                      AND LOWER(TRIM(name)) = LOWER(@cleanName)
                )",
                new { data.tenant_code, excludeBlockcode, cleanName });

            if (nameExists)
                return $"Block name '{cleanName}' already exists.";

            bool shortExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM public.block_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeBlockcode IS NULL OR blockcode <> @excludeBlockcode)
                      AND shortname IS NOT NULL AND TRIM(shortname) <> ''
                      AND LOWER(TRIM(shortname)) = LOWER(@cleanShort)
                )",
                new { data.tenant_code, excludeBlockcode, cleanShort });

            if (shortExists)
                return $"Short name '{cleanShort}' already exists.";

            return null;
        }

        // ─────────────────────────────────────────
        // INSERT
        // ─────────────────────────────────────────
        public async Task<string> Insert(BlockMasterModel data)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateBlockAsync(db, data, null);
                if (validationError != null)
                    return validationError;

                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                var id = await db.InsertAsync(data);
                data.blockcode = id;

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
        public async Task<string> Update(BlockMasterModel data)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateBlockAsync(db, data, data.blockcode);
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
        public async Task<string> Delete(int blockcode, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string sql = @"UPDATE public.block_master
                               SET deleted  = true,
                                   ibsdate  = now()
                               WHERE blockcode    = @blockcode
                               AND tenant_code    = @tenant_code";

                await db.ExecuteAsync(sql, new { blockcode, tenant_code });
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
        public async Task<List<BlockMasterModel>> Get(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.block_master
                           WHERE deleted      = false
                           AND tenant_code    = @tenant_code
                           ORDER BY orderno";

            var res = await db.QueryAsync<BlockMasterModel>(sql, new { tenant_code });
            return res.ToList();
        }

        // ─────────────────────────────────────────
        // GET BY BLOCKCODE
        // ─────────────────────────────────────────
        public async Task<BlockMasterModel?> GetByBlockcode(int blockcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.block_master
                           WHERE deleted    = false
                           AND blockcode    = @blockcode
                           AND tenant_code  = @tenant_code";

            var res = await db.QueryFirstOrDefaultAsync<BlockMasterModel>(
                sql, new { blockcode, tenant_code });
            return res;
        }

        // ─────────────────────────────────────────
        // GET BY BRANCH
        // ─────────────────────────────────────────
        public async Task<List<BlockMasterModel>> GetByBranch(int branchcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT *
                           FROM public.block_master
                           WHERE deleted      = false
                           AND branchcode     = @branchcode
                           AND tenant_code    = @tenant_code
                           ORDER BY orderno";

            var res = await db.QueryAsync<BlockMasterModel>(sql, new { branchcode, tenant_code });
            return res.ToList();
        }
    }
}