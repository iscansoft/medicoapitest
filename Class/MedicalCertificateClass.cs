using Dapper;
using medico_backend.Model;
using medico_backend.Services;
using Npgsql;
using System.Data;

namespace medico_backend.Class
{
    public class MedicalCertificateClass
    {
        private readonly string _dbConn;
        private readonly S3ImageService _s3;

        public MedicalCertificateClass(IConfiguration configuration, S3ImageService s3)
        {
            _dbConn = configuration.GetConnectionString("conn")
                ?? throw new InvalidOperationException("Connection string 'conn' not found.");
            _s3 = s3;
        }

        private IDbConnection GetConnection() => new NpgsqlConnection(_dbConn);

        // ═══════════════════════════════════════════════════════════════════════
        //  1. MEDICAL CATEGORY MASTER CRUD
        // ═══════════════════════════════════════════════════════════════════════

        public async Task<List<MedicalCategoryMasterModel>> GetCategories(string tenant_code)
        {
            using var db = GetConnection();
            var rows = await db.QueryAsync<MedicalCategoryMasterModel>(
                @"SELECT medicalcategoryid, category_name, usercode, entereddate, ibsdate, isdeleted, tenant_code
                  FROM medical_category_master
                  WHERE tenant_code = @tenant_code
                    AND COALESCE(isdeleted, false) = false
                  ORDER BY medicalcategoryid DESC",
                new { tenant_code });
            return rows.ToList();
        }

        public async Task<MedicalCategoryMasterModel?> GetCategoryById(int id, string tenant_code)
        {
            using var db = GetConnection();
            return await db.QueryFirstOrDefaultAsync<MedicalCategoryMasterModel>(
                @"SELECT medicalcategoryid, category_name, usercode, entereddate, ibsdate, isdeleted, tenant_code
                  FROM medical_category_master
                  WHERE medicalcategoryid = @id
                    AND tenant_code = @tenant_code
                    AND COALESCE(isdeleted, false) = false",
                new { id, tenant_code });
        }

        public async Task<(string status, int? id)> InsertCategory(MedicalCategoryMasterModel data, string tenant_code)
        {
            if (string.IsNullOrWhiteSpace(data.category_name))
                return ("category_name is required", null);

            string cleanName = data.category_name.Trim();
            using var db = GetConnection();

            bool exists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM medical_category_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND LOWER(TRIM(category_name)) = LOWER(@cleanName)
                )",
                new { tenant_code, cleanName });

            if (exists)
                return ("Category name already exists", null);

            int newId = await db.ExecuteScalarAsync<int>(
                @"INSERT INTO medical_category_master
                      (category_name, usercode, entereddate, ibsdate, isdeleted, tenant_code)
                  VALUES (@category_name, @usercode, now(), now(), false, @tenant_code)
                  RETURNING medicalcategoryid",
                new { category_name = cleanName, data.usercode, tenant_code });

