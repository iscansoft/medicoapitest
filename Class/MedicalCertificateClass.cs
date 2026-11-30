using System;
using System.Collections.Generic;
using System.Data;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Dapper;
using medico_backend.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace medico_backend.Class
{
    public class MedicalCertificateClass
    {
        private readonly string _conn;
        private readonly ILogger<MedicalCertificateClass> _logger;

        public MedicalCertificateClass(
            IConfiguration config,
            ILogger<MedicalCertificateClass> logger)
        {
            _conn = config.GetConnectionString("conn")
                ?? throw new InvalidOperationException("Connection string 'conn' not found in configuration.");
            _logger = logger;
        }

        private IDbConnection GetConnection() => new NpgsqlConnection(_conn);

        // ════════════════════════════════════════════════════════════════════════
        //  1. TEMPLATE MANAGEMENT (CRUD)
        // ════════════════════════════════════════════════════════════════════════

        public async Task<IEnumerable<MedicalCertificateModel.CertificateTemplate>> GetTemplatesAsync(
            string tenantCode,
            string? certificateType = null,
            bool? activeOnly = true)
        {
            using var db = GetConnection();
            string sql = @"
                SELECT * 
                FROM medical_certificate_template
                WHERE tenant_code = @tenantCode 
                  AND deleted = false
                  AND (@certType IS NULL OR certificate_type ILIKE @certType)
                  AND (@activeOnly = false OR is_active = true)
                ORDER BY is_default DESC, template_name ASC";

            return await db.QueryAsync<MedicalCertificateModel.CertificateTemplate>(sql, new
            {
                tenantCode,
                certType = string.IsNullOrWhiteSpace(certificateType) ? null : certificateType.Trim(),
                activeOnly = activeOnly ?? true
            });
        }

        public async Task<MedicalCertificateModel.CertificateTemplate?> GetTemplateByIdAsync(
            long templateId,
            string tenantCode)
        {
            using var db = GetConnection();
            string sql = @"
                SELECT * 
                FROM medical_certificate_template
                WHERE template_id = @templateId 
                  AND tenant_code = @tenantCode 
                  AND deleted = false
                LIMIT 1";

            return await db.QueryFirstOrDefaultAsync<MedicalCertificateModel.CertificateTemplate>(
                sql, new { templateId, tenantCode });
        }

        public async Task<long> SaveTemplateAsync(
            MedicalCertificateModel.SaveCertificateTemplateRequest request,
            string tenantCode,
            string? userCodeStr,
            int? userCodeInt = 1)
        {
            if (string.IsNullOrWhiteSpace(request.template_name))
                throw new ArgumentException("Template name is required.");

            if (string.IsNullOrWhiteSpace(request.template_content))
                throw new ArgumentException("Template content cannot be empty.");

            // Sanitize HTML content to prevent script injection while preserving formatting
            string safeHtml = SanitizeHtml(request.template_content);
            string certType = string.IsNullOrWhiteSpace(request.certificate_type) ? "GENERAL" : request.certificate_type.Trim().ToUpperInvariant();

            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                // If setting as default, clear default flag for existing templates of the same type for this tenant
                if (request.is_default)
                {
                    await db.ExecuteAsync(@"
                        UPDATE medical_certificate_template
                        SET is_default = false, updated_at = NOW()
                        WHERE tenant_code = @tenantCode 
                          AND certificate_type = @certType
                          AND deleted = false",
                        new { tenantCode, certType }, tx);
                }

                long templateId;

                if (request.template_id.HasValue && request.template_id.Value > 0)
                {
                    // Update existing template
                    string updateSql = @"
                        UPDATE medical_certificate_template
                        SET template_name = @template_name,
                            certificate_type = @certificate_type,
                            template_content = @template_content,
                            template_version = template_version + 1,
                            is_default = @is_default,
                            is_active = @is_active,
                            updated_by = @updated_by,
                            updated_at = NOW()
                        WHERE template_id = @template_id 
                          AND tenant_code = @tenantCode 
                          AND deleted = false
                        RETURNING template_id";

                    var updatedId = await db.ExecuteScalarAsync<long?>(updateSql, new
                    {
                        template_id = request.template_id.Value,
                        template_name = request.template_name.Trim(),
                        certificate_type = certType,
                        template_content = safeHtml,
                        is_default = request.is_default,
                        is_active = request.is_active,
                        updated_by = userCodeStr ?? "system",
                        tenantCode
                    }, tx);

                    if (!updatedId.HasValue)
                        throw new KeyNotFoundException($"Template ID {request.template_id.Value} not found or has been deleted.");

                    templateId = updatedId.Value;
                }
                else
                {
                    // Create new template
                    string insertSql = @"
                        INSERT INTO medical_certificate_template
                        (
                            template_name, certificate_type, template_content,
                            template_version, is_default, is_active, deleted,
                            tenant_code, usercode, created_by, created_at,
                            updated_by, updated_at
                        )
                        VALUES
                        (
                            @template_name, @certificate_type, @template_content,
                            1, @is_default, @is_active, false,
                            @tenantCode, @usercode, @created_by, NOW(),
                            @updated_by, NOW()
                        )
                        RETURNING template_id";

                    templateId = await db.ExecuteScalarAsync<long>(insertSql, new
                    {
                        template_name = request.template_name.Trim(),
                        certificate_type = certType,
                        template_content = safeHtml,
                        is_default = request.is_default,
                        is_active = request.is_active,
                        tenantCode,
                        usercode = userCodeInt ?? 1,
                        created_by = userCodeStr ?? "system",
                        updated_by = userCodeStr ?? "system"
                    }, tx);
                }

                tx.Commit();
                return templateId;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public async Task<bool> DeleteTemplateAsync(long templateId, string tenantCode, string? userCodeStr)
        {
            using var db = GetConnection();
            string sql = @"
                UPDATE medical_certificate_template
                SET deleted = true,
                    is_active = false,
                    updated_by = @userCodeStr,
                    updated_at = NOW()
                WHERE template_id = @templateId 
                  AND tenant_code = @tenantCode 
                  AND deleted = false";

            int rows = await db.ExecuteAsync(sql, new { templateId, tenantCode, userCodeStr = userCodeStr ?? "system" });
            return rows > 0;
        }

        public async Task<bool> SetDefaultTemplateAsync(long templateId, string tenantCode, string? userCodeStr)
        {
            using var db = GetConnection();
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                var template = await db.QueryFirstOrDefaultAsync<MedicalCertificateModel.CertificateTemplate>(@"
                    SELECT * FROM medical_certificate_template
                    WHERE template_id = @templateId AND tenant_code = @tenantCode AND deleted = false",
                    new { templateId, tenantCode }, tx);

                if (template == null) return false;

                // Unset existing defaults of the same certificate_type
                await db.ExecuteAsync(@"
                    UPDATE medical_certificate_template
                    SET is_default = false, updated_at = NOW()
                    WHERE tenant_code = @tenantCode 
                      AND certificate_type = @certType
                      AND deleted = false",
                    new { tenantCode, certType = template.certificate_type }, tx);

                // Set new default
                int updated = await db.ExecuteAsync(@"
                    UPDATE medical_certificate_template
                    SET is_default = true, updated_by = @userCodeStr, updated_at = NOW()
                    WHERE template_id = @templateId AND tenant_code = @tenantCode AND deleted = false",
                    new { templateId, tenantCode, userCodeStr = userCodeStr ?? "system" }, tx);

                tx.Commit();
                return updated > 0;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        //  2. PLACEHOLDERS & PREVIEW ALONE
        // ════════════════════════════════════════════════════════════════════════

        public static List<MedicalCertificateModel.CertificatePlaceholderItem> GetSupportedPlaceholders()
        {
            return new List<MedicalCertificateModel.CertificatePlaceholderItem>
            {
                new() { placeholder = "{{patient_name}}", description = "Patient Full Name", example = "John Doe" },
                new() { placeholder = "{{uhid}}", description = "Patient UHID / Registration Code", example = "UHID-10492" },
                new() { placeholder = "{{age}}", description = "Patient Age (Years / Months / Days)", example = "34 Y / 2 M / 10 D" },
                new() { placeholder = "{{gender}}", description = "Patient Gender", example = "Male" },
                new() { placeholder = "{{doctor_name}}", description = "Consulting Doctor Name", example = "Dr. Rajesh Kumar" },
                new() { placeholder = "{{doctor_reg_no}}", description = "Doctor State / Medical Council Registration No.", example = "TNMC-84920" },
                new() { placeholder = "{{visit_date}}", description = "OP / IP Clinical Examination or Visit Date", example = "30/11/2026" },
                new() { placeholder = "{{from_date}}", description = "Medical Leave / Sickness / Rest Period Start Date", example = "01/12/2026" },
                new() { placeholder = "{{to_date}}", description = "Medical Leave / Sickness / Rest Period End Date", example = "07/12/2026" },
                new() { placeholder = "{{diagnosis}}", description = "Clinical Diagnosis / Reason for Certificate", example = "Acute Viral Bronchitis" },
                new() { placeholder = "{{remarks}}", description = "Medical Recommendations or Doctor Remarks", example = "Advised strict bed rest and plenty of fluids." },
                new() { placeholder = "{{issue_date}}", description = "Date on which Certificate is Issued", example = "30/11/2026" }
            };
        }

        public async Task<string> PreviewCertificateAsync(
            MedicalCertificateModel.PreviewCertificateRequest request,
            string tenantCode)
        {
            string rawTemplateContent = string.Empty;

            if (!string.IsNullOrWhiteSpace(request.template_content))
            {
                rawTemplateContent = request.template_content;
            }
            else if (request.template_id.HasValue && request.template_id.Value > 0)
            {
                var tmpl = await GetTemplateByIdAsync(request.template_id.Value, tenantCode);
                if (tmpl == null)
                    throw new KeyNotFoundException($"Template with ID {request.template_id.Value} not found.");
                rawTemplateContent = tmpl.template_content;
            }
            else
            {
                throw new ArgumentException("Either template_id or template_content must be provided.");
            }

            var resolvedValues = await ResolveCertificateDataAsync(
                request.custid,
                request.patcode,
                request.dcode,
                request.op_id,
                request.ip_id,
                request.patient_name,
                request.gender,
                request.age,
                request.doctor_name,
                request.doctor_reg_no,
                request.certificate_date,
                request.from_date,
                request.to_date,
                request.diagnosis,
                request.remarks,
                request.custom_placeholders,
                tenantCode);

            return ReplaceDynamicPlaceholders(rawTemplateContent, resolvedValues);
        }

        private async Task<Dictionary<string, string>> ResolveCertificateDataAsync(
            long custid,
            string? patcode,
            int? dcode,
            Guid? opId,
            Guid? ipId,
            string? inputPatientName,
            string? inputGender,
            string? inputAge,
            string? inputDoctorName,
            string? inputDoctorRegNo,
            DateTime? certificateDate,
            DateTime? fromDate,
            DateTime? toDate,
            string? diagnosis,
            string? remarks,
            Dictionary<string, string>? customPlaceholders,
            string tenantCode)
        {
            using var db = GetConnection();

            string resolvedPatName = inputPatientName ?? string.Empty;
            string resolvedUhid = patcode ?? string.Empty;
            string resolvedAge = inputAge ?? string.Empty;
            string resolvedGender = inputGender ?? string.Empty;
            string resolvedDocName = inputDoctorName ?? string.Empty;
            string resolvedDocRegNo = inputDoctorRegNo ?? string.Empty;
            DateTime? resolvedVisitDate = null;
            long resolvedCustId = custid;

            // 1. Fetch Patient details from customerdb.customer_master
            if (custid > 0 || !string.IsNullOrWhiteSpace(patcode))
            {
                var custSql = @"
                    SELECT 
                        c.custid,
                        COALESCE(NULLIF(c.custcode, ''), NULLIF(c.bhcustcode, ''), NULLIF(c.customermanualcode, ''), c.custid::text) AS patientid,
                        c.name AS patientname,
                        c.gender AS gender,
                        COALESCE(NULLIF(TRIM(CONCAT(NULLIF(c.ageyears::text, ''), ' Y / ', NULLIF(c.agemonths::text, ''), ' M / ', NULLIF(c.agedays::text, ''), ' D')), 'Y /  M /  D'), '') AS age,
                        c.dcode AS default_dcode
                    FROM customerdb.customer_master c
                    WHERE (c.custid = @custid OR c.custcode = @patcode OR c.bhcustcode = @patcode OR c.customermanualcode = @patcode)
                    LIMIT 1";

                var cust = await db.QueryFirstOrDefaultAsync<dynamic>(custSql, new { custid, patcode });
                if (cust != null)
                {
                    if (string.IsNullOrWhiteSpace(resolvedPatName)) resolvedPatName = (string?)cust.patientname ?? "";
                    if (string.IsNullOrWhiteSpace(resolvedUhid)) resolvedUhid = (string?)cust.patientid ?? "";
                    if (string.IsNullOrWhiteSpace(resolvedAge)) resolvedAge = (string?)cust.age ?? "";
                    if (string.IsNullOrWhiteSpace(resolvedGender)) resolvedGender = (string?)cust.gender ?? "";
                    if (resolvedCustId <= 0 && cust.custid != null) resolvedCustId = (long)cust.custid;
                    if (!dcode.HasValue && cust.default_dcode != null) dcode = (int?)cust.default_dcode;
                }
            }

            // 2. Fetch Doctor details from doctor_master
            if (dcode.HasValue && dcode.Value > 0)
            {
                var docSql = @"
                    SELECT 
                        dcode,
                        COALESCE(NULLIF(doctorfullname, ''), NULLIF(name, ''), '') AS docname,
                        COALESCE(NULLIF(reference, ''), NULLIF(importreference, ''), NULLIF(doctorcode, ''), '') AS regno,
                        qualification
                    FROM doctor_master
                    WHERE dcode = @dcode AND deleted = false
                    LIMIT 1";

                var doc = await db.QueryFirstOrDefaultAsync<dynamic>(docSql, new { dcode = dcode.Value });
                if (doc != null)
                {
                    if (string.IsNullOrWhiteSpace(resolvedDocName)) resolvedDocName = (string?)doc.docname ?? "";
                    if (string.IsNullOrWhiteSpace(resolvedDocRegNo)) resolvedDocRegNo = (string?)doc.regno ?? "";
                }
            }

            // 3. Resolve Visit Date from OP or IP registers
            if (opId.HasValue && opId.Value != Guid.Empty)
            {
                var opSql = @"
                    SELECT visit_date, reg_date 
                    FROM op_registration 
                    WHERE op_id = @opId AND (tenant_code = @tenantCode OR tenant_code IS NULL OR tenant_code = '') 
                    LIMIT 1";
                var op = await db.QueryFirstOrDefaultAsync<dynamic>(opSql, new { opId = opId.Value, tenantCode });
                if (op != null)
                {
                    resolvedVisitDate = op.visit_date != null ? (DateTime?)op.visit_date : (DateTime?)op.reg_date;
                }
            }
            else if (ipId.HasValue && ipId.Value != Guid.Empty)
            {
                var ipSql = @"
                    SELECT admitdate 
                    FROM inpatient_master 
                    WHERE ip_id = @ipId AND (tenant_code = @tenantCode OR tenant_code IS NULL OR tenant_code = '') 
                    LIMIT 1";
                var ip = await db.QueryFirstOrDefaultAsync<dynamic>(ipSql, new { ipId = ipId.Value, tenantCode });
                if (ip != null)
                {
                    resolvedVisitDate = (DateTime?)ip.admitdate;
                }
            }

            DateTime now = DateTime.UtcNow;
            DateTime issueDate = certificateDate ?? now;
            DateTime visitDate = resolvedVisitDate ?? issueDate;

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["patient_name"] = resolvedPatName,
                ["uhid"] = resolvedUhid,
                ["age"] = resolvedAge,
                ["gender"] = resolvedGender,
                ["doctor_name"] = resolvedDocName,
                ["doctor_reg_no"] = resolvedDocRegNo,
                ["visit_date"] = visitDate.ToString("dd/MM/yyyy"),
                ["from_date"] = fromDate.HasValue ? fromDate.Value.ToString("dd/MM/yyyy") : "-",
                ["to_date"] = toDate.HasValue ? toDate.Value.ToString("dd/MM/yyyy") : "-",
                ["diagnosis"] = diagnosis ?? "-",
                ["remarks"] = remarks ?? "-",
                ["issue_date"] = issueDate.ToString("dd/MM/yyyy"),
                ["_resolved_custid"] = resolvedCustId.ToString()
            };

            // Custom placeholders
            if (customPlaceholders != null)
            {
                foreach (var kvp in customPlaceholders)
                {
                    if (!map.ContainsKey(kvp.Key))
                    {
                        map[kvp.Key] = kvp.Value ?? string.Empty;
                    }
                }
            }

            return map;
        }

        public static string ReplaceDynamicPlaceholders(string htmlTemplate, Dictionary<string, string> values)
        {
            if (string.IsNullOrWhiteSpace(htmlTemplate)) return string.Empty;

            string output = htmlTemplate;

            foreach (var kvp in values)
            {
                if (kvp.Key.StartsWith("_")) continue;

                // Match {{key}}, {{ KEY }}, {{Key}}
                string pattern = @"\{\{\s*" + Regex.Escape(kvp.Key) + @"\s*\}\}";
                output = Regex.Replace(output, pattern, kvp.Value ?? string.Empty, RegexOptions.IgnoreCase);
            }

            // Remove any leftover unresolved {{...}} placeholders so raw markup does not leak
            output = Regex.Replace(output, @"\{\{\s*[\w\.\-]+\s*\}\}", "-", RegexOptions.IgnoreCase);

            return output;
        }

        public static string SanitizeHtml(string? html)
        {
            if (string.IsNullOrWhiteSpace(html)) return string.Empty;

            string clean = html;

            // Strip dangerous tags: <script>, <iframe>, <object>, <embed>, <applet>, <form>
            clean = Regex.Replace(clean, @"<script[\s\S]*?</script>", "", RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"<iframe[\s\S]*?</iframe>", "", RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"<object[\s\S]*?</object>", "", RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"<embed[\s\S]*?>", "", RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"<applet[\s\S]*?</applet>", "", RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"<form[\s\S]*?</form>", "", RegexOptions.IgnoreCase);

            // Strip inline javascript handlers: onclick=, onload=, onerror=, onmouseover=, etc.
            clean = Regex.Replace(clean, @"\s+on\w+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", "", RegexOptions.IgnoreCase);

            // Neutralize javascript: in href or src
            clean = Regex.Replace(clean, @"(href|src)\s*=\s*[""']?\s*javascript:[^""'>]*[""']?", "$1=\"#\"", RegexOptions.IgnoreCase);

            return clean;
        }
    }
}
