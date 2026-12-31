using Dapper.Contrib.Extensions;
using Microsoft.AspNetCore.Http;

namespace medico_backend.Model
{
    [Table("medical_category_master")]
    public class MedicalCategoryMasterModel
    {
        [Key]
        public int medicalcategoryid { get; set; }
        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Category name is required")]
        public string category_name { get; set; } = string.Empty;
        public int? usercode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public bool isdeleted { get; set; }
        public string? tenant_code { get; set; }
    }

    [Table("medical_template_master")]
    public class MedicalTemplateMasterModel
    {
        [Key]
        public int medicaltemplateid { get; set; }
        public int? medicalcategoryid { get; set; }
        [Computed]
        public string? category_name { get; set; }
        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Template name is required")]
        public string template_name { get; set; } = string.Empty;
        public string? template_path { get; set; }
        public int? usercode { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public bool isdeleted { get; set; }
        public string? tenant_code { get; set; }
    }

    public class MedicalTemplateSaveForm
    {
        public int medicaltemplateid { get; set; }
        public int? medicalcategoryid { get; set; }
        [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Template name is required")]
        public string template_name { get; set; } = string.Empty;
        public int? usercode { get; set; }
        public IFormFile? file { get; set; }
    }

    [Table("medical_certificate_master")]
    public class MedicalCertificateMasterModel
    {
        [Key]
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