            return ("Success", newId);
        }

        public async Task<string> UpdateCategory(MedicalCategoryMasterModel data, string tenant_code)
        {
            if (data.medicalcategoryid <= 0)
                return "medicalcategoryid is required";
            if (string.IsNullOrWhiteSpace(data.category_name))
                return "category_name is required";

            string cleanName = data.category_name.Trim();
            using var db = GetConnection();

            bool exists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM medical_category_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND medicalcategoryid <> @id
                      AND LOWER(TRIM(category_name)) = LOWER(@cleanName)
                )",
                new { tenant_code, id = data.medicalcategoryid, cleanName });

            if (exists)
                return "Category name already exists";

            int rows = await db.ExecuteAsync(
                @"UPDATE medical_category_master
                     SET category_name = @category_name,
                         usercode      = COALESCE(@usercode, usercode),
                         ibsdate       = now()
                   WHERE medicalcategoryid = @medicalcategoryid
                     AND tenant_code       = @tenant_code
                     AND COALESCE(isdeleted, false) = false",
                new { data.medicalcategoryid, category_name = cleanName, data.usercode, tenant_code });

            return rows > 0 ? "Success" : "Category not found";
        }

        public async Task<string> DeleteCategory(int id, string tenant_code)
        {
            using var db = GetConnection();
            int rows = await db.ExecuteAsync(
                @"UPDATE medical_category_master
                     SET isdeleted = true,
                         ibsdate   = now()
                   WHERE medicalcategoryid = @id
                     AND tenant_code       = @tenant_code
                     AND COALESCE(isdeleted, false) = false",
                new { id, tenant_code });

            return rows > 0 ? "Success" : "Category not found";
        }

        // ═══════════════════════════════════════════════════════════════════════
        //  2. MEDICAL TEMPLATE MASTER CRUD
        // ═══════════════════════════════════════════════════════════════════════

        public async Task<List<MedicalTemplateMasterModel>> GetTemplates(string tenant_code, int? medicalcategoryid = null)
        {
            using var db = GetConnection();
            var rows = await db.QueryAsync<MedicalTemplateMasterModel>(
                @"SELECT t.medicaltemplateid, t.medicalcategoryid, c.category_name,
                         t.template_name, t.template_path, t.usercode, t.entereddate, t.ibsdate, t.isdeleted, t.tenant_code
                  FROM medical_template_master t
                  LEFT JOIN medical_category_master c
                         ON c.medicalcategoryid = t.medicalcategoryid
                        AND c.tenant_code = t.tenant_code
                  WHERE t.tenant_code = @tenant_code
                    AND COALESCE(t.isdeleted, false) = false
                    AND (@medicalcategoryid IS NULL OR t.medicalcategoryid = @medicalcategoryid)
                  ORDER BY t.medicaltemplateid DESC",
                new { tenant_code, medicalcategoryid });
            return rows.ToList();
        }

        public async Task<MedicalTemplateMasterModel?> GetTemplateById(int id, string tenant_code)
        {
            using var db = GetConnection();
            return await db.QueryFirstOrDefaultAsync<MedicalTemplateMasterModel>(
                @"SELECT t.medicaltemplateid, t.medicalcategoryid, c.category_name,
                         t.template_name, t.template_path, t.usercode, t.entereddate, t.ibsdate, t.isdeleted, t.tenant_code
                  FROM medical_template_master t
                  LEFT JOIN medical_category_master c
                         ON c.medicalcategoryid = t.medicalcategoryid
                        AND c.tenant_code = t.tenant_code
                  WHERE t.medicaltemplateid = @id
                    AND t.tenant_code = @tenant_code
                    AND COALESCE(t.isdeleted, false) = false",
                new { id, tenant_code });
        }

        public async Task<(string status, MedicalTemplateMasterModel? data)> InsertTemplate(
            MedicalTemplateSaveForm req, string tenant_code)
        {
            if (string.IsNullOrWhiteSpace(req.template_name))
                return ("template_name is required", null);

            string? pdfErr = ValidatePdf(req.file, required: false);
            if (pdfErr != null)
                return (pdfErr, null);

            string cleanName = req.template_name.Trim();
            using var db = GetConnection();

            bool exists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM medical_template_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND COALESCE(medicalcategoryid, 0) = COALESCE(@medicalcategoryid, 0)
                      AND LOWER(TRIM(template_name)) = LOWER(@cleanName)
                )",
                new { tenant_code, req.medicalcategoryid, cleanName });

            if (exists)
                return ("Template name already exists in this category", null);

            int newId = await db.ExecuteScalarAsync<int>(
                @"INSERT INTO medical_template_master
                      (medicalcategoryid, template_name, usercode, entereddate, ibsdate, isdeleted, tenant_code)
                  VALUES (@medicalcategoryid, @template_name, @usercode, now(), now(), false, @tenant_code)
                  RETURNING medicaltemplateid",
                new { req.medicalcategoryid, template_name = cleanName, req.usercode, tenant_code });

            if (req.file != null && req.file.Length > 0)
            {
                string prefix = $"template_{SanitizePrefixPart(cleanName)}";
                string? minioPath = await _s3.UploadAsync(req.file, tenant_code, "medical_templates", newId, prefix);
                if (string.IsNullOrWhiteSpace(minioPath))
                    return ("Failed to upload template PDF to MinIO", null);

                await db.ExecuteAsync(
                    @"UPDATE medical_template_master
                         SET template_path = @minioPath,
                             ibsdate       = now()
                       WHERE medicaltemplateid = @newId
                         AND tenant_code       = @tenant_code",
                    new { minioPath, newId, tenant_code });
            }

            return ("Success", await GetTemplateById(newId, tenant_code));
        }

        public async Task<(string status, MedicalTemplateMasterModel? data)> UpdateTemplate(
            MedicalTemplateSaveForm req, string tenant_code)
        {
            if (req.medicaltemplateid <= 0)
                return ("medicaltemplateid is required", null);
            if (string.IsNullOrWhiteSpace(req.template_name))
                return ("template_name is required", null);

            string? pdfErr = ValidatePdf(req.file, required: false);
            if (pdfErr != null)
                return (pdfErr, null);

            var existing = await GetTemplateById(req.medicaltemplateid, tenant_code);
            if (existing == null)
                return ("Template not found", null);

            string cleanName = req.template_name.Trim();
            using var db = GetConnection();

            int? targetCategoryId = req.medicalcategoryid ?? existing.medicalcategoryid;
            bool exists = await db.ExecuteScalarAsync<bool>(
                @"SELECT EXISTS (
                    SELECT 1 FROM medical_template_master
                    WHERE tenant_code = @tenant_code
                      AND COALESCE(isdeleted, false) = false
                      AND medicaltemplateid <> @id
                      AND COALESCE(medicalcategoryid, 0) = COALESCE(@targetCategoryId, 0)
                      AND LOWER(TRIM(template_name)) = LOWER(@cleanName)
                )",
                new { tenant_code, id = req.medicaltemplateid, targetCategoryId, cleanName });

            if (exists)
                return ("Template name already exists in this category", null);

            string? newPath = existing.template_path;
            if (req.file != null && req.file.Length > 0)
            {
                string prefix = $"template_{SanitizePrefixPart(cleanName)}";
                newPath = await _s3.ReplaceAsync(
                    req.file,
                    existing.template_path,
                    tenant_code,
                    "medical_templates",
                    req.medicaltemplateid,
                    prefix);
            }

            int rows = await db.ExecuteAsync(
                @"UPDATE medical_template_master
                     SET medicalcategoryid = COALESCE(@medicalcategoryid, medicalcategoryid),
                         template_name     = @template_name,
                         template_path     = @template_path,
                         usercode          = COALESCE(@usercode, usercode),
                         ibsdate           = now()
                   WHERE medicaltemplateid = @medicaltemplateid
                     AND tenant_code       = @tenant_code
                     AND COALESCE(isdeleted, false) = false",
                new { req.medicaltemplateid, req.medicalcategoryid, template_name = cleanName, template_path = newPath, req.usercode, tenant_code });

            return rows > 0 ? ("Success", await GetTemplateById(req.medicaltemplateid, tenant_code)) : ("Template not found", null);
        }

        public async Task<(byte[] Data, string ContentType, string FileName)?> DecodeTemplateByIdAsync(
            int id, string tenant_code)
        {
            var existing = await GetTemplateById(id, tenant_code);
            if (existing == null || string.IsNullOrWhiteSpace(existing.template_path))
                return null;

            var res = await _s3.DownloadAsync(existing.template_path);
            if (res == null) return null;
            return (res.Value.Data, GuessDocumentContentType(res.Value.FileName, res.Value.ContentType), res.Value.FileName);
        }

        public async Task<string> DeleteTemplate(int id, string tenant_code)
        {
            using var db = GetConnection();
            int rows = await db.ExecuteAsync(
                @"UPDATE medical_template_master
                     SET isdeleted = true,
                         ibsdate   = now()
                   WHERE medicaltemplateid = @id
                     AND tenant_code       = @tenant_code
                     AND COALESCE(isdeleted, false) = false",
                new { id, tenant_code });

            return rows > 0 ? "Success" : "Template not found";
        }

        // ═══════════════════════════════════════════════════════════════════════
        //  3. MEDICAL CERTIFICATE MASTER CRUD + MINIO PDF STORAGE
        // ═══════════════════════════════════════════════════════════════════════

        private static string SanitizePrefixPart(string name) =>
            string.Join("_", name.Trim().Split(new[] { ' ', '/', '\\' }, StringSplitOptions.RemoveEmptyEntries));

        private static string? ValidatePdf(IFormFile? file, bool required)
        {
            if (file == null || file.Length == 0)
                return required ? "Document file is required" : null;

            return null;
        }

        private static string GuessDocumentContentType(string fileName, string fallback)
        {
            return Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".pdf"  => "application/pdf",
                ".doc"  => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xls"  => "application/vnd.ms-excel",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ".csv"  => "text/csv",
                ".txt"  => "text/plain",
                ".rtf"  => "application/rtf",
                _       => string.IsNullOrWhiteSpace(fallback) ? "application/octet-stream" : fallback
            };
        }

        public async Task<List<MedicalCertificateResponse>> GetCertificates(
            string tenant_code,
            decimal? custid = null,
            Guid? op_id = null,
            Guid? ip_id = null,
            DateTime? fromdate = null,
            DateTime? todate = null)
        {
            DateTime? fromDt = fromdate?.Date;
            DateTime? toDtExclusive = todate?.Date.AddDays(1);

            using var db = GetConnection();
            var rows = await db.QueryAsync<MedicalCertificateResponse>(
                @"SELECT mc.medicalcertificateid,
                         mc.custid,
                         mc.medicalcategoryid,
                         c.category_name,
                         mc.medicaltemplateid,
                         t.template_name,
                         mc.medicalcertificatepath,
                         mc.ip_id,
                         mc.op_id,
                         mc.usercode,
                         mc.entereddate,
                         mc.ibsdate,
                         mc.isdeleted,
                         mc.tenant_code
                  FROM medical_certificate_master mc
                  LEFT JOIN medical_category_master c
                         ON c.medicalcategoryid = mc.medicalcategoryid
                        AND c.tenant_code = mc.tenant_code
                  LEFT JOIN medical_template_master t
                         ON t.medicaltemplateid = mc.medicaltemplateid
                        AND t.tenant_code = mc.tenant_code
                  WHERE mc.tenant_code = @tenant_code
                    AND COALESCE(mc.isdeleted, false) = false
                    AND (@custid IS NULL OR mc.custid = @custid)
                    AND (@op_id IS NULL OR mc.op_id = @op_id)
                    AND (@ip_id IS NULL OR mc.ip_id = @ip_id)
                    AND (@fromDt IS NULL OR mc.entereddate >= @fromDt)
                    AND (@toDtExclusive IS NULL OR mc.entereddate < @toDtExclusive)
                  ORDER BY mc.medicalcertificateid DESC",
                new { tenant_code, custid, op_id, ip_id, fromDt, toDtExclusive });

            return rows.ToList();
        }

        public async Task<MedicalCertificateResponse?> GetCertificateById(int id, string tenant_code)
        {
            using var db = GetConnection();
            return await db.QueryFirstOrDefaultAsync<MedicalCertificateResponse>(
                @"SELECT mc.medicalcertificateid,
                         mc.custid,
                         mc.medicalcategoryid,
                         c.category_name,
                         mc.medicaltemplateid,
                         t.template_name,
                         mc.medicalcertificatepath,
                         mc.ip_id,
                         mc.op_id,
                         mc.usercode,
                         mc.entereddate,
                         mc.ibsdate,
                         mc.isdeleted,
                         mc.tenant_code
                  FROM medical_certificate_master mc
                  LEFT JOIN medical_category_master c
                         ON c.medicalcategoryid = mc.medicalcategoryid
                        AND c.tenant_code = mc.tenant_code
                  LEFT JOIN medical_template_master t
                         ON t.medicaltemplateid = mc.medicaltemplateid
                        AND t.tenant_code = mc.tenant_code
                  WHERE mc.medicalcertificateid = @id
                    AND mc.tenant_code = @tenant_code
                    AND COALESCE(mc.isdeleted, false) = false",
                new { id, tenant_code });
        }

        public async Task<(string status, MedicalCertificateResponse? data)> InsertCertificate(
            MedicalCertificateSaveForm req, string tenant_code)
        {
            if (req.custid <= 0)
                return ("custid is required", null);
            if (req.medicalcategoryid <= 0)
                return ("medicalcategoryid is required", null);
            if (req.medicaltemplateid <= 0)
                return ("medicaltemplateid is required", null);

            string? pdfErr = ValidatePdf(req.file, required: true);
            if (pdfErr != null)
                return (pdfErr, null);

            using var db = GetConnection();
            int newId = await db.ExecuteScalarAsync<int>(
                @"INSERT INTO medical_certificate_master
                      (custid, medicalcategoryid, medicaltemplateid, ip_id, op_id, usercode, entereddate, ibsdate, isdeleted, tenant_code)
                  VALUES (@custid, @medicalcategoryid, @medicaltemplateid, @ip_id, @op_id, @usercode, now(), now(), false, @tenant_code)
                  RETURNING medicalcertificateid",
                new
                {
                    req.custid,
                    req.medicalcategoryid,
                    req.medicaltemplateid,
                    req.ip_id,
                    req.op_id,
                    req.usercode,
                    tenant_code
                });

            string? minioPath = await _s3.UploadAsync(req.file!, tenant_code, "medical_certificates", newId, "certificate");
            if (string.IsNullOrWhiteSpace(minioPath))
                return ("Failed to upload PDF to MinIO", null);

            await db.ExecuteAsync(
                @"UPDATE medical_certificate_master
                     SET medicalcertificatepath = @minioPath,
                         ibsdate = now()
                   WHERE medicalcertificateid = @newId
                     AND tenant_code = @tenant_code",
                new { minioPath, newId, tenant_code });

            var saved = await GetCertificateById(newId, tenant_code);
            return ("Success", saved);
        }

        public async Task<(string status, MedicalCertificateResponse? data)> UpdateCertificate(
            MedicalCertificateSaveForm req, string tenant_code)
        {
            if (req.medicalcertificateid <= 0)
                return ("medicalcertificateid is required", null);

            string? pdfErr = ValidatePdf(req.file, required: false);
            if (pdfErr != null)
                return (pdfErr, null);

            var existing = await GetCertificateById(req.medicalcertificateid, tenant_code);
            if (existing == null)
                return ("Medical certificate not found", null);

            string? newPath = existing.medicalcertificatepath;
            if (req.file != null && req.file.Length > 0)
            {
                newPath = await _s3.ReplaceAsync(
                    req.file,
                    existing.medicalcertificatepath,
                    tenant_code,
                    "medical_certificates",
                    req.medicalcertificateid,
                    "certificate");
            }

            using var db = GetConnection();
            await db.ExecuteAsync(
                @"UPDATE medical_certificate_master
                     SET custid                 = CASE WHEN @custid > 0 THEN @custid ELSE custid END,
                         medicalcategoryid      = CASE WHEN @medicalcategoryid > 0 THEN @medicalcategoryid ELSE medicalcategoryid END,
                         medicaltemplateid      = CASE WHEN @medicaltemplateid > 0 THEN @medicaltemplateid ELSE medicaltemplateid END,
                         ip_id                  = COALESCE(@ip_id, ip_id),
                         op_id                  = COALESCE(@op_id, op_id),
                         medicalcertificatepath = @medicalcertificatepath,
                         usercode               = COALESCE(@usercode, usercode),
                         ibsdate                = now()
                   WHERE medicalcertificateid = @medicalcertificateid
                     AND tenant_code          = @tenant_code
                     AND COALESCE(isdeleted, false) = false",
                new
                {
                    req.medicalcertificateid,
                    req.custid,
                    req.medicalcategoryid,
                    req.medicaltemplateid,
                    req.ip_id,
                    req.op_id,
                    medicalcertificatepath = newPath,
                    req.usercode,
                    tenant_code
                });

            var updated = await GetCertificateById(req.medicalcertificateid, tenant_code);
            return ("Success", updated);
        }

        public async Task<string> DeleteCertificate(int id, string tenant_code)
        {
            var existing = await GetCertificateById(id, tenant_code);
            if (existing == null)
                return "Medical certificate not found";

            using var db = GetConnection();
            await db.ExecuteAsync(
                @"UPDATE medical_certificate_master
                     SET isdeleted = true,
                         ibsdate   = now()
                   WHERE medicalcertificateid = @id
                     AND tenant_code          = @tenant_code
                     AND COALESCE(isdeleted, false) = false",
                new { id, tenant_code });

            return "Success";
        }

        public async Task<(byte[] Data, string ContentType, string FileName)?> DecodeCertificateByIdAsync(
            int id, string tenant_code)
        {
            var existing = await GetCertificateById(id, tenant_code);
            if (existing == null || string.IsNullOrWhiteSpace(existing.medicalcertificatepath))
                return null;

            var res = await _s3.DownloadAsync(existing.medicalcertificatepath);
            if (res == null) return null;
            return (res.Value.Data, GuessDocumentContentType(res.Value.FileName, res.Value.ContentType), res.Value.FileName);
        }

        public async Task<(byte[] Data, string ContentType, string FileName)?> DecodeCertificateByPathAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var res = await _s3.DownloadAsync(path);
            if (res == null) return null;
            return (res.Value.Data, GuessDocumentContentType(res.Value.FileName, res.Value.ContentType), res.Value.FileName);
        }
    }
}
