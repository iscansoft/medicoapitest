using Dapper.Contrib.Extensions;

namespace medico_backend.Model
{
    // ─────────────────────────────────────────────────────────────
    // TABLE MODELS
    // ─────────────────────────────────────────────────────────────
    [Table("op_master_mane")]
    public class OpMasterManeModel
    {
        [ExplicitKey] public Guid mane_id { get; set; } = Guid.NewGuid();
        public string pattern_text { get; set; } = string.Empty;   // 1-0-1-0
        public string morning { get; set; } = "0";
        public string afternoon { get; set; } = "0";
        public string evening { get; set; } = "0";
        public string night { get; set; } = "0";

        public string usercode { get; set; } = string.Empty;
        public bool isdeleted { get; set; } = false;
        public DateTime entereddate { get; set; } = DateTime.UtcNow;
        public DateTime ibsdate { get; set; } = DateTime.UtcNow.Date;
        public string tenant_code { get; set; } = string.Empty;
    }

    [Table("op_master_frequency")]
    public class OpMasterFrequencyModel
    {
        [ExplicitKey] public Guid frequency_id { get; set; } = Guid.NewGuid();
        public string frequency_name { get; set; } = string.Empty;
        public string? description { get; set; }

        public string usercode { get; set; } = string.Empty;
        public bool isdeleted { get; set; } = false;
        public DateTime entereddate { get; set; } = DateTime.UtcNow;
        public DateTime ibsdate { get; set; } = DateTime.UtcNow.Date;
        public string tenant_code { get; set; } = string.Empty;
    }

    [Table("op_master_time")]
    public class OpMasterTimeModel
    {
        [ExplicitKey] public Guid time_id { get; set; } = Guid.NewGuid();
        public string time_name { get; set; } = string.Empty;
        public string? description { get; set; }

        public string usercode { get; set; } = string.Empty;
        public bool isdeleted { get; set; } = false;
        public DateTime entereddate { get; set; } = DateTime.UtcNow;
        public DateTime ibsdate { get; set; } = DateTime.UtcNow.Date;
        public string tenant_code { get; set; } = string.Empty;
    }

    [Table("op_master_dosage")]
    public class OpMasterDosageModel
    {
        [ExplicitKey] public Guid dosage_id { get; set; } = Guid.NewGuid();
        public string dosage_name { get; set; } = string.Empty;
        public string? description { get; set; }

        public string usercode { get; set; } = string.Empty;
        public bool isdeleted { get; set; } = false;
        public DateTime entereddate { get; set; } = DateTime.UtcNow;
        public DateTime ibsdate { get; set; } = DateTime.UtcNow.Date;
        public string tenant_code { get; set; } = string.Empty;
    }

    // ─────────────────────────────────────────────────────────────
    // REQUESTS
    // ─────────────────────────────────────────────────────────────

    /// <summary>Save M-A-E-N. mane_id null = new, value = update.</summary>
    public class SaveManeRequest
    {
        public string? mane_id { get; set; }
        public string pattern_text { get; set; } = string.Empty;   // e.g. "1-0-1-0"
        public string usercode { get; set; } = string.Empty;
    }

    /// <summary>Save Frequency. frequency_id null = new, value = update.</summary>
    public class SaveFrequencyRequest
    {
        public string? frequency_id { get; set; }
        public string? id { get; set; }
        public string frequency_name { get; set; } = string.Empty;
        public string? name { get; set; }
        public string? description { get; set; }
        public string usercode { get; set; } = string.Empty;
    }

    /// <summary>Save Time. time_id null = new, value = update.</summary>
    public class SaveTimeRequest
    {
        public string? time_id { get; set; }
        public string? id { get; set; }
        public string time_name { get; set; } = string.Empty;
        public string? name { get; set; }
        public string? description { get; set; }
        public string usercode { get; set; } = string.Empty;
    }

    /// <summary>Save Dosage. dosage_id null = new, value = update.</summary>
    public class SaveDosageRequest
    {
        public string? dosage_id { get; set; }
        public string? id { get; set; }
        public string dosage_name { get; set; } = string.Empty;
        public string? name { get; set; }
        public string? description { get; set; }
        public string usercode { get; set; } = string.Empty;
    }

    public class DeleteMasterRequest
    {
        public string id { get; set; } = string.Empty;
        public string usercode { get; set; } = string.Empty;
    }

    // ─────────────────────────────────────────────────────────────
    // VIEW MODELS
    // ─────────────────────────────────────────────────────────────
    public class ManeViewModel
    {
        public string? mane_id { get; set; }
        public string? pattern_text { get; set; }
        public string? morning { get; set; }
        public string? afternoon { get; set; }
        public string? evening { get; set; }
        public string? night { get; set; }
        public string? usercode { get; set; }
        public bool isdeleted { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public string? tenant_code { get; set; }
    }

    public class FrequencyViewModel
    {
        public string? frequency_id { get; set; }
        public string? frequency_name { get; set; }
        public string? description { get; set; }
        public string? usercode { get; set; }
        public bool isdeleted { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public string? tenant_code { get; set; }
    }

    public class TimeViewModel
    {
        public string? time_id { get; set; }
        public string? time_name { get; set; }
        public string? description { get; set; }
        public string? usercode { get; set; }
        public bool isdeleted { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public string? tenant_code { get; set; }
    }

    public class DosageViewModel
    {
        public string? dosage_id { get; set; }
        public string? dosage_name { get; set; }
        public string? description { get; set; }
        public string? usercode { get; set; }
        public bool isdeleted { get; set; }
        public DateTime entereddate { get; set; }
        public DateTime ibsdate { get; set; }
        public string? tenant_code { get; set; }
    }
}