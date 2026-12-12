using Dapper;
using medico_backend.Model;
using Medico_Backend.Model;
using Npgsql;
using System.Data;

namespace Medico_Backend.Class
{
    public class DoctorCashAdviceClass
    {
        private readonly string db_conn;
        private readonly ILogger<DoctorCashAdviceClass> _logger;

        // Explicit columns instead of SELECT * (faster, safer when table changes)
        private const string Columns = @"advise_id, dcode, amount, pmc1, pmc2, pmc3,
                                         pmc1_amount, pmc2_amount, pmc3_amount,
                                         deleted, tenant_code, usercode,
                                         entereddate, ibsdate, notes";

        public DoctorCashAdviceClass(IConfiguration configuration, ILogger<DoctorCashAdviceClass> logger)
        {
            db_conn = configuration.GetConnectionString("conn")
                      ?? throw new InvalidOperationException("Connection string 'conn' not found.");
            _logger = logger;
        }

        // ─────────────────────────────────────────
        // INSERT  (returns the new advise_id)
        // ─────────────────────────────────────────
        public async Task<ApiResult<long>> Insert(DoctorCashAdviceModel data, string tenant_code)
        {
            try
            {
                data.tenant_code = tenant_code;
                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                const string sql = @"
                    INSERT INTO doctor_cash_advice
                    (
                        dcode, amount, pmc1, pmc2, pmc3,
                        pmc1_amount, pmc2_amount, pmc3_amount,
                        deleted, tenant_code, usercode,
                        entereddate, ibsdate, notes
                    )
                    VALUES
                    (
                        @dcode, @amount, @pmc1, @pmc2, @pmc3,
                        @pmc1_amount, @pmc2_amount, @pmc3_amount,
                        @deleted, @tenant_code, @usercode,
                        @entereddate, @ibsdate, @notes
                    )
                    RETURNING advise_id;";

                using IDbConnection db = new NpgsqlConnection(db_conn);
                var newId = await db.ExecuteScalarAsync<long>(sql, data);

                return ApiResult<long>.Ok(newId, "Inserted successfully");
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                _logger.LogWarning(ex, "Duplicate doctor cash advice. Tenant: {Tenant}", tenant_code);
                return ApiResult<long>.Fail("Record already exists.");
            }
            catch (PostgresException ex)
            {
                _logger.LogError(ex, "Database error while inserting doctor cash advice. Tenant: {Tenant}", tenant_code);
                return ApiResult<long>.Fail("Database error occurred while inserting.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while inserting doctor cash advice. Tenant: {Tenant}", tenant_code);
                return ApiResult<long>.Fail("Unexpected error occurred while inserting.");
            }
        }

        // ─────────────────────────────────────────
        // UPDATE
        // ─────────────────────────────────────────
        public async Task<ApiResult<bool>> Update(DoctorCashAdviceModel data, string tenant_code)
        {
            try
            {
                data.tenant_code = tenant_code;
                data.ibsdate = DateTime.UtcNow;

                const string sql = @"
                    UPDATE doctor_cash_advice
                    SET
                        dcode        = @dcode,
                        amount       = @amount,
                        pmc1         = @pmc1,
                        pmc2         = @pmc2,
                        pmc3         = @pmc3,
                        pmc1_amount  = @pmc1_amount,
                        pmc2_amount  = @pmc2_amount,
                        pmc3_amount  = @pmc3_amount,
                        usercode     = @usercode,
                        ibsdate      = @ibsdate,
                        notes        = @notes
                    WHERE advise_id   = @advise_id
                      AND tenant_code = @tenant_code
                      AND deleted     = false;";

                using IDbConnection db = new NpgsqlConnection(db_conn);
                int rows = await db.ExecuteAsync(sql, data);

                return rows > 0
                    ? ApiResult<bool>.Ok(true, "Updated successfully")
                    : ApiResult<bool>.Fail("Record not found.");
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                _logger.LogWarning(ex, "Duplicate on update. AdviseId: {Id}", data.advise_id);
                return ApiResult<bool>.Fail("Record already exists.");
            }
            catch (PostgresException ex)
            {
                _logger.LogError(ex, "Database error while updating doctor cash advice. AdviseId: {Id}", data.advise_id);
                return ApiResult<bool>.Fail("Database error occurred while updating.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while updating doctor cash advice. AdviseId: {Id}", data.advise_id);
                return ApiResult<bool>.Fail("Unexpected error occurred while updating.");
            }
        }

