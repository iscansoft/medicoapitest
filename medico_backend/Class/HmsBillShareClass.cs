using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using medico_backend.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace medico_backend.Class
{
    public class HmsBillShareClass
    {
        private static readonly TimeZoneInfo Tz = GetIndianTimeZone();

        private static TimeZoneInfo GetIndianTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
            catch { return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); }
        }

        private readonly IConfiguration _cfg;
        private readonly IHttpClientFactory _http;
        private readonly ILogger<HmsBillShareClass> _logger;
        private readonly HmsBillingClass _billing;

        public HmsBillShareClass(IConfiguration cfg, IHttpClientFactory http,
            ILogger<HmsBillShareClass> logger, HmsBillingClass billing)
        {
            _cfg = cfg; _http = http; _logger = logger; _billing = billing;
        }

        public async Task<(string status, SendHmsBillResponse? data)> SendBill(SendHmsBillRequest req, string tenantCode)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.requestguid))
                return ("requestguid is required.", null);

            var channel = (req.channel ?? "").Trim().ToUpperInvariant();
            if (channel != "WHATSAPP" && channel != "EMAIL" && channel != "BOTH")
                return ("channel must be WHATSAPP, EMAIL or BOTH.", null);

            var bill = await _billing.FetchBillRecordByGuid(req.requestguid, tenantCode);
            if (bill == null) return ("Bill not found.", null);

            var res = new SendHmsBillResponse();
            var errors = new List<string>();

            if (channel == "WHATSAPP" || channel == "BOTH")
            {
                var phone = NormalizePhone(req.mobileno ?? bill.mobileno);
                if (phone == null)
                    errors.Add("A valid mobile number is required for WhatsApp.");
                else
                {
                    var text = BuildText(bill, req.message);
                    res.whatsapp_link = $"https://wa.me/{phone}?text={Uri.EscapeDataString(text)}";

                    if (!string.IsNullOrWhiteSpace(_cfg["WhatsApp:PhoneNumberId"]) &&
                        !string.IsNullOrWhiteSpace(_cfg["WhatsApp:AccessToken"]))
                    {
                        try { res.whatsapp_sent = await SendWhatsApp(phone, text); }
                        catch (Exception ex) { _logger.LogError(ex, "WhatsApp send failed for {guid}", req.requestguid); }
                        if (!res.whatsapp_sent) errors.Add("WhatsApp API send failed; use the link to send manually.");
                    }
                }
            }

            if (channel == "EMAIL" || channel == "BOTH")
            {
                if (string.IsNullOrWhiteSpace(req.email) || !IsValidEmail(req.email))
                    errors.Add("A valid email address is required.");
                else
                {
                    try
                    {
                        await SendEmail(req.email!.Trim(), bill, req.message);
                        res.email_sent = true;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Email send failed for {guid}", req.requestguid);
                        errors.Add("Email could not be sent: " + ex.Message);
                    }
                }
            }

            if (!res.whatsapp_sent && !res.email_sent && res.whatsapp_link == null)
                return (string.Join(" ", errors), null);

            res.message = errors.Count == 0
                ? "Bill shared successfully."
                : string.Join(" ", errors);
            return ("SUCCESS", res);
        }

        // ── helpers ───────────────────────────────────────────────────────────
        private static string? NormalizePhone(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var digits = new string(Array.FindAll(raw.ToCharArray(), char.IsDigit));
            if (digits.Length == 10) digits = "91" + digits;          // India default
            else if (digits.Length == 11 && digits.StartsWith("0")) digits = "91" + digits[1..];
            return digits.Length >= 11 && digits.Length <= 15 ? digits : null;
        }

        private static bool IsValidEmail(string e)
        {
            try { _ = new MailAddress(e.Trim()); return true; } catch { return false; }
        }

        private static string BuildText(HmsBillResponse b, string? note)
        {
            string F(double? v) => (v ?? 0).ToString("N2");
            var date = b.bill_date.HasValue
                ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.bill_date.Value, DateTimeKind.Utc), Tz)
                    .ToString("dd-MMM-yyyy hh:mm tt")
                : "";
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(note)) sb.AppendLine(note.Trim()).AppendLine();
            sb.AppendLine($"*Bill No:* {b.bill_no}");
            sb.AppendLine($"*Date:* {date}");
            sb.AppendLine($"*Patient:* {b.patient_name}");
            sb.AppendLine();
            foreach (var i in b.items)
                sb.AppendLine($"• {i.item_name} x{i.qty ?? 1} – ₹{F(i.final_amount ?? i.amount)}");
            sb.AppendLine();
            sb.AppendLine($"Gross: ₹{F(b.gross_amount)}");
            if ((b.discount_amount ?? 0) > 0) sb.AppendLine($"Discount: ₹{F(b.discount_amount)}");
            sb.AppendLine($"*Net: ₹{F(b.net_amount)}*");
            sb.AppendLine($"Paid: ₹{F(b.paid_amount)}");
            if ((b.balance_amount ?? 0) > 0.01) sb.AppendLine($"Balance: ₹{F(b.balance_amount)}");
            sb.AppendLine().AppendLine("Thank you.");
            return sb.ToString();
        }

        private async Task<bool> SendWhatsApp(string phone, string text)
        {
            var ver = _cfg["WhatsApp:ApiVersion"] ?? "v20.0";
            var url = $"https://graph.facebook.com/{ver}/{_cfg["WhatsApp:PhoneNumberId"]}/messages";

            using var msg = new HttpRequestMessage(HttpMethod.Post, url);
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg["WhatsApp:AccessToken"]);
            msg.Content = new StringContent(JsonSerializer.Serialize(new
            {
                messaging_product = "whatsapp",
                to = phone,
                type = "text",
                text = new { body = text }
            }), Encoding.UTF8, "application/json");

            var r = await _http.CreateClient().SendAsync(msg);
            if (!r.IsSuccessStatusCode)
            {
                _logger.LogWarning("WhatsApp API {code}: {body}", (int)r.StatusCode, await r.Content.ReadAsStringAsync());
                return false;
            }
            return true;
        }

        private async Task SendEmail(string to, HmsBillResponse b, string? note)
        {
            var host = _cfg["Email:Host"] ?? _cfg["SmtpSettings:Host"];
            var from = _cfg["Email:From"] ?? _cfg["Email:FromEmail"] ?? _cfg["SmtpSettings:FromEmail"];
            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
                throw new InvalidOperationException("Email is not configured on the server.");

            var user = _cfg["Email:User"] ?? _cfg["Email:Username"] ?? _cfg["SmtpSettings:Username"];
            var pass = _cfg["Email:Password"] ?? _cfg["SmtpSettings:Password"];
            var fromName = _cfg["Email:FromName"] ?? _cfg["SmtpSettings:FromName"] ?? "Billing";

            int port = int.TryParse(_cfg["Email:Port"] ?? _cfg["SmtpSettings:Port"], out var p) ? p : 587;
            bool ssl = !bool.TryParse(_cfg["Email:EnableSsl"] ?? _cfg["SmtpSettings:EnableSsl"], out var s) || s;

            var body = BuildText(b, note).Replace("*", "");
            using var mail = new MailMessage
            {
                From = new MailAddress(from, fromName),
                Subject = $"Bill {b.bill_no}",
                Body = "<pre style=\"font-family:Arial,sans-serif;font-size:14px\">"
                       + WebUtility.HtmlEncode(body) + "</pre>",
                IsBodyHtml = true
            };
            mail.To.Add(to);

            using var smtp = new SmtpClient(host, port)
            {
                EnableSsl = ssl,
                Credentials = new NetworkCredential(user, pass)
            };
            await smtp.SendMailAsync(mail);
        }
    }
}
