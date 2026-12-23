using Dapper;
using Npgsql;
using System.Data;
using Medico_Backend.Model;

namespace Medico_Backend.Class
{
    public class ReimbursementCompanyMasterClass
    {
        private readonly string db_conn;

        public ReimbursementCompanyMasterClass(IConfiguration configuration)
        {
            db_conn = configuration.GetConnectionString("conn");
        }

        // ─────────────────────────────────────────
        // GET NEXT RICODE
        // ─────────────────────────────────────────
        public async Task<decimal> GetNextRiCode(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"SELECT COALESCE(MAX(ricode), 0) + 1
                           FROM reimbursement_company_master
                           WHERE tenant_code = @tenant_code";

            return await db.ExecuteScalarAsync<decimal>(sql, new { tenant_code });
        }

        private static bool IsDigitsOnly(string value) =>
            value.Trim().All(char.IsDigit);

        private static async Task<string?> ValidateReimbursementAsync(
            IDbConnection db, ReimbursementCompanyMasterModel data, string tenant_code, decimal? excludeRicode)
        {
            if (string.IsNullOrWhiteSpace(data.name))
                return "Name is required.";

            if (string.IsNullOrWhiteSpace(data.shortname))
                return "Short name is required.";

            if (data.areacode.HasValue && data.areacode.Value < 0)
                return "Area code cannot be negative.";

            if (!string.IsNullOrWhiteSpace(data.lcode)
                && decimal.TryParse(data.lcode.Trim(), out var lcodeVal) && lcodeVal < 0)
                return "Location code cannot be negative.";

            if (data.orderno < 0)
                return "Order no cannot be negative.";

            if (data.ftcode < 0)
                return "Fee type code cannot be negative.";

            if (!string.IsNullOrWhiteSpace(data.mobile) && !IsDigitsOnly(data.mobile))
                return "Mobile number must contain only digits.";

            if (!string.IsNullOrWhiteSpace(data.phone) && !IsDigitsOnly(data.phone))
                return "Phone number must contain only digits.";

            if (!string.IsNullOrWhiteSpace(data.fax) && !IsDigitsOnly(data.fax))
                return "Fax number must contain only digits.";

            string cleanName = data.name.Trim();
            string cleanShort = data.shortname.Trim();
            data.name = cleanName;
            data.shortname = cleanShort;
            data.mobile = data.mobile?.Trim();
            data.phone = data.phone?.Trim();
            data.fax = data.fax?.Trim();

            bool nameExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM reimbursement_company_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeRicode IS NULL OR ricode <> @excludeRicode)
                      AND LOWER(TRIM(name)) = LOWER(@cleanName)
                )",
                new { tenant_code, excludeRicode, cleanName });

            if (nameExists)
                return $"Reimbursement name '{cleanName}' already exists.";

            bool shortExists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM reimbursement_company_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(deleted, false) = false
                      AND (@excludeRicode IS NULL OR ricode <> @excludeRicode)
                      AND shortname IS NOT NULL AND TRIM(shortname) <> ''
                      AND LOWER(TRIM(shortname)) = LOWER(@cleanShort)
                )",
                new { tenant_code, excludeRicode, cleanShort });

            if (shortExists)
                return $"Short name '{cleanShort}' already exists.";

            return null;
        }

        // ─────────────────────────────────────────
        // INSERT
        // ─────────────────────────────────────────
        public async Task<string> Insert(ReimbursementCompanyMasterModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateReimbursementAsync(db, data, tenant_code, null);
                if (validationError != null)
                    return validationError;

                data.tenant_code = tenant_code;
                data.ricode = await GetNextRiCode(tenant_code);
                data.entereddate = DateTime.UtcNow;
                data.ibsdate = DateTime.UtcNow;
                data.deleted = false;

                string sql = @"
                    INSERT INTO reimbursement_company_master
                    (
                        ricode, orderno, ftcode, shortname, name,
                        address, city, pincode, state, country,
                        phone, contactname, mobile, fax, email,
                        website, description, areacode, deleted,
                        usercode, computercode, entereddate, ibsdate,
                        lcode, monthlytype, tenant_code
                    )
                    VALUES
                    (
                        @ricode, @orderno, @ftcode, @shortname, @name,
                        @address, @city, @pincode, @state, @country,
                        @phone, @contactname, @mobile, @fax, @email,
                        @website, @description, @areacode, @deleted,
                        @usercode, @computercode, @entereddate, @ibsdate,
                        @lcode, @monthlytype, @tenant_code
                    )";

                await db.ExecuteAsync(sql, data);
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
        public async Task<string> Update(ReimbursementCompanyMasterModel data, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string? validationError = await ValidateReimbursementAsync(db, data, tenant_code, data.ricode);
                if (validationError != null)
                    return validationError;

                data.tenant_code = tenant_code;
                data.ibsdate = DateTime.UtcNow;

                string sql = @"
                    UPDATE reimbursement_company_master
                    SET
                        orderno      = @orderno,
                        ftcode       = @ftcode,
                        shortname    = @shortname,
                        name         = @name,
                        address      = @address,
                        city         = @city,
                        pincode      = @pincode,
                        state        = @state,
                        country      = @country,
                        phone        = @phone,
                        contactname  = @contactname,
                        mobile       = @mobile,
                        fax          = @fax,
                        email        = @email,
                        website      = @website,
                        description  = @description,
                        areacode     = @areacode,
                        deleted      = @deleted,
                        usercode     = @usercode,
                        computercode = @computercode,
                        ibsdate      = @ibsdate,
                        lcode        = @lcode,
                        monthlytype  = @monthlytype,
                        tenant_code  = @tenant_code
                    WHERE ricode = @ricode
                    AND tenant_code = @tenant_code";

                await db.ExecuteAsync(sql, data);
                return "Success";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // DELETE
        // ─────────────────────────────────────────
        public async Task<string> Delete(decimal ricode, string tenant_code)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(db_conn);

                string sql = @"
                    UPDATE reimbursement_company_master
                    SET deleted = true,
                        ibsdate = now()
                    WHERE ricode = @ricode
                    AND tenant_code = @tenant_code";

                await db.ExecuteAsync(sql, new { ricode, tenant_code });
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
        public async Task<List<ReimbursementCompanyMasterModel>> Get(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT * FROM reimbursement_company_master
                WHERE deleted = false
                AND tenant_code = @tenant_code
                ORDER BY orderno";

            var result = await db.QueryAsync<ReimbursementCompanyMasterModel>(sql, new { tenant_code });
            return result.ToList();
        }

        // ─────────────────────────────────────────
        // GET BY RICODE
        // ─────────────────────────────────────────
        public async Task<ReimbursementCompanyMasterModel?> GetByRiCode(decimal ricode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT * FROM reimbursement_company_master
                WHERE deleted = false
                AND ricode = @ricode
                AND tenant_code = @tenant_code";

            return await db.QueryFirstOrDefaultAsync<ReimbursementCompanyMasterModel>(
                sql, new { ricode, tenant_code });
        }

        // ─────────────────────────────────────────
        // SEARCH BY NAME
        // ─────────────────────────────────────────
        public async Task<List<ReimbursementCompanyMasterModel>> SearchByName(string name, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT * FROM reimbursement_company_master
                WHERE deleted = false
                AND tenant_code = @tenant_code
                AND LOWER(name) LIKE LOWER(@name)
                ORDER BY orderno";

            var result = await db.QueryAsync<ReimbursementCompanyMasterModel>(
                sql, new { name = $"%{name}%", tenant_code });
            return result.ToList();
        }

        // ─────────────────────────────────────────
        // GET BY FTCODE
        // ─────────────────────────────────────────
        public async Task<List<ReimbursementCompanyMasterModel>> GetByFtCode(int ftcode, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(db_conn);

            string sql = @"
                SELECT * FROM reimbursement_company_master
                WHERE deleted = false
                AND tenant_code = @tenant_code
                AND ftcode = @ftcode
                ORDER BY orderno";

            var result = await db.QueryAsync<ReimbursementCompanyMasterModel>(
                sql, new { ftcode, tenant_code });
            return result.ToList();
        }
    }
}