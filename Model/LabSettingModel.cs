using Dapper.Contrib.Extensions;
using System.ComponentModel.DataAnnotations.Schema;

public class LabSettingModel
{
    [Dapper.Contrib.Extensions.Table("lab_settings")]
    public class lab_settings
    {

        [ExplicitKey]
        public Guid lsid { get; set; }

        public bool? ls_common_normal_values { get; set; }
        public bool? ls_select_normal_values { get; set; }
        public bool? ls_hide_signature { get; set; }
        public bool? ls_signature_on_end { get; set; }
        public bool? ls_signature_on_each_page { get; set; }

        public string? lab_report_name { get; set; }
        public string? report_header { get; set; }
        public string? report_footer { get; set; }
        public string? cheque_name { get; set; }

        public bool? timing_normal { get; set; }
        public bool? timing_manual { get; set; }

        public bool? bill_white_sheet { get; set; }
        public bool? bill_letter_pad { get; set; }
        public bool? bill_portrait { get; set; }
        public bool? bill_landscape { get; set; }
        public string? bill_paper_size { get; set; } = "A5";
        public string? bill_orientation { get; set; } = "portrait";

        // Bill Category Lab Settings
        public bool? gender_fullform { get; set; } = true;
        public bool? net_amount { get; set; } = true;
        public bool? paid_amount { get; set; } = true;
        public bool? discount_amount { get; set; } = true;
        public bool? balance_amount { get; set; } = true;

        // Routine Report Authorization Signees Config
        public bool? auth1_show { get; set; } = true;
        public string? auth1_name { get; set; }
        public string? auth1_designation { get; set; }
        public string? auth1_signature_path { get; set; }

        public bool? auth2_show { get; set; } = true;
        public string? auth2_name { get; set; }
        public string? auth2_designation { get; set; }
        public string? auth2_signature_path { get; set; }

        public bool? auth3_show { get; set; } = true;
        public string? auth3_name { get; set; }
        public string? auth3_designation { get; set; }
        public string? auth3_signature_path { get; set; }

        // Sales Register / Report Signees Config (Prepared By & Inspected By)
        public string? preparedby_name { get; set; }
        public string? preparedby_description { get; set; }
        public string? preparedby_signature { get; set; }
        public string? inspectedby_name { get; set; }

        // Culture Report Authorization Signees Config
        public bool? culture_auth1_show { get; set; } = true;
        public string? culture_auth1_name { get; set; }
        public string? culture_auth1_designation { get; set; }
        public string? culture_auth1_signature_path { get; set; }

        public bool? culture_auth2_show { get; set; } = true;
        public string? culture_auth2_name { get; set; }
        public string? culture_auth2_designation { get; set; }
        public string? culture_auth2_signature_path { get; set; }

        public bool? culture_auth3_show { get; set; } = true;
        public string? culture_auth3_name { get; set; }
        public string? culture_auth3_designation { get; set; }
        public string? culture_auth3_signature_path { get; set; }

        // Header & Footer Image Display Toggles per Report Type
        public bool? show_bill_header_footer_image { get; set; } = true;
        public bool? show_ip_bill_header_footer_image { get; set; } = true;
        public bool? show_op_bill_header_footer_image { get; set; } = true;
        public bool? show_report_header_footer_image { get; set; } = true;
        public bool? show_culture_header_footer_image { get; set; } = true;
        public bool? show_receipt_header_footer_image { get; set; } = true;
        public bool? show_dischargesummary_header_footer_image { get; set; } = true;
        public bool? show_casesheet_header_footer_image { get; set; } = true;
        public bool? show_op_casesheet_header_footer_image { get; set; } = true;
        public bool? show_ip_casesheet_header_footer_image { get; set; } = true;
        public bool? show_pharmacy_header_footer_image { get; set; } = true;

        // IP Consolidated Bill Format Option: "SUMMARY", "DETAILED", "BOTH" (Default: "BOTH")
        public string? ip_consolidated_bill_format { get; set; } = "BOTH";

        // Signature Mode Selection (True = Fixed LabSettings Signatures, False = Dynamic Test Result Saved & Authorized Users)
        public bool? use_labsetting_signatures { get; set; } = true;
        public bool? use_labsetting_culture_signatures { get; set; } = true;

        // QR Code Display Toggle for Routine Report
        public bool? report_qr { get; set; } = true;