        // ─────────────────────────────────────────
        // DELETE (soft delete)
        // ─────────────────────────────────────────
        public async Task<ApiResult<bool>> Delete(long advise_id, string tenant_code)
        {
            try
            {
                const string sql = @"
                    UPDATE doctor_cash_advice
                    SET deleted = true
                    WHERE advise_id   = @advise_id
                      AND tenant_code = @tenant_code
                      AND deleted     = false;";

                using IDbConnection db = new NpgsqlConnection(db_conn);
                int rows = await db.ExecuteAsync(sql, new { advise_id, tenant_code });

                return rows > 0
                    ? ApiResult<bool>.Ok(true, "Deleted successfully")
                    : ApiResult<bool>.Fail("Record not found.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while deleting doctor cash advice. AdviseId: {Id}", advise_id);
                return ApiResult<bool>.Fail("Error occurred while deleting.");
            }
        }

        // ─────────────────────────────────────────
        // GET ALL (tenant + global)
        // ─────────────────────────────────────────
        public async Task<ApiResult<List<DoctorCashAdviceModel>>> Get(
            string tenant_code, DateTime? fromdate = null, DateTime? todate = null)
        {
            try
            {
                DateTime? fromDt = fromdate?.Date;
                DateTime? toDtEnd = todate?.Date.AddDays(1);

                string sql = $@"
                    SELECT {Columns}
                    FROM doctor_cash_advice
                    WHERE deleted = false
                      AND (tenant_code = @tenant_code OR tenant_code IS NULL)
                      AND (@fromdate::timestamp IS NULL OR entereddate >= @fromdate::timestamp)
                      AND (@todate::timestamp   IS NULL OR entereddate <  @todate::timestamp)
                    ORDER BY advise_id;";

                using IDbConnection db = new NpgsqlConnection(db_conn);
                var result = await db.QueryAsync<DoctorCashAdviceModel>(sql, new
                {
                    tenant_code,
                    fromdate = fromDt,
                    todate = toDtEnd
                });

                return ApiResult<List<DoctorCashAdviceModel>>.Ok(result.ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while fetching doctor cash advice list. Tenant: {Tenant}", tenant_code);
                return ApiResult<List<DoctorCashAdviceModel>>.Fail("Error occurred while fetching data.");
            }
        }

        // ─────────────────────────────────────────
        // GET BY ADVISE_ID (tenant + global)
        // ─────────────────────────────────────────
        public async Task<ApiResult<DoctorCashAdviceModel>> GetById(long advise_id, string tenant_code)
        {
            try
            {
                string sql = $@"
                    SELECT {Columns}
                    FROM doctor_cash_advice
                    WHERE deleted = false
                      AND advise_id = @advise_id
                      AND (tenant_code = @tenant_code OR tenant_code IS NULL);";

                using IDbConnection db = new NpgsqlConnection(db_conn);
                var row = await db.QueryFirstOrDefaultAsync<DoctorCashAdviceModel>(sql, new { advise_id, tenant_code });

                return row == null
                    ? ApiResult<DoctorCashAdviceModel>.Fail("Data Not Found")
                    : ApiResult<DoctorCashAdviceModel>.Ok(row);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while fetching doctor cash advice by id. AdviseId: {Id}", advise_id);
                return ApiResult<DoctorCashAdviceModel>.Fail("Error occurred while fetching data.");
            }
        }

        // ─────────────────────────────────────────
        // GET BY DOCTOR CODE (tenant + global)
        // ─────────────────────────────────────────
        public async Task<ApiResult<List<DoctorCashAdviceModel>>> GetByDcode(int dcode, string tenant_code)
        {
            try
            {
                string sql = $@"
                    SELECT {Columns}
                    FROM doctor_cash_advice
                    WHERE deleted = false
                      AND dcode = @dcode
                      AND (tenant_code = @tenant_code OR tenant_code IS NULL)
                    ORDER BY advise_id;";

                using IDbConnection db = new NpgsqlConnection(db_conn);
                var result = await db.QueryAsync<DoctorCashAdviceModel>(sql, new { dcode, tenant_code });

                return ApiResult<List<DoctorCashAdviceModel>>.Ok(result.ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while fetching doctor cash advice by dcode. Dcode: {Dcode}", dcode);
                return ApiResult<List<DoctorCashAdviceModel>>.Fail("Error occurred while fetching data.");
            }
        }
    }
}