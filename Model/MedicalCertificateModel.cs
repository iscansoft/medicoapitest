using System;
using System.Collections.Generic;

namespace medico_backend.Model
{
    public class MedicalCertificateModel
    {
        /// <summary>
        /// Entity representing medical_certificate_template table.
        /// </summary>
        public class CertificateTemplate
        {
            public long template_id { get; set; }
            public string template_name { get; set; } = string.Empty;
            public string certificate_type { get; set; } = "GENERAL";
            public string template_content { get; set; } = string.Empty;
            public int template_version { get; set; } = 1;
            public bool is_default { get; set; } = false;
            public bool is_active { get; set; } = true;
            public bool deleted { get; set; } = false;
            public string tenant_code { get; set; } = string.Empty;
            public int? usercode { get; set; } = 1;
            public string? created_by { get; set; }
            public DateTime created_at { get; set; } = DateTime.UtcNow;
            public string? updated_by { get; set; }
            public DateTime updated_at { get; set; } = DateTime.UtcNow;
        }

        // ────────────────────────────────────────────────────────────────────────
        //  DTOs
        // ────────────────────────────────────────────────────────────────────────

        public class SaveCertificateTemplateRequest
        {
            public long? template_id { get; set; }
            public string template_name { get; set; } = string.Empty;
            public string certificate_type { get; set; } = "GENERAL"; // SICKNESS, FITNESS, MEDICAL_LEAVE, ATTENDANCE, GENERAL
            public string template_content { get; set; } = string.Empty;
            public int? template_version { get; set; } = 1;
            public bool is_default { get; set; } = false;
            public bool is_active { get; set; } = true;
        }

        public class PreviewCertificateRequest
        {
            public long? template_id { get; set; }
            public string? template_content { get; set; }
            public long custid { get; set; }
            public string? patcode { get; set; }
            public Guid? op_id { get; set; }
            public Guid? ip_id { get; set; }
            public int? dcode { get; set; }
            public string? doctor_name { get; set; }
            public string? doctor_reg_no { get; set; }
            public string? patient_name { get; set; }
            public string? gender { get; set; }
            public string? age { get; set; }
            public DateTime? certificate_date { get; set; }
            public DateTime? from_date { get; set; }
            public DateTime? to_date { get; set; }
            public string? diagnosis { get; set; }
            public string? remarks { get; set; }
            public Dictionary<string, string>? custom_placeholders { get; set; }
        }

        public class CertificatePlaceholderItem
        {
            public string placeholder { get; set; } = string.Empty;
            public string description { get; set; } = string.Empty;
            public string example { get; set; } = string.Empty;
        }
    }
}
