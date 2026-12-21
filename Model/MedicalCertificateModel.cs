using Microsoft.AspNetCore.Http;

namespace medico_backend.Model
{
    public class MedicalCategoryMasterModel
    {
        public int medicalcategoryid { get; set; }
        public string category_name { get; set; } = string.Empty;
        public int? usercode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public bool isdeleted { get; set; }
        public string? tenant_code { get; set; }
    }

    public class MedicalTemplateMasterModel
    {
        public int medicaltemplateid { get; set; }
        public string template_name { get; set; } = string.Empty;
        public int? usercode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public bool isdeleted { get; set; }
        public string? tenant_code { get; set; }
    }

    public class MedicalCertificateMasterModel
    {
        public int medicalcertificateid { get; set; }
        public decimal custid { get; set; }
        public int medicalcategoryid { get; set; }
        public int medicaltemplateid { get; set; }
        public string? medicalcertificatepath { get; set; }
        public Guid? ip_id { get; set; }
        public Guid? op_id { get; set; }
        public int? usercode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public bool isdeleted { get; set; }
        public string? tenant_code { get; set; }
    }

    public class MedicalCertificateResponse : MedicalCertificateMasterModel
    {
        public string? category_name { get; set; }
        public string? template_name { get; set; }
    }

    public class MedicalCertificateSaveForm
    {
        public int medicalcertificateid { get; set; }
        public decimal custid { get; set; }
        public int medicalcategoryid { get; set; }
        public int medicaltemplateid { get; set; }
        public Guid? ip_id { get; set; }
        public Guid? op_id { get; set; }
        public int? usercode { get; set; }
        public IFormFile? file { get; set; }
    }
}