        public double? bill_top { get; set; }
        public double? bill_bottom { get; set; }

        // iScan Routine Report Margin Settings (default 0)
        public double? iscan_margin_top { get; set; } = 0;
        public double? iscan_margin_bottom { get; set; } = 0;
        public double? iscan_margin_left { get; set; } = 0;
        public double? iscan_margin_right { get; set; } = 0;

        // Culture Report Margin Settings (default 0)
        public double? culture_margin_top { get; set; } = 0;
        public double? culture_margin_bottom { get; set; } = 0;
        public double? culture_margin_left { get; set; } = 0;
        public double? culture_margin_right { get; set; } = 0;

        public bool? print_work_order { get; set; }
        public bool? print_online_code_in_bill { get; set; }
        public bool? cust_name_upper { get; set; }
        public bool? direct_result { get; set; }
        public bool? ignore_bill_print { get; set; }

        public bool? sig_name_type { get; set; }
        public bool? jp_normal_alert { get; set; }
        public bool? maintain_patient { get; set; }

        public bool? scan2003 { get; set; }
        public bool? scan200710 { get; set; }

        public bool? multi_branch { get; set; }
        public bool? authorize_results { get; set; }

        public string? backup_path { get; set; }
        public bool? post_cash_advice { get; set; }

        public int? home_collection_tcode { get; set; }

        public bool? ls_bill_user_defined { get; set; }
        public bool? ls_slip_user_defined { get; set; }

        public bool? ls_culture_normal { get; set; }
        public bool? ls_culture_isolated { get; set; }

        public bool? print_branch_name_in_bill { get; set; }
        public bool? focus_address { get; set; }
        public bool? show_hospital_id { get; set; }
        public bool? focus_2nd_refby { get; set; }

        public bool? pathology_no { get; set; }
        public bool? display_user_name { get; set; }

        public bool? same_day { get; set; }
        public bool? next_day { get; set; }

        public DateTime? reporting_time { get; set; }

        public double? regular_discount { get; set; }

        public bool? ls_collectedby { get; set; }
        public bool? print_bill_to_printer { get; set; }
        public bool? print_barcode { get; set; }

        public bool? ls_send_lab_sms { get; set; }
        public bool? ls_send_scan_sms { get; set; }
        public bool? ls_cancelled_bills { get; set; }
        public bool? ls_confirm_counter { get; set; }

        public bool? ls_maintain_year { get; set; }
        public bool? ls_show_all_test { get; set; }

        public bool? collect_due_on_same_branch { get; set; }
        public bool? show_preview_after_entry { get; set; }

        public bool? authorize_results2 { get; set; }
        public bool? ls_culture_simple { get; set; }
        public bool? disc_without_home { get; set; }
        public bool? group_as_dep { get; set; }

        public bool? print_date { get; set; }
        public bool? separate_billing { get; set; }

        public bool? test_machine_add { get; set; }
        public bool? test_search_with_first { get; set; }
        public bool? view_scan_form { get; set; }
        public bool? fixed_type_on_f3 { get; set; }

        public bool? ls_variable_authorize { get; set; }
        public bool? ls_mobile_no { get; set; }

        public bool? easy_billing { get; set; }
        public bool? show_pending_finished { get; set; }

        public bool? sample_collection { get; set; }
        public bool? branch_wise_sample_collection { get; set; }
        public bool? dept_wise_sample_collection { get; set; }
        public bool? print_barcode_directly { get; set; }

        public string? logo_path { get; set; }
        public string? report_bill_common_address { get; set; }
        public string? report_bill_branch_address { get; set; }

        // ✅ Branch Header Details
        public string? company { get; set; }
        public string? company_name { get => company ?? lab_report_name; set => company = value; }
        public string? address { get; set; }
        public string? landline_no { get; set; }
        public string? mobile_no { get; set; }
        public string? email { get; set; }
        public string? website { get; set; }

        // ✅ Header image file path (for report/bill header)
        public string? header_path { get; set; }
        public string? header_image_path { get => header_path; set => header_path = value; }

        // ✅ Footer image file path (for report/bill footer)
        public string? footer_path { get; set; }
        public string? footer_image_path { get => footer_path; set => footer_path = value; }

        // ✅ Segment-Wise Header & Footer Image file paths
        // 1. Hospital (IP/OP bills, casesheets, discharge summaries)
        public string? hospital_header_path { get; set; }
        public string? hospital_header_image_path { get => hospital_header_path ?? header_path; set => hospital_header_path = value; }
        public string? hospital_footer_path { get; set; }
        public string? hospital_footer_image_path { get => hospital_footer_path ?? footer_path; set => hospital_footer_path = value; }

        // 2. Lab (Routine reports, culture reports, lab bills)
        public string? lab_header_path { get; set; }
        public string? lab_header_image_path { get => lab_header_path ?? header_path; set => lab_header_path = value; }
        public string? lab_footer_path { get; set; }
        public string? lab_footer_image_path { get => lab_footer_path ?? footer_path; set => lab_footer_path = value; }

        // 3. Pharmacy (Pharmacy bills, sales invoices, dispensing receipts)
        public string? pharmacy_header_path { get; set; }
        public string? pharmacy_header_image_path { get => pharmacy_header_path ?? header_path; set => pharmacy_header_path = value; }
        public string? pharmacy_footer_path { get; set; }
        public string? pharmacy_footer_image_path { get => pharmacy_footer_path ?? footer_path; set => pharmacy_footer_path = value; }

        public string? tenant_code { get; set; }
        public bool deleted { get; set; }
        public int? bh_code { get; set; }
        public bool? counterset_setting { get; set; }
        public bool? ref_by { get; set; }

        // Critical Value Arrow Indication on Routine Report
        public bool? critical_value_indication { get; set; } = true;

        // Routine Report layout toggles
        public bool? show_name_age_single_row { get; set; } = false;
        public bool? result_row_align_top { get; set; } = true;
        public bool? show_bill_datetime_in_report { get; set; } = false;
        public bool? test_continue_dont_break { get; set; } = false;
        public bool? patient_details_boxing { get; set; } = false;

        // ✅ NEW — general HMS toggles, moved here instead of a separate settings table
        public bool? is_slot_required { get; set; } = true;   // false = walk-in registration without picking a slot
        public bool? op_age_wise_split { get; set; } = false; // true = doctor's OP charge is split by age slab
        public bool? show_all_customers { get; set; } = false;
        public bool? show_physical_bill { get; set; } = true;
        // Online registration requires payment up front
        public bool? payment_required_online_reg { get; set; } = false;
        // ✅ NEW — lets reception bundle dressing/service items onto one OP visit
        public bool? enable_combo_registration { get; set; } = false;
        // ✅ NEW — tells the frontend to jump straight to billing after a successful register
        public bool? auto_route_billing_after_register { get; set; } = false;
        // Shift timing: FIXED = system closes at shift_end_time (or midnight); VARIABLE = user closes
        public string? shift_timing_mode { get; set; } = "VARIABLE";
        public string? shift_end_time { get; set; }   // "HH:mm", used only when FIXED
                                                      // Quick register: show customer master DOB & address fields
        public bool? show_dob_address_in_quick_register { get; set; } = false;
        // Show patients of every status in the list (not just active/waiting ones)
        public bool? show_all_status_patients { get; set; } = false;
        // OP status ordering: put "Booking" first in the status order
        public bool? op_status_order_start_with_booking { get; set; } = false;

        // Inventory / Pharmacy Sales Bill Number Sequence Mode:
        // false / "OLD" = Follow legacy sequential year-based numbering (e.g. 20260001)
        // true / "NEW" / "AS PER NOW" = Follow branch, counter & warehouse wise configuration (inv_billno_master / inv_billno_sequence)
        public bool? use_inventory_billno_sequence { get; set; } = false;
        public string? inventory_bill_seq_mode { get; set; } = "OLD";

        // Pharmacy payment requirement setting
        public bool? is_pharmacy_payment_required { get; set; } = false;
        // Pharmacy purchase must be raised against a master (PO / indent) entry
        public bool? pharmacy_purchase_against_master { get; set; } = false;

        // Change patient/OP status automatically when a case sheet is saved
        public bool? status_change_on_casesheet_save { get; set; } = false;

        // Billing portal: true = Net Payable is required/shown, false = not required
        public bool? is_net_payable_required { get; set; } = true;

        // Doctor consumption: true = doctor consumption is required/enabled, false = not required
        public bool? is_doctor_consumption_required { get; set; } = false;

        // Test name filter options
        public bool? test_filter_by_shortname_required { get; set; } = false;
        public bool? test_filter_by_name_required { get; set; } = false;
    }
}
