using Amazon.Runtime;

using Amazon.S3.Model;

using Dapper;

using medico_backend.Model;

using Medico_Backend.Model;

using medico_backend.Services;

using Npgsql;

using SkiaSharp;

using System.Collections.Concurrent;

using System.Data;

using System.Text;

using System.Text.Json;

using System.Text.RegularExpressions;

using medico_backend.InventoryModel;



namespace medico_backend.Class

{

    public class ReportClass

    {

        private readonly IConfiguration _config;

        private readonly string _conn;

        private readonly IHttpClientFactory _httpClientFactory;

        private readonly HttpClient client;

        private readonly S3ImageService _s3Service;

        private static readonly int[] Code128BEncoding = new int[103]
        {
            212222, 222122, 222221, 121223, 121322, 131222, 122213, 122312, 132212, 221213,
            221312, 231212, 112232, 122132, 122231, 113222, 123122, 123221, 223211, 221132,
            221231, 213212, 223112, 312131, 311222, 321122, 321221, 312212, 322112, 322211,
            212123, 212321, 232121, 111323, 131123, 131321, 112313, 132113, 132311, 211313,
            231113, 231311, 112133, 112331, 132131, 113123, 113321, 133121, 313121, 211331,
            231131, 213113, 213311, 213131, 311123, 311321, 331121, 312113, 312311, 332111,
            314111, 221411, 431111, 111224, 111422, 121124, 121421, 141122, 141221, 112214,
            112412, 122114, 122411, 142112, 142211, 241211, 221114, 213114, 213411, 221141,
            413111, 141113, 141311, 311141, 411113, 411311, 113141, 114131, 311411, 341111,
            111143, 111341, 131141, 114113, 114311, 411131, 211412, 211214, 211232, 233111,
            200000, 211112, 211211
        };

        private static readonly int[] Code128Special = new int[2] { 211412, 2331112 };



        public ReportClass(IConfiguration config, IHttpClientFactory httpClientFactory, S3ImageService s3Service)

        {

            _config = config;

            _conn = _config.GetConnectionString("conn");

            _httpClientFactory = httpClientFactory;

            client = _httpClientFactory.CreateClient("ReportServer");

            _s3Service = s3Service;

        }



        public async Task<string?> StatementPDF(DateTime fromdate, DateTime todate, string tenant_code)

        {

            try

            {

                using (IDbConnection db = new NpgsqlConnection(_conn))

                {

                    string sql = @"

                        SELECT

                            lrm.requestsno                              AS sampleid,

                            DATE(lrm.requestdatetime)::timestamp        AS date,



                            COALESCE(cm.custcode, '')                   AS custcode,

                            lrm.name                                    AS patientname,

                            lrm.mobileno                                AS mobile,

                            COALESCE(dm.name, '')                       AS referral,



                            -- TOTALBILLEDAMOUNT: gross before discount = requestamount

                            COALESCE(lrm.requestamount, 0)              AS billedamount,



                            -- NETAMOUNT: already stored as net in DB = totalamount

                            COALESCE(lrm.totalamount, 0)::text          AS netamount,



                            -- PAIDAMOUNT: actual cash received

                            COALESCE(lrm.paidamount, 0)::text           AS paidamount,



                            -- BALANCEAMOUNT: net - paid - refund - dueconcession

                            COALESCE(

                                lrm.totalamount

                                - COALESCE(lrm.paidamount, 0)

                                - 0

                                - 0,

                            0)::text                                    AS balanceamount,



                            -- DISCOUNTAMOUNT: all pre-billing reductions

                            COALESCE(

                                COALESCE(lrm.discountamount, 0)

                                + COALESCE(lrm.ourdiscount, 0)

                                + COALESCE(lrm.specialdiscount, 0),

                            0)::text                                    AS discountamount



                        FROM lab_request_master lrm



                        LEFT JOIN customerdb.customer_master cm

                            ON cm.custid = lrm.custid



                        LEFT JOIN doctor_master dm

                            ON dm.dcode = lrm.dcode



                        WHERE lrm.tenant_code = @tenant_code

                            AND COALESCE(lrm.deleted, false) = false

                            AND lrm.requestdatetime >= @fromUtc
                            AND lrm.requestdatetime < @toUtc

                        ORDER BY lrm.requestdatetime;

                    ";



                    var fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
                    var toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1));

                    var statementRows = (await db.QueryAsync<StatementsModel>(

                                sql,

                                new { fromUtc, toUtc, tenant_code }

                            )).ToList();

                    statementRows.ForEach(r => r.date = AppTimeZoneHelper.ToLocalTimeSafe(r.date));



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 2: Company info ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string sql1 = @"

                    SELECT legal_name, address_line1, contact_number, contact_email

                    FROM mastertenant.tenants

                    WHERE tenant_code = @tenant_code

                ";



                    var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                        sql1,

                        new { tenant_code }

                    );



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 3: Build payload ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    var payload = new StatementRequest

                    {

                        statements = statementRows,

                        fromdate = fromdate,

                        todate = todate,

                        CompanyName = companyInfo?.legal_name,

                        CompanyAddress = companyInfo?.address_line1,

                        CompanyContactNo = companyInfo?.contact_number,

                        CompanyEmail = companyInfo?.contact_email

                    };



                    var client = _httpClientFactory.CreateClient("ReportServer");



                    var json = JsonSerializer.Serialize(payload);

                    var content = new StringContent(json, Encoding.UTF8, "application/json");



                    var response = await client.PostAsync("/api/statement/getstatement", content);



                    if (!response.IsSuccessStatusCode)

                    {

                        var error = await response.Content.ReadAsStringAsync();

                        throw new Exception($"Report server error {response.StatusCode}: {error}");

                    }



                    // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Read as string ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â report server returns base64

                    return await response.Content.ReadAsStringAsync();

                }

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in SummaryClass.Summary: {ex.Message}");

                throw ex;

            }

        }



        public async Task<string?> DueStatementPDF(

            DateTime fromdate,

            DateTime todate,

            string tenant_code)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        lrm.requestsno AS sampleid,

        DATE(lrm.requestdatetime)::timestamp AS date,



        COALESCE(cm.custcode,'') AS custcode,

        lrm.name AS patientname,

        lrm.mobileno AS mobile,

        COALESCE(dm.name,'') AS referral,



        COALESCE(lrm.requestamount,0) AS billedamount,

        COALESCE(lrm.totalamount,0)::text AS netamount,

        COALESCE(lrm.paidamount,0)::text AS paidamount,



        COALESCE(

            lrm.totalamount

            - COALESCE(lrm.paidamount,0)

            - 0

            - 0,

        0)::text AS balanceamount,



        COALESCE(

            COALESCE(lrm.discountamount,0)

            + COALESCE(lrm.ourdiscount,0)

            + COALESCE(lrm.specialdiscount,0),

        0)::text AS discountamount



    FROM lab_request_master lrm



    LEFT JOIN customerdb.customer_master cm

        ON cm.custid = lrm.custid



    LEFT JOIN doctor_master dm

        ON dm.dcode = lrm.dcode



    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted,false) = false

      AND lrm.requestdatetime >= @fromUtc
                            AND lrm.requestdatetime < @toUtc

                        ORDER BY lrm.requestdatetime";



                var fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
                var toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1));

                var rows = (await db.QueryAsync<StatementsModel>(

                sql,

                new { fromUtc, toUtc, tenant_code }))

                .ToList();

                rows.ForEach(r => r.date = AppTimeZoneHelper.ToLocalTimeSafe(r.date));



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new StatementRequest

                {

                    statements = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email,

                    statementtype = "Due" // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Set the statement type to "Due"

                };



                var client = _httpClientFactory.CreateClient("ReportServer");



                var response = await client.PostAsync(

                    "/api/statement/GetStatement", // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Using the unified endpoint

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();



                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> DiscountStatementPDF(

            DateTime fromdate,

            DateTime todate,

            string tenant_code)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        lrm.requestsno AS sampleid,

        DATE(lrm.requestdatetime)::timestamp AS date,



        COALESCE(cm.custcode,'') AS custcode,

        lrm.name AS patientname,

        lrm.mobileno AS mobile,

        COALESCE(dm.name,'') AS referral,



        COALESCE(lrm.requestamount,0) AS billedamount,

        COALESCE(lrm.totalamount,0)::text AS netamount,

        COALESCE(lrm.paidamount,0)::text AS paidamount,



        COALESCE(

            lrm.totalamount

            - COALESCE(lrm.paidamount,0)

            - 0

            - 0,

        0)::text AS balanceamount,



        COALESCE(

            COALESCE(lrm.discountamount,0)

            + COALESCE(lrm.ourdiscount,0)

            + COALESCE(lrm.specialdiscount,0),

        0)::text AS discountamount



    FROM lab_request_master lrm



    LEFT JOIN customerdb.customer_master cm

        ON cm.custid = lrm.custid



    LEFT JOIN doctor_master dm

        ON dm.dcode = lrm.dcode



    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted,false) = false

      AND lrm.requestdatetime >= @fromUtc
                            AND lrm.requestdatetime < @toUtc

                        ORDER BY lrm.requestdatetime";



                var fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
                var toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1));

                var rows = (await db.QueryAsync<StatementsModel>(

                sql,

                new { fromUtc, toUtc, tenant_code }))

                .ToList();

                rows.ForEach(r => r.date = AppTimeZoneHelper.ToLocalTimeSafe(r.date));



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new StatementRequest

                {

                    statements = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email,

                    statementtype = "Discount" // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Set the statement type to "Discount"

                };



                var client = _httpClientFactory.CreateClient("ReportServer");



                var response = await client.PostAsync(

                    "/api/statement/GetStatement", // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Using the unified endpoint

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();



                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> ReferralStatementPDF(DateTime fromdate, DateTime todate, string tenant_code)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        lrm.requestdatetime                                     AS date,

        COALESCE(dm.name, 'SELF')                               AS referral,

        lrm.requestsno                                          AS patientid,

        lrm.name                                                AS patientname,

        lrm.mobileno                                            AS mobile,

        tm.name                                                 AS testname,

        COALESCE(lrd.testamount, 0)                             AS price,

        lrm.requestguid                                         AS requestguid,

        COALESCE(cm.custcode, '')                               AS custcode,

        COALESCE(lrm.discountamount, 0)

        + COALESCE(lrm.ourdiscount, 0)

        + COALESCE(lrm.specialdiscount, 0)                      AS discountamount,

        COALESCE(lrm.totalamount, 0)                            AS netamount,

        COALESCE(lrm.paidamount, 0)                             AS paidamount,

        (COALESCE(lrm.totalamount, 0) 

         - COALESCE(lrm.paidamount, 0) 

         - 0 

         - 0)                      AS balanceamount

    FROM lab_request_master lrm

    INNER JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid

    INNER JOIN test_master tm ON tm.tcode = lrd.tcode

    LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode

    LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid

    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted, false) = false

      AND lrm.requestdatetime >= @fromUtc
                            AND lrm.requestdatetime < @toUtc

                        ORDER BY referral, date, patientname";



                var fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
                var toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1));

                var rows = (await db.QueryAsync<ReferralStatementModel>(

                sql,

                new { fromUtc, toUtc, tenant_code }))

                .ToList();

                rows.ForEach(r => r.date = AppTimeZoneHelper.ToLocalTimeSafe(r.date));



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new ReferralStatementRequest

                {

                    statements = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email

                };



                var client = _httpClientFactory.CreateClient("ReportServer");



                var response = await client.PostAsync(

                    "/api/statement/GetReferralStatement",

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();



                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> GroupStatementPDF(DateTime fromdate, DateTime todate, string tenant_code)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        lrm.requestdatetime                                     AS date,

        COALESCE(gm.name, 'Unknown')                            AS groupname,

        lrm.requestsno                                          AS patientid,

        lrm.name                                                AS patientname,

        lrm.mobileno                                            AS mobile,

        COALESCE(dm.name, '')                                   AS referral,

        tm.name                                                 AS testname,

        COALESCE(lrd.testamount, 0)                             AS price,

        lrm.requestguid                                         AS requestguid,

        COALESCE(cm.custcode, '')                               AS custcode,

        COALESCE(lrm.discountamount, 0)

        + COALESCE(lrm.ourdiscount, 0)

        + COALESCE(lrm.specialdiscount, 0)                      AS discountamount,

        COALESCE(lrm.totalamount, 0)                            AS netamount,

        COALESCE(lrm.paidamount, 0)                             AS paidamount,

        (COALESCE(lrm.totalamount, 0) 

         - COALESCE(lrm.paidamount, 0) 

         - 0 

         - 0)                      AS balanceamount

    FROM lab_request_master lrm

    INNER JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid

    INNER JOIN test_master tm ON tm.tcode = lrd.tcode

    LEFT JOIN group_master gm ON gm.gcode = tm.gcode

    LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode

    LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid

    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted, false) = false

      AND lrm.requestdatetime >= @fromUtc
                            AND lrm.requestdatetime < @toUtc

                        ORDER BY groupname, date, patientname";



                var fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
                var toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1));

                var rows = (await db.QueryAsync<GroupStatementModel>(

                sql,

                new { fromUtc, toUtc, tenant_code }))

                .ToList();

                rows.ForEach(r => r.date = AppTimeZoneHelper.ToLocalTimeSafe(r.date));



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new GroupStatementRequest

                {

                    statements = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var response = await client.PostAsync(

                    "/api/statement/GetGroupStatement",

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> SummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string periodtype)

        {

            try

            {

                using (IDbConnection db = new NpgsqlConnection(_conn))

                {

                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 1: Select the grouping expression based on period type ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string groupExpression = "DATE(lrm.requestdatetime)";

                    if (string.Equals(periodtype, "month-wise", StringComparison.OrdinalIgnoreCase))

                    {

                        groupExpression = "DATE_TRUNC('month', lrm.requestdatetime)";

                    }

                    else if (string.Equals(periodtype, "year-wise", StringComparison.OrdinalIgnoreCase))

                    {

                        groupExpression = "DATE_TRUNC('year', lrm.requestdatetime)";

                    }



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 2: Summary rows grouped dynamically ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string sql = $@"

                SELECT

                    {groupExpression}::timestamp            AS date,



                    --BILLED: count of requests per period

                    COUNT(*)                                        AS billed,



                    --BILLEDAMOUNT: gross before discount = requestamount

                    COALESCE(SUM(lrm.requestamount), 0)             AS billedamount,



                    --DISCOUNT: all pre-billing reductions

                    COALESCE(SUM(

                        COALESCE(lrm.discountamount, 0)

                        + COALESCE(lrm.ourdiscount, 0)

                        + COALESCE(lrm.specialdiscount, 0)

                    ), 0)                                           AS discount,



                    --NETAMOUNT: totalamount already stores net after discount

                    COALESCE(SUM(lrm.totalamount), 0)               AS netamount,



                    --PAID: total cash received

                    COALESCE(SUM(lrm.paidamount), 0)                AS paid,



                    --BALANCE: net - paid - refund - dueconcession

                    COALESCE(SUM(

                        lrm.totalamount

                        - COALESCE(lrm.paidamount, 0)

                        - 0

                        - 0

                    ), 0)                                           AS balance



                FROM lab_request_master lrm

                WHERE lrm.tenant_code = @tenant_code

                  AND COALESCE(lrm.deleted, false) = false

                  AND lrm.requestdatetime >= @fromdate

                  AND lrm.requestdatetime < @todate + INTERVAL '1 day'

                GROUP BY {groupExpression}

                ORDER BY {groupExpression};

                                ";



                    var summaryRows = (await db.QueryAsync<SummaryModel>(

                        sql,

                        new { fromdate, todate, tenant_code }

                    )).ToList();



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 3: Company info ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string sql1 = @"

        SELECT legal_name, address_line1, contact_number, contact_email

        FROM mastertenant.tenants

        WHERE tenant_code = @tenant_code

    ";



                    var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                        sql1,

                        new { tenant_code }

                    );



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 4: Build payload ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    var payload = new SummaryRequest

                    {

                        summary = summaryRows,

                        fromdate = fromdate,

                        todate = todate,

                        CompanyName = companyInfo?.legal_name,

                        CompanyAddress = companyInfo?.address_line1,

                        CompanyContactNo = companyInfo?.contact_number,

                        CompanyEmail = companyInfo?.contact_email,

                        periodtype = periodtype

                    };



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 5: POST to report server ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    var client = _httpClientFactory.CreateClient("ReportServer");

                    var json = JsonSerializer.Serialize(payload);

                    var content = new StringContent(json, Encoding.UTF8, "application/json");



                    var response = await client.PostAsync("/api/summary/getsummary", content);



                    if (!response.IsSuccessStatusCode)

                    {

                        var error = await response.Content.ReadAsStringAsync();

                        throw new Exception($"Report server error {response.StatusCode}: {error}");

                    }



                    return await response.Content.ReadAsStringAsync();

                }

            }

            catch (Exception ex)

            {

                return "";

            }

        }



        public async Task<string?> DiscountSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string periodtype)

        {

            try

            {

                using (IDbConnection db = new NpgsqlConnection(_conn))

                {

                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 1: Select the grouping expression based on period type ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string groupExpression = "DATE(lrm.requestdatetime)";

                    if (string.Equals(periodtype, "month-wise", StringComparison.OrdinalIgnoreCase))

                    {

                        groupExpression = "DATE_TRUNC('month', lrm.requestdatetime)";

                    }

                    else if (string.Equals(periodtype, "year-wise", StringComparison.OrdinalIgnoreCase))

                    {

                        groupExpression = "DATE_TRUNC('year', lrm.requestdatetime)";

                    }



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 2: Summary rows grouped dynamically ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string sql = $@"

                SELECT

                    {groupExpression}::timestamp            AS date,



                    --BILLED: count of requests per period

                    COUNT(DISTINCT lrm.requestguid)                 AS billed,



                    --BILLEDAMOUNT: gross before discount = requestamount

                    COALESCE(SUM(lrm.requestamount), 0)             AS billedamount,



                    --DISCOUNT: all pre-billing reductions

                    COALESCE(SUM(

                        COALESCE(lrm.discountamount, 0)

                        + COALESCE(lrm.ourdiscount, 0)

                        + COALESCE(lrm.specialdiscount, 0)

                    ), 0)                                           AS discount,



                    --NETAMOUNT: totalamount already stores net after discount

                    COALESCE(SUM(lrm.totalamount), 0)               AS netamount,



                    --PAID: total cash received

                    COALESCE(SUM(lrm.paidamount), 0)                AS paid,



                    --BALANCE: net - paid - refund - dueconcession

                    COALESCE(SUM(

                        lrm.totalamount

                        - COALESCE(lrm.paidamount, 0)

                        - 0

                        - 0

                    ), 0)                                           AS balance



                FROM lab_request_master lrm

                WHERE lrm.tenant_code = @tenant_code

                  AND COALESCE(lrm.deleted, false) = false

                  AND lrm.requestdatetime >= @fromdate

                  AND lrm.requestdatetime < @todate + INTERVAL '1 day'

                  AND (

                      COALESCE(lrm.discountamount, 0)

                      + COALESCE(lrm.ourdiscount, 0)

                      + COALESCE(lrm.specialdiscount, 0)

                  ) > 0

                GROUP BY {groupExpression}

                ORDER BY {groupExpression};

                                ";



                    var summaryRows = (await db.QueryAsync<SummaryModel>(

                        sql,

                        new { fromdate, todate, tenant_code }

                    )).ToList();



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 3: Company info ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string sql1 = @"

        SELECT legal_name, address_line1, contact_number, contact_email

        FROM mastertenant.tenants

        WHERE tenant_code = @tenant_code

    ";



                    var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                        sql1,

                        new { tenant_code }

                    );



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 4: Build payload ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    var payload = new SummaryRequest

                    {

                        summary = summaryRows,

                        fromdate = fromdate,

                        todate = todate,

                        CompanyName = companyInfo?.legal_name,

                        CompanyAddress = companyInfo?.address_line1,

                        CompanyContactNo = companyInfo?.contact_number,

                        CompanyEmail = companyInfo?.contact_email,

                        periodtype = periodtype,

                        summarytype = "Discount Summary"

                    };



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 5: POST to report server ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    var client = _httpClientFactory.CreateClient("ReportServer");

                    var json = JsonSerializer.Serialize(payload);

                    var content = new StringContent(json, Encoding.UTF8, "application/json");



                    var response = await client.PostAsync("/api/summary/getsummary", content);



                    if (!response.IsSuccessStatusCode)

                    {

                        var error = await response.Content.ReadAsStringAsync();

                        throw new Exception($"Report server error {response.StatusCode}: {error}");

                    }



                    return await response.Content.ReadAsStringAsync();

                }

            }

            catch (Exception ex)

            {

                return "";

            }

        }



        public async Task<string?> DueSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string periodtype)

        {

            try

            {

                using (IDbConnection db = new NpgsqlConnection(_conn))

                {

                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 1: Select the grouping expression based on period type ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string groupExpression = "DATE(lrm.requestdatetime)";

                    if (string.Equals(periodtype, "month-wise", StringComparison.OrdinalIgnoreCase))

                    {

                        groupExpression = "DATE_TRUNC('month', lrm.requestdatetime)";

                    }

                    else if (string.Equals(periodtype, "year-wise", StringComparison.OrdinalIgnoreCase))

                    {

                        groupExpression = "DATE_TRUNC('year', lrm.requestdatetime)";

                    }



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 2: Summary rows grouped dynamically ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string sql = $@"

                SELECT

                    {groupExpression}::timestamp            AS date,



                    --BILLED: count of requests per period

                    COUNT(DISTINCT lrm.requestguid)                 AS billed,



                    --BILLEDAMOUNT: gross before discount = requestamount

                    COALESCE(SUM(lrm.requestamount), 0)             AS billedamount,



                    --DISCOUNT: all pre-billing reductions

                    COALESCE(SUM(

                        COALESCE(lrm.discountamount, 0)

                        + COALESCE(lrm.ourdiscount, 0)

                        + COALESCE(lrm.specialdiscount, 0)

                    ), 0)                                           AS discount,



                    --NETAMOUNT: totalamount already stores net after discount

                    COALESCE(SUM(lrm.totalamount), 0)               AS netamount,



                    --PAID: total cash received

                    COALESCE(SUM(lrm.paidamount), 0)                AS paid,



                    --BALANCE: net - paid - refund - dueconcession

                    COALESCE(SUM(

                        lrm.totalamount

                        - COALESCE(lrm.paidamount, 0)

                        - 0

                        - 0

                    ), 0)                                           AS balance



                FROM lab_request_master lrm

                WHERE lrm.tenant_code = @tenant_code

                  AND COALESCE(lrm.deleted, false) = false

                  AND lrm.requestdatetime >= @fromdate

                  AND lrm.requestdatetime < @todate + INTERVAL '1 day'

                  AND (

                      lrm.totalamount

                      - COALESCE(lrm.paidamount, 0)

                      - 0

                      - 0

                  ) > 0

                GROUP BY {groupExpression}

                ORDER BY {groupExpression};

                                ";



                    var summaryRows = (await db.QueryAsync<SummaryModel>(

                        sql,

                        new { fromdate, todate, tenant_code }

                    )).ToList();



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 3: Company info ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string sql1 = @"

        SELECT legal_name, address_line1, contact_number, contact_email

        FROM mastertenant.tenants

        WHERE tenant_code = @tenant_code

    ";



                    var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                        sql1,

                        new { tenant_code }

                    );



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 4: Build payload ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    var payload = new SummaryRequest

                    {

                        summary = summaryRows,

                        fromdate = fromdate,

                        todate = todate,

                        CompanyName = companyInfo?.legal_name,

                        CompanyAddress = companyInfo?.address_line1,

                        CompanyContactNo = companyInfo?.contact_number,

                        CompanyEmail = companyInfo?.contact_email,

                        periodtype = periodtype,

                        summarytype = "Due Summary"

                    };



                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 5: POST to report server ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    var client = _httpClientFactory.CreateClient("ReportServer");

                    var json = JsonSerializer.Serialize(payload);

                    var content = new StringContent(json, Encoding.UTF8, "application/json");



                    var response = await client.PostAsync("/api/summary/getsummary", content);



                    if (!response.IsSuccessStatusCode)

                    {

                        var error = await response.Content.ReadAsStringAsync();

                        throw new Exception($"Report server error {response.StatusCode}: {error}");

                    }



                    return await response.Content.ReadAsStringAsync();

                }

            }

            catch (Exception ex)

            {

                return "";

            }

        }



        public async Task<string?> GroupSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string periodtype)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        COALESCE(gm.name, 'Unknown')                            AS groupname,

        COUNT(*)                                                AS billed,

        COALESCE(SUM(lrd.testamount), 0)                        AS billedamount,

        COALESCE(SUM(COALESCE(lrd.discount, 0)), 0)             AS discountamount,

        COALESCE(SUM(COALESCE(lrd.testamount - lrd.discount, 0)), 0)          AS netamount,

        COALESCE(SUM(

            CASE WHEN COALESCE(lrm.totalamount, 0) > 0 

                 THEN COALESCE(lrm.paidamount, 0) * (COALESCE(lrd.testamount - lrd.discount, 0) / lrm.totalamount)

                 ELSE 0 END

        ), 0)                                                   AS paidamount,

        COALESCE(SUM(

            CASE WHEN COALESCE(lrm.totalamount, 0) > 0 

                 THEN COALESCE(

                        lrm.totalamount 

                        - COALESCE(lrm.paidamount, 0) 

                        - 0 

                        - 0

                      ) * (COALESCE(lrd.testamount-lrd.discount, 0) / lrm.totalamount)

                 ELSE 0 END

        ), 0)                                                   AS balanceamount

    FROM lab_request_master lrm

    INNER JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid

    INNER JOIN test_master tm ON tm.tcode = lrd.tcode

    INNER JOIN group_master gm ON gm.gcode = tm.gcode

    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted, false) = false

      AND lrm.requestdatetime >= @fromdate

      AND lrm.requestdatetime < @todate + INTERVAL '1 day'

    GROUP BY COALESCE(gm.name, 'Unknown')

    ORDER BY groupname";



                var rows = (await db.QueryAsync<GroupSummaryModel>(

                    sql,

                    new { fromdate, todate, tenant_code }))

                    .ToList();



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new GroupSummaryRequest

                {

                    summary = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email,

                    periodtype = periodtype

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var response = await client.PostAsync(

                    "/api/summary/GetGroupSummary",

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> TestStatementPDF(DateTime fromdate, DateTime todate, string tenant_code)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        lrm.requestdatetime                                     AS date,

        COALESCE(tm.name, 'Unknown')                            AS testname,

        lrm.requestsno                                          AS patientid,

        lrm.name                                                AS patientname,

        lrm.mobileno                                            AS mobile,

        COALESCE(dm.name, '')                                   AS referral,

        COALESCE(lrd.testamount, 0)                             AS price,

        lrm.requestguid                                         AS requestguid,

        COALESCE(cm.custcode, '')                               AS custcode,

        COALESCE(lrm.discountamount, 0)

        + COALESCE(lrm.ourdiscount, 0)

        + COALESCE(lrm.specialdiscount, 0)                      AS discountamount,

        COALESCE(lrm.totalamount, 0)                            AS netamount,

        COALESCE(lrm.paidamount, 0)                             AS paidamount,

        (COALESCE(lrm.totalamount, 0) 

         - COALESCE(lrm.paidamount, 0) 

         - 0 

         - 0)                      AS balanceamount

    FROM lab_request_master lrm

    INNER JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid

    INNER JOIN test_master tm ON tm.tcode = lrd.tcode

    LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode

    LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid

    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted, false) = false

      AND lrm.requestdatetime >= @fromdate

      AND lrm.requestdatetime < @todate + INTERVAL '1 day'

    ORDER BY testname, date, patientname";



                var rows = (await db.QueryAsync<TestStatementModel>(

                    sql,

                    new { fromdate, todate, tenant_code }))

                    .ToList();



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new TestStatementRequest

                {

                    statements = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var response = await client.PostAsync(

                    "/api/statement/GetTestStatement",

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> TestSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string periodtype)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        COALESCE(tm.name, 'Unknown')                            AS testname,

        COUNT(*)                                                AS billed,

        COALESCE(SUM(lrd.testamount), 0)                        AS billedamount,

        COALESCE(SUM(COALESCE(lrd.discount, 0)), 0)             AS discountamount,

        COALESCE(SUM(COALESCE(lrd.testamount-lrd.discount, 0)), 0)          AS netamount,

        COALESCE(SUM(

            CASE WHEN COALESCE(lrm.totalamount, 0) > 0 

                 THEN COALESCE(lrm.paidamount, 0) * (COALESCE(lrd.testamount-lrd.discount, 0) / lrm.totalamount)

                 ELSE 0 END

        ), 0)                                                   AS paidamount,

        COALESCE(SUM(

            CASE WHEN COALESCE(lrm.totalamount, 0) > 0 

                 THEN COALESCE(

                        lrm.totalamount 

                        - COALESCE(lrm.paidamount, 0) 

                        - 0 

                        - 0

                      ) * (COALESCE(lrd.testamount-lrd.discount, 0) / lrm.totalamount)

                 ELSE 0 END

        ), 0)                                                   AS balanceamount

    FROM lab_request_master lrm

    INNER JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid

    INNER JOIN test_master tm ON tm.tcode = lrd.tcode

    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted, false) = false

      AND lrm.requestdatetime >= @fromdate

      AND lrm.requestdatetime < @todate + INTERVAL '1 day'

    GROUP BY COALESCE(tm.name, 'Unknown')

    ORDER BY testname";



                var rows = (await db.QueryAsync<TestSummaryModel>(

                    sql,

                    new { fromdate, todate, tenant_code }))

                    .ToList();



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new TestSummaryRequest

                {

                    summary = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email,

                    periodtype = periodtype

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var response = await client.PostAsync(

                    "/api/summary/GetTestSummary",

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> ReferralSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string periodtype)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

    SELECT

        COALESCE(dm.name, '')                       AS referral,

        COUNT(*)                                    AS billed,

        COALESCE(SUM(lrm.requestamount), 0)         AS billedamount,

        COALESCE(SUM(

            COALESCE(lrm.discountamount, 0)

            + COALESCE(lrm.ourdiscount, 0)

            + COALESCE(lrm.specialdiscount, 0)

        ), 0)                                       AS discountamount,

        COALESCE(SUM(lrm.totalamount), 0)           AS netamount,

        COALESCE(SUM(lrm.paidamount), 0)            AS paidamount,

        COALESCE(SUM(

            lrm.totalamount

            - COALESCE(lrm.paidamount, 0)

            - 0

            - 0

        ), 0)                                       AS balanceamount

    FROM lab_request_master lrm

    LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode

    WHERE lrm.tenant_code = @tenant_code

      AND COALESCE(lrm.deleted, false) = false

      AND lrm.requestdatetime >= @fromdate

      AND lrm.requestdatetime < @todate + INTERVAL '1 day'

    GROUP BY COALESCE(dm.name, '')

    ORDER BY referral";



                var rows = (await db.QueryAsync<ReferralSummaryModel>(

                    sql,

                    new { fromdate, todate, tenant_code }))

                    .ToList();



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name,address_line1,contact_number,contact_email

      FROM mastertenant.tenants

      WHERE tenant_code=@tenant_code",

                    new { tenant_code });



                var payload = new ReferralSummaryRequest

                {

                    summary = rows,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email,

                    periodtype = periodtype

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var response = await client.PostAsync(

                    "/api/summary/GetReferralSummary",

                    new StringContent(

                        JsonSerializer.Serialize(payload),

                        Encoding.UTF8,

                        "application/json"));



                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsStringAsync();

            }

            catch

            {

                throw;

            }

        }



        public async Task<string?> ReferralReceiptPDF(Guid receiptguid, string tenant_code, bool? isletterhead = false)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"

                    SELECT

                        rm.receiptsnoprint                                                          AS ReceiptNo,

                        rm.receiptdate                                                              AS ReceiptDate,



                        COALESCE(req.dcode, 0)                                                      AS dcode,

                        COALESCE(NULLIF(req.doctorfullname,''), NULLIF(req.docname,''), 'SELF')     AS ReferralName,

                        req.mobileno                                                                AS MobileNo,

                        req.address                                                                 AS Address,



                        bm.name                                                                     AS BranchName,



                        t.legal_name                                                                AS CompanyName,

                        CONCAT_WS(', ',

                            NULLIF(t.address_line1, ''),

                            NULLIF(t.address_line2, ''),

                            NULLIF(t.city,          ''),

                            NULLIF(t.state,         ''),

                            NULLIF(t.pincode,       '')

                        )                                                                           AS CompanyAddress,

                        t.contact_number                                                            AS CompanyContactNo,

                        t.contact_email                                                             AS CompanyEmail,



                        COUNT(rd.receiptdetailsid)                                                AS Totalbills,



                        CAST(CASE WHEN amt.HasRows THEN COALESCE(amt.TotalBillAmount, 0) ELSE COALESCE(rm.amounttotal, 0) END AS DECIMAL(18,2)) AS TotalAmount,

                        CAST(COALESCE(rm.amountpaid, 0) AS DECIMAL(18,2)) AS PaidAmount,

                        CAST(CASE WHEN amt.HasRows THEN COALESCE(amt.BalanceAmount, 0) ELSE COALESCE(rm.amounttotal - rm.amountpaid, 0) END AS DECIMAL(18,2)) AS BalanceAmount,



                        pm.name                                                                     AS PaymentMode,



                        COALESCE(amt.PendingBillsBeforeCount, 0)                                    AS TotalBillsCount,

                        COALESCE(amt.PaidBillsInReceiptCount, 0)                                    AS PaidBillsCount,

                        COALESCE(amt.PendingBillsBeforeCount - amt.PaidBillsInReceiptCount, 0)      AS PendingBillsCount



                    FROM receipt_master rm



                    LEFT JOIN receipt_details rd

                           ON rd.receiptguid = rm.receiptguid

                          AND rd.tenant_code = rm.tenant_code

                          AND (rd.deleted = false OR rd.deleted IS NULL)



                    LEFT JOIN paymode_master pm

                           ON pm.pmcode = CAST(rm.pmcode AS INT)



                    LEFT JOIN mastertenant.branch_master bm

                           ON bm.bh_code = rm.enteredbhcode



                    LEFT JOIN mastertenant.tenants t

                           ON t.tenant_code = rm.tenant_code



                    LEFT JOIN LATERAL (



                        -- PATH 1: receipt_details.requestguid ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ lab_request_master ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ doctor_master

                        SELECT

                            dm.dcode,

                            dm.mobile       AS mobileno,

                            dm.address,

                            dm.doctorfullname,

                            dm.name         AS docname,

                            1               AS _priority,

                            (dm.dcode IS NOT NULL AND dm.dcode <> 0)::int AS _hasdoc

                        FROM   receipt_details    rd2

                        JOIN   lab_request_master lrm

                               ON  lrm.requestguid = rd2.requestguid

                               AND lrm.tenant_code  = rd2.tenant_code

                        -- ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Removed dm.tenant_code filter ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â avoids silent mismatch

                        LEFT JOIN doctor_master   dm ON dm.dcode = CAST(lrm.dcode AS INT)

                        WHERE  rd2.receiptguid = rm.receiptguid

                          AND  rd2.tenant_code = rm.tenant_code

                          AND  (rd2.deleted = false OR rd2.deleted IS NULL)

                          AND  rd2.requestguid IS NOT NULL



                        UNION ALL



                        -- PATH 2 (fallback): receipt_master.cnttid ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ lab_request_master ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ doctor_master

                        SELECT

                            dm.dcode,

                            dm.mobile       AS mobileno,

                            dm.address,

                            dm.doctorfullname,

                            dm.name         AS docname,

                            2               AS _priority,

                            (dm.dcode IS NOT NULL AND dm.dcode <> 0)::int AS _hasdoc

                        FROM   lab_request_master lrm

                        LEFT JOIN doctor_master   dm ON dm.dcode = CAST(lrm.dcode AS INT)

                        WHERE  lrm.cnttid      = rm.cnttid

                          AND  lrm.tenant_code = rm.tenant_code

                          AND  rm.cnttid IS NOT NULL

                          AND  (lrm.deleted = false OR lrm.deleted IS NULL)



                        UNION ALL



                        -- PATH 3 (last resort): receipt_master.cntcode ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ most recent lab_request_master

                        SELECT

                            dm.dcode,

                            dm.mobile       AS mobileno,

                            dm.address,

                            dm.doctorfullname,

                            dm.name         AS docname,

                            3               AS _priority,

                            (dm.dcode IS NOT NULL AND dm.dcode <> 0)::int AS _hasdoc

                        FROM   lab_request_master lrm

                        LEFT JOIN doctor_master   dm ON dm.dcode = CAST(lrm.dcode AS INT)

                        WHERE  CAST(lrm.cntcode AS INT) = rm.cntcode

                          AND  lrm.tenant_code          = rm.tenant_code

                          AND  rm.cntcode IS NOT NULL

                          AND  (lrm.deleted = false OR lrm.deleted IS NULL)



                        -- ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Prefer rows that actually have a doctor, then by path priority

                        ORDER BY _hasdoc DESC, _priority ASC

                        LIMIT 1



                    ) req ON true



                    LEFT JOIN LATERAL (

                        SELECT

                            COUNT(lrm.requestguid) > 0 AS HasRows,

                            

                            -- Total Amount: sum of outstanding before this receipt

                            COALESCE(SUM(

                                COALESCE(lrm.totalamount, 0) 

                                - COALESCE(trans.paid_before, 0)

                                - COALESCE(trans.concession_before, 0)

                                + COALESCE(trans.refund_before, 0)

                            ), 0) AS TotalBillAmount,

                            

                            -- Balance Amount: sum of outstanding after this receipt

                            COALESCE(SUM(

                                COALESCE(lrm.totalamount, 0)

                                - (COALESCE(trans.paid_before, 0) + COALESCE(trans.paid_current, 0))

                                - (COALESCE(trans.concession_before, 0) + COALESCE(trans.concession_current, 0))

                                + (COALESCE(trans.refund_before, 0) + COALESCE(trans.refund_current, 0))

                            ), 0) AS BalanceAmount,



                            -- Since all selected rows were pending before:

                            COUNT(lrm.requestguid)::int AS PendingBillsBeforeCount,



                            COALESCE(SUM(CASE WHEN (

                                -- Settled after:

                                (COALESCE(lrm.totalamount, 0)

                                 - (COALESCE(trans.paid_before, 0) + COALESCE(trans.paid_current, 0))

                                 - (COALESCE(trans.concession_before, 0) + COALESCE(trans.concession_current, 0))

                                 + (COALESCE(trans.refund_before, 0) + COALESCE(trans.refund_current, 0))) <= 0

                            ) THEN 1 ELSE 0 END), 0)::int AS PaidBillsInReceiptCount



                        FROM lab_request_master lrm

                        LEFT JOIN LATERAL (

                            SELECT

                                COALESCE(SUM(CASE WHEN category = 'before' THEN receipt_amount ELSE 0 END), 0) AS paid_before,

                                COALESCE(SUM(CASE WHEN category = 'before' THEN discount_amount ELSE 0 END), 0) AS concession_before,

                                COALESCE(SUM(CASE WHEN category = 'before' THEN refund_amount ELSE 0 END), 0) AS refund_before,

                                

                                COALESCE(SUM(CASE WHEN category = 'current' THEN receipt_amount ELSE 0 END), 0) AS paid_current,

                                COALESCE(SUM(CASE WHEN category = 'current' THEN discount_amount ELSE 0 END), 0) AS concession_current,

                                COALESCE(SUM(CASE WHEN category = 'current' THEN refund_amount ELSE 0 END), 0) AS refund_current

                            FROM (

                                SELECT 

                                    rd_sub.receiptamount AS receipt_amount,

                                    rd_sub.discount_amount,

                                    rd_sub.refund_amount,

                                    CASE 

                                        WHEN rm_sub.receiptguid = rm.receiptguid THEN 'current'

                                        WHEN rm_sub.receiptdate < rm.receiptdate OR (rm_sub.receiptdate = rm.receiptdate AND rm_sub.receiptsno < rm.receiptsno) THEN 'before'

                                        ELSE 'future'

                                    END AS category

                                FROM receipt_details rd_sub

                                JOIN receipt_master rm_sub ON rm_sub.receiptguid = rd_sub.receiptguid

                                WHERE rd_sub.requestguid = lrm.requestguid

                                  AND (rd_sub.deleted = false OR rd_sub.deleted IS NULL)

                                  AND (rm_sub.deleted = false OR rm_sub.deleted IS NULL)

                            ) t

                        ) trans ON true

                        WHERE lrm.tenant_code = rm.tenant_code

                          AND (lrm.deleted = false OR lrm.deleted IS NULL)

                          AND lrm.requestdatetime <= rm.receiptdate

                          AND (

                              (COALESCE(req.dcode, 0) <> 0 AND CAST(lrm.dcode AS INT) = req.dcode)

                              OR

                              (COALESCE(req.dcode, 0) = 0 AND lrm.requestguid IN (

                                  SELECT requestguid FROM receipt_details WHERE receiptguid = rm.receiptguid AND (deleted = false OR deleted IS NULL)

                                  UNION

                                  SELECT request_guid AS requestguid FROM balancecollectionby WHERE receipt_guid = rm.receiptguid AND (deleted = false OR deleted IS NULL)

                              ))

                          )

                          -- Filter: Was pending before this receipt:

                          AND (

                              (COALESCE(lrm.totalamount, 0) 

                               - COALESCE(trans.paid_before, 0)

                               - COALESCE(trans.concession_before, 0)

                               + COALESCE(trans.refund_before, 0)) > 0

                          )

                    ) amt ON true



                    WHERE rm.receiptguid = @receiptguid

                      AND rm.tenant_code = @tenant_code

                      AND (rm.deleted = false OR rm.deleted IS NULL)



                    GROUP BY

                        rm.receiptsnoprint,

                        rm.receiptdate,

                        req.dcode,

                        req.doctorfullname,

                        req.docname,

                        req.mobileno,

                        req.address,

                        bm.name,

                        t.legal_name, t.address_line1, t.address_line2,

                        t.city, t.state, t.pincode,

                        t.contact_number, t.contact_email,

                        rm.amounttotal,

                        rm.amountpaid,

                        pm.name,

                        amt.HasRows,

                        amt.TotalBillAmount,

                        amt.BalanceAmount,

                        amt.PendingBillsBeforeCount,

                        amt.PaidBillsInReceiptCount";



                var receiptData = await db.QueryFirstOrDefaultAsync<ReceiptPdfModel>(

                    sql, new { receiptguid = receiptguid.ToString(), tenant_code });



                if (receiptData == null)

                    return null;

                receiptData.ReceiptDate = AppTimeZoneHelper.ToLocalTimeSafe(receiptData.ReceiptDate);



                var payload = new ReceiptRequest

                {

                    ReceiptData = receiptData,

                    LogoImage = null,

                    IsLetterhead = isletterhead ?? false,

                    TenantId = tenant_code

                };

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("/api/receipt/getreferralreceipt", content);



                if (!response.IsSuccessStatusCode)

                {

                    var error = await response.Content.ReadAsStringAsync();

                    throw new Exception($"Report server error {response.StatusCode}: {error}");

                }



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                throw;

            }

        }



        public async Task<string?> PatientReceiptPDF(
            Guid receiptguid,
            string tenant_code,
            bool? isletterhead = false,
            Guid? requestguid = null,
            string? billno = null,
            int? custid = null)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = @"
    SELECT
        rm.receiptsnoprint                                                          AS ReceiptNo,
        rm.receiptdate                                                              AS ReceiptDate,
        COALESCE(pat.custcode, '')                                                  AS PatientId,
        COALESCE(pat.name, '')                                                      AS PatientName,
        pat.age                                                                     AS Age,
        COALESCE(pat.gender, '')                                                    AS Gender,
        pat.mobileno                                                                AS MobileNo,
        pat.address                                                                 AS Address,
        COALESCE(NULLIF(pat.doctorfullname,''), NULLIF(pat.docname,''), 'SELF')     AS ReferralName,
        bm.name                                                                     AS BranchName,
        t.legal_name                                                                AS CompanyName,
        CONCAT_WS(', ',
            NULLIF(t.address_line1, ''),
            NULLIF(t.address_line2, ''),
            NULLIF(t.city,          ''),
            NULLIF(t.state,         ''),
            NULLIF(t.pincode,       '')
        )                                                                           AS CompanyAddress,
        t.contact_number                                                            AS CompanyContactNo,
        t.contact_email                                                             AS CompanyEmail,
        CAST(CASE WHEN amt.HasRows THEN COALESCE(amt.TotalBillAmount, 0) ELSE COALESCE(pat.item_paid, rm.amounttotal, 0) END AS DECIMAL(18,2)) AS TotalAmount,
        CAST(COALESCE(pat.item_paid, rm.amountpaid,  0) AS DECIMAL(18,2))          AS PaidAmount,
        CAST(CASE WHEN amt.HasRows THEN COALESCE(amt.BalanceAmount, 0) ELSE 0 END AS DECIMAL(18,2)) AS BalanceAmount,
        pm.name                                                                     AS PaymentMode,
        CAST(0 AS DECIMAL(18,2))                                                    AS PreviousPaid
    FROM receipt_master rm
    LEFT JOIN paymode_master pm
           ON pm.pmcode = CAST(rm.pmcode AS INT)
    LEFT JOIN mastertenant.branch_master bm
           ON bm.bh_code = rm.enteredbhcode
    LEFT JOIN mastertenant.tenants t
           ON t.tenant_code = rm.tenant_code
    -- 1. Identify specific patient / bill row
    LEFT JOIN LATERAL (
        SELECT
            rd2.requestguid,
            COALESCE(rd2.receiptamount, 0) AS item_paid,
            COALESCE(crm.custcode, cm.custcode, '') AS custcode,
            lrm.name,
            CASE 
                WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0' THEN
                    CONCAT(
                        TRIM(lrm.ageyears), ' Yrs',
                        CASE WHEN NULLIF(TRIM(COALESCE(lrm.agemonths, '')), '') IS NOT NULL AND TRIM(lrm.agemonths) != '0' 
                             THEN CONCAT(' ', TRIM(lrm.agemonths), ' M') ELSE '' END
                    )
                WHEN COALESCE(cm.ageyears, 0) > 0 OR COALESCE(cm.agemonths, 0) > 0 OR COALESCE(cm.agedays, 0) > 0 THEN
                    CONCAT(
                        CASE WHEN COALESCE(cm.ageyears, 0) > 0 THEN CONCAT(cm.ageyears::text, ' Yrs') ELSE '' END,
                        CASE WHEN COALESCE(cm.agemonths, 0) > 0 THEN CONCAT(' ', cm.agemonths::text, ' M') ELSE '' END,
                        CASE WHEN COALESCE(cm.agedays, 0) > 0 AND COALESCE(cm.ageyears, 0) = 0 AND COALESCE(cm.agemonths, 0) = 0 THEN CONCAT(cm.agedays::text, ' Days') ELSE '' END
                    )
                WHEN cm.dateofbirth IS NOT NULL THEN
                    CONCAT(DATE_PART('year', AGE(COALESCE(lrm.requestdatetime, rm.receiptdate), cm.dateofbirth))::text, ' Yrs')
                ELSE ''
            END AS age,
            COALESCE(NULLIF(TRIM(lrm.gender), ''), NULLIF(TRIM(cm.gender), ''), '') AS gender,
            lrm.mobileno,
            lrm.address,
            dm.doctorfullname,
            dm.name AS docname
        FROM receipt_details rd2
        JOIN lab_request_master lrm
          ON lrm.requestguid = rd2.requestguid
          AND lrm.tenant_code = rd2.tenant_code
        LEFT JOIN customerdb.customer_master cm
          ON cm.custid = COALESCE(lrm.custid, rd2.custid, rm.custid)
        LEFT JOIN customerdb.customer_registration_master crm
          ON crm.custid = COALESCE(lrm.custid, rd2.custid, rm.custid)
         AND (LOWER(crm.tenant_code) = LOWER(rm.tenant_code) OR crm.tenant_code IS NULL OR crm.tenant_code = '')
        LEFT JOIN doctor_master dm
          ON dm.dcode = CAST(lrm.dcode AS INT)
        WHERE rd2.receiptguid = rm.receiptguid
          AND rd2.tenant_code = rm.tenant_code
          AND (rd2.deleted = false OR rd2.deleted IS NULL)
          AND rd2.requestguid IS NOT NULL
          AND (@requestguid IS NULL OR rd2.requestguid = @requestguid)
          AND (@custid IS NULL OR rd2.custid = @custid OR lrm.custid = @custid)
          AND (@billno IS NULL OR lrm.requestsnoprint = @billno OR lrm.requestsno::text = @billno)
        LIMIT 1
    ) pat ON true
    -- 2. Calculate balance scoped to this specific bill
    LEFT JOIN LATERAL (
        SELECT
            COUNT(rguid.requestguid) > 0 AS HasRows,
            COALESCE(SUM(
                COALESCE(lrm.totalamount, 0)
                - COALESCE(trans.paid_before, 0)
                - COALESCE(trans.concession_before, 0)
                + COALESCE(trans.refund_before, 0)
            ), 0) AS TotalBillAmount,
            COALESCE(SUM(
                COALESCE(lrm.totalamount, 0)
                - (COALESCE(trans.paid_before, 0) + COALESCE(trans.paid_current, 0))
                - (COALESCE(trans.concession_before, 0) + COALESCE(trans.concession_current, 0))
                + (COALESCE(trans.refund_before, 0) + COALESCE(trans.refund_current, 0))
            ), 0) AS BalanceAmount
        FROM (
            SELECT pat.requestguid AS requestguid
        ) rguid
        JOIN lab_request_master lrm ON lrm.requestguid = rguid.requestguid AND lrm.tenant_code = rm.tenant_code
        LEFT JOIN LATERAL (
            SELECT
                COALESCE(SUM(CASE WHEN category = 'before' THEN receipt_amount ELSE 0 END), 0) AS paid_before,
                COALESCE(SUM(CASE WHEN category = 'before' THEN discount_amount ELSE 0 END), 0) AS concession_before,
                COALESCE(SUM(CASE WHEN category = 'before' THEN refund_amount ELSE 0 END), 0) AS refund_before,
                COALESCE(SUM(CASE WHEN category = 'current' THEN receipt_amount ELSE 0 END), 0) AS paid_current,
                COALESCE(SUM(CASE WHEN category = 'current' THEN discount_amount ELSE 0 END), 0) AS concession_current,
                COALESCE(SUM(CASE WHEN category = 'current' THEN refund_amount ELSE 0 END), 0) AS refund_current
            FROM (
                SELECT 
                    rd_sub.receiptamount AS receipt_amount,
                    rd_sub.discount_amount,
                    rd_sub.refund_amount,
                    CASE 
                        WHEN rm_sub.receiptguid = rm.receiptguid THEN 'current'
                        WHEN rm_sub.receiptdate < rm.receiptdate OR (rm_sub.receiptdate = rm.receiptdate AND rm_sub.receiptsno < rm.receiptsno) THEN 'before'
                        ELSE 'future'
                    END AS category
                FROM receipt_details rd_sub
                JOIN receipt_master rm_sub ON rm_sub.receiptguid = rd_sub.receiptguid
                WHERE rd_sub.requestguid = lrm.requestguid
                  AND (rd_sub.deleted = false OR rd_sub.deleted IS NULL)
                  AND (rm_sub.deleted = false OR rm_sub.deleted IS NULL)
            ) t
        ) trans ON true
    ) amt ON true
    WHERE rm.receiptguid = @receiptguid
      AND rm.tenant_code = @tenant_code
      AND (rm.deleted = false OR rm.deleted IS NULL);
";
                var receiptData = await db.QueryFirstOrDefaultAsync<PatientReceiptPdfModel>(
                    sql, new
                    {
                        receiptguid = receiptguid.ToString(),
                        tenant_code,
                        requestguid = requestguid?.ToString(),
                        billno,
                        custid
                    });



                if (receiptData == null)

                    return null;

                receiptData.ReceiptDate = AppTimeZoneHelper.ToLocalTimeSafe(receiptData.ReceiptDate);



                var client = _httpClientFactory.CreateClient("ReportServer");

                var payload = new PatientReceiptRequest

                {

                    ReceiptData = receiptData,

                    LogoImage = null,

                    IsLetterhead = isletterhead ?? false,

                    TenantId = tenant_code

                };

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("/api/receipt/getpatientreceipt", content);



                if (!response.IsSuccessStatusCode)

                {

                    var error = await response.Content.ReadAsStringAsync();

                    throw new Exception($"Report server error {response.StatusCode}: {error}");

                }



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                throw;

            }

        }





        public async Task<string?> GetAdvanceReceiptPDF(

    string? receiptGuidOrNo,

    string tenant_code,

    bool? isletterhead = false,

    int? custid = null,

    string? admissionno = null, string? pageformat = "A4")

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string rmSql = @"

                    SELECT rm.* 

                    FROM receipt_master rm

                    LEFT JOIN ip_registration ip ON (ip.ip_no = @adm OR ip.ip_id::text = @adm) AND ip.custid = rm.custid

                    WHERE (COALESCE(@tenant_code, '') = '' OR rm.tenant_code = @tenant_code)

                      AND (rm.receiptguid::text = @id OR rm.receiptsnoprint = @id OR @id IS NULL)

                      AND (COALESCE(rm.custid, 0) = COALESCE(@c, 0) OR @c IS NULL)

                      AND (rm.opvisitid = @adm OR ip.ip_id IS NOT NULL OR @adm IS NULL)

                      AND rm.receipttype = 'ADVANCE'

                      AND COALESCE(rm.isdeleted, false) = false

                    ORDER BY rm.receiptdate ASC";



                var rmList = (await db.QueryAsync<dynamic>(rmSql, new { id = string.IsNullOrEmpty(receiptGuidOrNo) ? null : receiptGuidOrNo, tenant_code, c = custid, adm = admissionno })).ToList();

                if (!rmList.Any()) return null;



                var receipts = new List<AdvanceReceiptPdfModel>();

                string rTenant = (string)(rmList[0].tenant_code ?? tenant_code);

                decimal patientCustId = rmList[0].custid != null ? Convert.ToDecimal(rmList[0].custid) : (custid ?? 0);



                var company = await db.QueryFirstOrDefaultAsync<dynamic>(

                    @"SELECT t.legal_name, 

                             bm.name AS branch_name,

                             CONCAT_WS(', ', NULLIF(t.address_line1, ''), NULLIF(t.address_line2, ''), NULLIF(t.city, ''), NULLIF(t.state, ''), NULLIF(t.pincode, '')) AS address,

                             t.contact_number, t.contact_email, COALESCE(NULLIF(bm.website, ''), NULLIF(t.host_url, '')) AS host_url

                      FROM mastertenant.tenants t

                      LEFT JOIN mastertenant.branch_master bm ON bm.tenant_code = t.tenant_code AND (bm.bh_code = @bh OR @bh IS NULL)

                      WHERE t.tenant_code = @t LIMIT 1",

                    new { t = rTenant, bh = rmList[0].enteredbhcode });



                var patient = await db.QueryFirstOrDefaultAsync<dynamic>(

                    @"SELECT custid, custcode, TRIM(CONCAT_WS(' ', NULLIF(TRIM(name), ''), NULLIF(TRIM(initial), ''))) AS name, ageyears, gender, mobile, 

                             CONCAT_WS(', ', NULLIF(street, ''), NULLIF(area, ''), NULLIF(city, ''), NULLIF(state, '')) AS address

                      FROM customerdb.customer_master WHERE custid = @c LIMIT 1",

                    new { c = (int)patientCustId });



                var advSummary = await db.QueryFirstOrDefaultAsync<dynamic>(

                    @"SELECT 

                        COALESCE(SUM(CASE WHEN ra.requestguid IS NULL THEN ra.receiptamount ELSE 0 END), 0) AS total_deposited,

                        COALESCE(SUM(CASE WHEN ra.requestguid IS NOT NULL AND COALESCE(rref.receipttype, '') <> 'ADVANCE_REFUND' AND COALESCE(rref.isrefund, false) = false THEN ra.receiptamount ELSE 0 END), 0) AS total_used,

                        COALESCE(SUM(CASE WHEN rref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rref.isrefund, false) = true THEN ra.receiptamount ELSE 0 END), 0) AS total_refunded

                      FROM receipt_advances ra

                      INNER JOIN receipt_master rm2 ON rm2.receiptguid = ra.receiptguid

                      LEFT JOIN receipt_master rref ON rref.receiptguid = ra.requestguid

                      WHERE rm2.custid = @c AND rm2.tenant_code = @t

                        AND rm2.receipttype = 'ADVANCE'

                        AND COALESCE(rm2.isdeleted, false) = false

                        AND COALESCE(ra.deleted, false) = false",

                    new { c = (int)patientCustId, t = rTenant });



                decimal totalDep = advSummary != null ? Convert.ToDecimal(advSummary.total_deposited) : 0m;

                decimal totalUsed = advSummary != null ? Convert.ToDecimal(advSummary.total_used) : 0m;

                decimal totalRef = advSummary != null ? Convert.ToDecimal(advSummary.total_refunded) : 0m;

                decimal currentAvail = Math.Max(0m, totalDep - totalUsed - totalRef);



                foreach (var rm in rmList)

                {

                    string receiptGuid = rm.receiptguid.ToString();

                    decimal depositAmount = Convert.ToDecimal(rm.amountpaid ?? 0m);



                    var ipReg = await db.QueryFirstOrDefaultAsync<dynamic>(

                        @"SELECT ip.ip_id, ip.ip_no, ip.admitdate, ip.dischargedate, COALESCE(bm.bedname, ip.bedcode::text, '-') as bedname,

                                 COALESCE(dm.doctorfullname, dm.name, 'SELF') as doctorname

                          FROM ip_registration ip

                          LEFT JOIN bed_master bm ON bm.bedcode = ip.bedcode AND bm.tenant_code = ip.tenant_code

                          LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode

                          WHERE ip.custid = @c AND (COALESCE(@t, '') = '' OR ip.tenant_code = @t)

                            AND ip.admitdate <= @rDate

                            AND (ip.dischargedate IS NULL OR ip.dischargedate >= @rDate)

                          ORDER BY ip.admitdate DESC LIMIT 1",

                        new { c = (int)patientCustId, t = rTenant, rDate = (DateTime)rm.receiptdate });



                    var bcb = await db.QueryFirstOrDefaultAsync<dynamic>(

                        @"SELECT collection_type

                          FROM balancecollectionby

                          WHERE receipt_guid = @rg

                            AND collection_type NOT IN ('ADVANCE', 'ADVANCE_ADJUSTED')

                            AND COALESCE(deleted, false) = false

                          LIMIT 1",

                        new { rg = receiptGuid });



                    var model = new AdvanceReceiptPdfModel

                    {

                        CompanyName = (string)(company?.legal_name ?? ""),

                        BranchName = (string)(company?.branch_name ?? ""),

                        HospitalName = (string)(company?.legal_name ?? ""),

                        HospitalAddress = (string)(company?.address ?? company?.address_line1 ?? ""),

                        HospitalPhone = (string)(company?.contact_number ?? ""),

                        HospitalEmail = (string)(company?.contact_email ?? ""),

                        HospitalWebsite = (string)(company?.host_url ?? ""),



                        PatientId = (string)(patient?.custcode ?? patient?.custid?.ToString() ?? patientCustId.ToString()),

                        PatientName = (string)(patient?.name ?? ""),

                        Age = patient?.ageyears != null ? $"{patient.ageyears} Y" : "",

                        Gender = (string)(patient?.gender ?? ""),

                        MobileNo = (string)(patient?.mobile ?? ""),

                        PatientAddress = (string)(patient?.address ?? ""),

                        ReferralDoctor = (string)(ipReg?.doctorname ?? "SELF"),

                        ReferralName = (string)(ipReg?.doctorname ?? "SELF"),



                        AdmissionNo = (string)(ipReg?.ip_no ?? ipReg?.ip_id?.ToString() ?? (string)(rm.opvisitid ?? "")),

                        AdmissionDate = ipReg?.admitdate != null ? AppTimeZoneHelper.ToLocalTimeSafe((DateTime)Convert.ToDateTime(ipReg.admitdate)) : null,

                        DischargeDate = ipReg?.dischargedate != null ? AppTimeZoneHelper.ToLocalTimeSafe((DateTime)Convert.ToDateTime(ipReg.dischargedate)) : null,

                        BedNo = (string)(ipReg?.bedname ?? "-"),

                        IsInpatient = ipReg != null,



                        ReceiptGuid = receiptGuid,

                        ReceiptNo = (string)(rm.receiptsnoprint ?? receiptGuid),

                        ReceiptDate = AppTimeZoneHelper.ToLocalTimeSafe(Convert.ToDateTime(rm.receiptdate)),

                        ReceiptType = "ADVANCE",

                        Amount = depositAmount,

                        AmountInWords = AmountToWordsConverter.Convert(depositAmount),

                        PaymentMode = (string)(bcb?.collection_type ?? "Cash"),

                        PaymentReference = (string)(rm.paymentreference ?? bcb?.collection_type ?? rm.remarks ?? ""),

                        Remarks = (string)(rm.remarks ?? ""),

                        EnteredBy = rm.usercode?.ToString() ?? "Cashier",



                        ThisDepositAmount = depositAmount,

                        ThisAdjustedAmount = depositAmount,

                        ThisRefundedAmount = 0m,

                        ThisBalanceAmount = 0m,



                        TotalAdvanceDeposited = totalDep,

                        TotalAdvanceAdjusted = totalUsed,

                        TotalAdvanceRefunded = totalRef,

                        CurrentAvailableBalance = currentAvail

                    };



                    receipts.Add(model);

                }



                var requestPayload = new AdvanceReceiptRequest

                {

                    ReceiptData = receipts.FirstOrDefault(),

                    Receipts = receipts,

                    TenantId = rTenant,

                    IsLetterhead = isletterhead ?? false,

                    PageFormat = pageformat ?? "A4"

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                string json = JsonSerializer.Serialize(requestPayload);

                using var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("api/advancereceipt/getadvancereceipt", content);

                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"[GetAdvanceReceiptPDF] Error: {ex.Message}");

                throw;

            }

        }



        public async Task<string?> GetRefundReceiptPDF(

            string? receiptGuidOrNo,

            string tenant_code,

            bool? isletterhead = false,

            int? custid = null,

            string? admissionno = null, string? pageformat = "A4")

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string rmSql = @"

                    SELECT rm.* 

                    FROM receipt_master rm

                    LEFT JOIN ip_registration ip ON (ip.ip_no = @adm OR ip.ip_id::text = @adm) AND ip.custid = rm.custid

                    WHERE (COALESCE(@tenant_code, '') = '' OR rm.tenant_code = @tenant_code)

                      AND (rm.receiptguid::text = @id OR rm.receiptsnoprint = @id OR @id IS NULL)

                      AND (COALESCE(rm.custid, 0) = COALESCE(@c, 0) OR @c IS NULL)

                      AND (rm.opvisitid = @adm OR ip.ip_id IS NOT NULL OR @adm IS NULL)

                      AND rm.receipttype = 'ADVANCE_REFUND'

                      AND COALESCE(rm.isdeleted, false) = false

                    ORDER BY rm.receiptdate ASC";



                var rmList = (await db.QueryAsync<dynamic>(rmSql, new { id = string.IsNullOrEmpty(receiptGuidOrNo) ? null : receiptGuidOrNo, tenant_code, c = custid, adm = admissionno })).ToList();

                if (!rmList.Any()) return null;



                var receipts = new List<AdvanceReceiptPdfModel>();

                string rTenant = (string)(rmList[0].tenant_code ?? tenant_code);

                decimal patientCustId = rmList[0].custid != null ? Convert.ToDecimal(rmList[0].custid) : (custid ?? 0);



                var company = await db.QueryFirstOrDefaultAsync<dynamic>(

                    @"SELECT t.legal_name, 

                             bm.name AS branch_name,

                             CONCAT_WS(', ', NULLIF(t.address_line1, ''), NULLIF(t.address_line2, ''), NULLIF(t.city, ''), NULLIF(t.state, ''), NULLIF(t.pincode, '')) AS address,

                             t.contact_number, t.contact_email, COALESCE(NULLIF(bm.website, ''), NULLIF(t.host_url, '')) AS host_url

                      FROM mastertenant.tenants t

                      LEFT JOIN mastertenant.branch_master bm ON bm.tenant_code = t.tenant_code AND (bm.bh_code = @bh OR @bh IS NULL)

                      WHERE t.tenant_code = @t LIMIT 1",

                    new { t = rTenant, bh = rmList[0].enteredbhcode });



                var patient = await db.QueryFirstOrDefaultAsync<dynamic>(

                    @"SELECT custid, custcode, TRIM(CONCAT_WS(' ', NULLIF(TRIM(name), ''), NULLIF(TRIM(initial), ''))) AS name, ageyears, gender, mobile, 

                             CONCAT_WS(', ', NULLIF(street, ''), NULLIF(area, ''), NULLIF(city, ''), NULLIF(state, '')) AS address

                      FROM customerdb.customer_master WHERE custid = @c LIMIT 1",

                    new { c = (int)patientCustId });



                var advSummary = await db.QueryFirstOrDefaultAsync<dynamic>(

                    @"SELECT 

                        COALESCE(SUM(CASE WHEN ra.requestguid IS NULL THEN ra.receiptamount ELSE 0 END), 0) AS total_deposited,

                        COALESCE(SUM(CASE WHEN ra.requestguid IS NOT NULL AND COALESCE(rref.receipttype, '') <> 'ADVANCE_REFUND' AND COALESCE(rref.isrefund, false) = false THEN ra.receiptamount ELSE 0 END), 0) AS total_used,

                        COALESCE(SUM(CASE WHEN rref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rref.isrefund, false) = true THEN ra.receiptamount ELSE 0 END), 0) AS total_refunded

                      FROM receipt_advances ra

                      INNER JOIN receipt_master rm2 ON rm2.receiptguid = ra.receiptguid

                      LEFT JOIN receipt_master rref ON rref.receiptguid = ra.requestguid

                      WHERE rm2.custid = @c AND rm2.tenant_code = @t

                        AND rm2.receipttype = 'ADVANCE'

                        AND COALESCE(rm2.isdeleted, false) = false

                        AND COALESCE(ra.deleted, false) = false",

                    new { c = (int)patientCustId, t = rTenant });



                decimal totalDep = advSummary != null ? Convert.ToDecimal(advSummary.total_deposited) : 0m;

                decimal totalUsed = advSummary != null ? Convert.ToDecimal(advSummary.total_used) : 0m;

                decimal totalRef = advSummary != null ? Convert.ToDecimal(advSummary.total_refunded) : 0m;

                decimal currentAvail = Math.Max(0m, totalDep - totalUsed - totalRef);



                foreach (var rm in rmList)

                {

                    string receiptGuid = rm.receiptguid.ToString();

                    decimal refundAmount = Convert.ToDecimal(rm.amountpaid ?? 0m);



                    var ipReg = await db.QueryFirstOrDefaultAsync<dynamic>(

                        @"SELECT ip.ip_id, ip.ip_no, ip.admitdate, ip.dischargedate, COALESCE(bm.bedname, ip.bedcode::text, '-') as bedname,

                                 COALESCE(dm.doctorfullname, dm.name, 'SELF') as doctorname

                          FROM ip_registration ip

                          LEFT JOIN bed_master bm ON bm.bedcode = ip.bedcode AND bm.tenant_code = ip.tenant_code

                          LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode

                          WHERE ip.custid = @c AND (COALESCE(@t, '') = '' OR ip.tenant_code = @t)

                            AND ip.admitdate <= @rDate

                            AND (ip.dischargedate IS NULL OR ip.dischargedate >= @rDate)

                          ORDER BY ip.admitdate DESC LIMIT 1",

                        new { c = (int)patientCustId, t = rTenant, rDate = (DateTime)rm.receiptdate });



                    var bcb = await db.QueryFirstOrDefaultAsync<dynamic>(

                        @"SELECT collection_type

                          FROM balancecollectionby

                          WHERE receipt_guid = @rg

                          LIMIT 1",

                        new { rg = receiptGuid });



                    var origAdv = await db.QueryFirstOrDefaultAsync<dynamic>(

                        @"SELECT orig_rm.receiptsnoprint, orig_rm.receiptdate, orig_rm.amountpaid as original_deposit,

                                 ra.receiptamount as refund_deducted

                          FROM receipt_advances ra

                          JOIN receipt_master orig_rm ON orig_rm.receiptguid = ra.receiptguid

                          WHERE ra.requestguid = @rg

                            AND COALESCE(ra.deleted, false) = false

                          LIMIT 1",

                        new { rg = receiptGuid });



                    var model = new AdvanceReceiptPdfModel

                    {

                        CompanyName = (string)(company?.legal_name ?? ""),

                        BranchName = (string)(company?.branch_name ?? ""),

                        HospitalName = (string)(company?.legal_name ?? ""),

                        HospitalAddress = (string)(company?.address ?? company?.address_line1 ?? ""),

                        HospitalPhone = (string)(company?.contact_number ?? ""),

                        HospitalEmail = (string)(company?.contact_email ?? ""),

                        HospitalWebsite = (string)(company?.host_url ?? ""),



                        PatientId = (string)(patient?.custcode ?? patient?.custid?.ToString() ?? patientCustId.ToString()),

                        PatientName = (string)(patient?.name ?? ""),

                        Age = patient?.ageyears != null ? $"{patient.ageyears} Y" : "",

                        Gender = (string)(patient?.gender ?? ""),

                        MobileNo = (string)(patient?.mobile ?? ""),

                        PatientAddress = (string)(patient?.address ?? ""),

                        ReferralDoctor = (string)(ipReg?.doctorname ?? "SELF"),

                        ReferralName = (string)(ipReg?.doctorname ?? "SELF"),



                        AdmissionNo = (string)(ipReg?.ip_no ?? ipReg?.ip_id?.ToString() ?? (string)(rm.opvisitid ?? "")),

                        AdmissionDate = ipReg?.admitdate != null ? AppTimeZoneHelper.ToLocalTimeSafe((DateTime)Convert.ToDateTime(ipReg.admitdate)) : null,

                        DischargeDate = ipReg?.dischargedate != null ? AppTimeZoneHelper.ToLocalTimeSafe((DateTime)Convert.ToDateTime(ipReg.dischargedate)) : null,

                        BedNo = (string)(ipReg?.bedname ?? "-"),

                        IsInpatient = ipReg != null,



                        ReceiptGuid = receiptGuid,

                        ReceiptNo = (string)(rm.receiptsnoprint ?? receiptGuid),

                        ReceiptDate = AppTimeZoneHelper.ToLocalTimeSafe(Convert.ToDateTime(rm.receiptdate)),

                        ReceiptType = "ADVANCE_REFUND",

                        Amount = refundAmount,

                        AmountInWords = AmountToWordsConverter.Convert(refundAmount),

                        PaymentMode = (string)(bcb?.collection_type ?? "Cash"),

                        PaymentReference = (string)(rm.paymentreference ?? bcb?.collection_type ?? rm.remarks ?? ""),

                        Remarks = (string)(rm.remarks ?? ""),

                        EnteredBy = rm.usercode?.ToString() ?? "Cashier",



                        OriginalReceiptNo = (string)(origAdv?.receiptsnoprint ?? ""),

                        OriginalReceiptDate = origAdv?.receiptdate != null ? AppTimeZoneHelper.ToLocalTimeSafe((DateTime)Convert.ToDateTime(origAdv.receiptdate)) : null,

                        OriginalDepositAmount = origAdv?.original_deposit != null ? Convert.ToDecimal(origAdv.original_deposit) : 0m,

                        RefundedFromThisAdvance = origAdv?.refund_deducted != null ? Convert.ToDecimal(origAdv.refund_deducted) : refundAmount,



                        ThisDepositAmount = 0m,

                        ThisAdjustedAmount = totalUsed,

                        ThisRefundedAmount = refundAmount,

                        ThisBalanceAmount = 0m,



                        TotalAdvanceDeposited = totalDep,

                        TotalAdvanceAdjusted = totalUsed,

                        TotalAdvanceRefunded = totalRef,

                        CurrentAvailableBalance = currentAvail

                    };



                    receipts.Add(model);

                }



                var requestPayload = new AdvanceReceiptRequest

                {

                    ReceiptData = receipts.FirstOrDefault(),

                    Receipts = receipts,

                    TenantId = rTenant,

                    IsLetterhead = isletterhead ?? false,

                    PageFormat = pageformat ?? "A4"

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                string json = JsonSerializer.Serialize(requestPayload);

                using var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("api/advancereceipt/getrefundreceipt", content);

                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"[GetRefundReceiptPDF] Error: {ex.Message}");

                throw;

            }

        }



        public async Task<string> BillPDF(Guid requestguid, string tenant_code, bool? isletterhead = false)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 1: Bill data ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                string billSql = @"

            SELECT 

                -- ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ PatientId: custcode from customer_registration_master (referring custid & tenant_code)

                COALESCE(crm.custcode, cm.custcode, '')                      AS PatientId,



                -- ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ BillNo: prefer formatted print version, fall back to int::text

                COALESCE(lrm.requestsno::text)     AS BillNo,

                lrm.requestsnoprint::text AS RequestSnoPrint,

                lrm.requestdatetime                                          AS BillDate,

                COALESCE(lrm.name,    '')                                    AS PatientName,

                CASE 
                    -- 1. Use lrm.ageyears / lrm.agemonths if non-zero
                    WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0' THEN
                        CONCAT(
                            TRIM(lrm.ageyears), ' Y',
                            CASE WHEN NULLIF(TRIM(COALESCE(lrm.agemonths, '')), '') IS NOT NULL AND TRIM(lrm.agemonths) != '0' 
                                 THEN CONCAT(' ', TRIM(lrm.agemonths), ' M') ELSE '' END
                        )
                    -- 2. Fall back to customer_master cm (ageyears, agemonths, agedays)
                    WHEN COALESCE(cm.ageyears, 0) > 0 OR COALESCE(cm.agemonths, 0) > 0 OR COALESCE(cm.agedays, 0) > 0 THEN
                        CONCAT(
                            CASE WHEN COALESCE(cm.ageyears, 0) > 0 THEN CONCAT(cm.ageyears::text, ' Y ') ELSE '' END,
                            CASE WHEN COALESCE(cm.agemonths, 0) > 0 THEN CONCAT(cm.agemonths::text, ' M ') ELSE '' END,
                            CASE WHEN COALESCE(cm.agedays, 0) > 0 THEN CONCAT(cm.agedays::text, ' D') ELSE '' END
                        )
                    -- 3. Fall back to customer_master DOB if available
                    WHEN cm.dateofbirth IS NOT NULL THEN
                        CONCAT(DATE_PART('year', AGE(lrm.requestdatetime, cm.dateofbirth))::text, ' Y')
                    -- 4. If age not present anywhere, return empty string (never return 0 Y 0 M)
                    ELSE ''
                END                                                          AS Age,
                cm.dateofbirth                                               AS DateOfBirth,

                COALESCE(lrm.mobileno, '')                                   AS CusMobileNo,

                COALESCE(cm.careof, '')                                     AS CareOf,

                COALESCE(lrm.gender,  '')                                    AS Gender,

                COALESCE(lrm.address, '')                                    AS PatientAddress,

                COALESCE(dm.name,     '')                                    AS DoctorName,



                COALESCE(lrm.onlinecode,     '')                             AS OnlineCode,

                COALESCE(lrm.onlinepassword, '')                             AS Password,



                COALESCE(um.name, '')                                        AS CreatedBy,

                COALESCE(lrm.entereddate, lrm.requestdatetime)               AS CreatedTime,

                -- TotalAmount: gross before discount (requestamount)

                COALESCE(lrm.requestamount, 0)::numeric                      AS TotalAmount,



                -- DiscountAmount: all pre-billing reductions

                COALESCE(

                    COALESCE(lrm.discountamount,   0)

                    + COALESCE(lrm.ourdiscount,    0)

                    + COALESCE(lrm.specialdiscount, 0),

                0)::numeric                                                  AS DiscountAmount,

                COALESCE(

                    COALESCE(lrm.requestamount, 0)

                    - COALESCE(lrm.discountamount,   0)

                    - COALESCE(lrm.ourdiscount,    0)

                    - COALESCE(lrm.specialdiscount, 0),

                0)::numeric                                                  AS NetAmount,



                -- ReceivedAmount: cash paid + receipt paid

                COALESCE(

                    COALESCE(lrm.paidamount,       0),

                0)::numeric                                                  AS ReceivedAmount,



                -- BalanceAmount: net - paid - refund - dueconcession

                COALESCE(

                    COALESCE(lrm.requestamount,      0)

                    - COALESCE(lrm.discountamount,   0)

                    - COALESCE(lrm.ourdiscount,      0)

                    - COALESCE(lrm.specialdiscount,  0)

                    - COALESCE(lrm.paidamount,       0)

                    - 0

                    - 0,

                0)::numeric AS BalanceAmount,



                lrm.tenant_code                                              AS TenantId,
                COALESCE(NULLIF(TRIM(lrm.alteredbhcode::text), ''), lrm.enteredbhcode::text, '') AS branchcode,
                COALESCE(NULLIF(TRIM(lrm.alteredbhcode::text), ''), lrm.enteredbhcode::text, '') AS branch_code,
                bm.name                                                      AS BranchName

            FROM lab_request_master lrm

            -- ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ custcode for PatientId ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â refers custid and tenant_code in customer_registration_master
            LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid
            LEFT JOIN customerdb.customer_registration_master crm
                   ON crm.custid = lrm.custid
                  AND (LOWER(crm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(crm.tenant_code) = LOWER(@tenant_code) OR crm.tenant_code IS NULL OR crm.tenant_code = '')
            LEFT JOIN doctor_master              dm ON dm.dcode       = lrm.dcode
            LEFT JOIN mastertenant.user_master   um ON um.user_code   = lrm.usercode
            LEFT JOIN mastertenant.branch_master bm 
                   ON bm.bh_code = COALESCE(lrm.alteredbhcode::int, lrm.enteredbhcode, 0)
                  AND (LOWER(bm.tenant_code) = LOWER(@tenant_code) OR bm.tenant_code IS NULL OR bm.tenant_code = '')

            WHERE lrm.requestguid = @requestguid
              AND (LOWER(lrm.tenant_code) = LOWER(@tenant_code) OR lrm.tenant_code IS NULL);

        ";



                var bill = await db.QueryFirstOrDefaultAsync<CashBillModel>(

                    billSql,

                    new { requestguid = requestguid.ToString(), tenant_code }

                );



                if (bill == null)

                    throw new Exception($"Bill not found for requestguid={requestguid}");



                // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Convert UTC timestamps to system local timezone

                // Convert UTC timestamps to local application timezone
                bill.BillDate = AppTimeZoneHelper.ToLocalTimeSafe(bill.BillDate);
                bill.CreatedTime = AppTimeZoneHelper.ToLocalTimeSafe(bill.CreatedTime);



                // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 2: Company info ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                string sql1 = @"

            SELECT

                legal_name,

                COALESCE(address_line1,  '') AS address_line1,

                COALESCE(contact_number, '') AS contact_number,

                COALESCE(contact_email,  '') AS contact_email,

                COALESCE(host_url,        '') AS host_url

            FROM mastertenant.tenants

            WHERE tenant_code = @tenant_code;

        ";



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    sql1,

                    new { tenant_code }

                );



                // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 3: Build payload ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                bill.LabName = companyInfo?.legal_name ?? string.Empty;

                bill.Address = companyInfo?.address_line1 ?? string.Empty;

                bill.MobileNo = companyInfo?.contact_number ?? string.Empty;

                bill.ContactNo = companyInfo?.contact_number ?? string.Empty;

                bill.Email = companyInfo?.contact_email ?? string.Empty;

                bill.Website = companyInfo?.host_url ?? string.Empty;

                bill.HelplineNo = companyInfo?.contact_number ?? string.Empty;

                if (tenant_code == "0033")
                {
                    bool is82 = bill.IsBranch82();
                    bool isMani = !is82 && bill.IsManiMedicals();
                    if (is82)
                    {
                        bill.LabName = "MANI DIAGNOSTICS";
                        bill.Address = "52,FIRST FLOOR,MAIN ROAD,\nLP ANAND HOSPITAL\nPALANGANATHAM\nMADURAI-625003";
                    }
                    else if (isMani)
                    {
                        bill.LabName = "MANI MEDICALS";
                        bill.Address = "52, Main Road,\nPalanganatham, Madurai-625 003.";
                        bill.MobileNo = "8012256111";
                        bill.ContactNo = "8012256111";
                        bill.Email = "";
                        bill.druglicenseno = "5202/MDU/20";
                        bill.GSTNo = "33ADEPV1391GIZJ";
                    }
                }



                // Line items (part of payload build ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â same block as step 3)

                string itemSql = @"

                    SELECT

                        ROW_NUMBER() OVER (

                            ORDER BY 

                                MIN(COALESCE(NULLIF(gm.orderno, 0), 9999)) ASC, 

                                MIN(COALESCE(NULLIF(tm.orderno, 0), 9999)) ASC, 

                                MIN(COALESCE(lrd.testsno, 0)) ASC

                        ) AS SNo,

                        CASE 

                            WHEN COALESCE(MAX(lrd.packcode), 0) > 0 THEN

                                COALESCE(

                                    NULLIF(MAX(pm.name), ''),

                                    NULLIF(MAX(pm.shortname), ''),

                                    NULLIF(MAX(tm_pack.name), ''),

                                    MAX(tm.name),

                                    'PACKAGE'

                                )

                            ELSE

                                COALESCE(MAX(lrd.item_name), MAX(tm.name), '')

                        END AS TestName,

                        GREATEST(

                            SUM(COALESCE(lrd.testamount, 0)),

                            MAX(COALESCE(pm.packageamount, 0))

                        )::numeric AS Amount,

                        COALESCE(

                            NULLIF(SUM(COALESCE(lrd.qty, 1)), 0),

                            1

                        )::numeric AS Unit,

                        COALESCE(

                            NULLIF(MAX(COALESCE(lrd.standardprice, lrd.testrate, 0)), 0),

                            GREATEST(

                                SUM(COALESCE(lrd.testamount, 0)),

                                MAX(COALESCE(pm.packageamount, 0))

                            )

                        )::numeric AS Rate

                    FROM lab_request_details lrd

                    LEFT JOIN test_master tm ON tm.tcode = lrd.tcode

                    LEFT JOIN group_master gm ON gm.gcode = tm.gcode

                    LEFT JOIN package_master pm 

                        ON pm.packcode = lrd.packcode 

                       AND COALESCE(pm.deleted, false) = false

                    LEFT JOIN test_master tm_pack 

                        ON tm_pack.tcode = lrd.packcode 

                       AND (LOWER(tm_pack.tenant_code) = LOWER(lrd.tenant_code) OR tm_pack.tenant_code IS NULL OR tm_pack.tenant_code = '')

                    WHERE lrd.requestguid = @requestguid

                      AND (LOWER(lrd.tenant_code) = LOWER(@tenant_code) OR lrd.tenant_code IS NULL)

                      AND COALESCE(lrd.isdeleted, false) = false

                    GROUP BY 

                        CASE 

                            WHEN COALESCE(lrd.packcode, 0) > 0 THEN COALESCE(lrd.packcode, 0)

                            ELSE lrd.tcode

                        END,

                        CASE 

                            WHEN COALESCE(lrd.packcode, 0) > 0 THEN ''

                            ELSE COALESCE(lrd.item_name, tm.name, '')

                        END,

                        CASE 

                            WHEN COALESCE(lrd.packcode, 0) > 0 THEN 0

                            ELSE lrd.testsno

                        END

                    ORDER BY 

                        MIN(COALESCE(NULLIF(gm.orderno, 0), 9999)) ASC, 

                        MIN(COALESCE(NULLIF(tm.orderno, 0), 9999)) ASC, 

                        MIN(COALESCE(lrd.testsno, 0)) ASC;

                ";



                bill.Items = (

                    await db.QueryAsync<CashBillItemModel>(

                        itemSql,

                        new { requestguid = requestguid.ToString(), tenant_code }

                    )

                ).ToList();



                // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 4: POST to report server ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                bill.isletterhead = isletterhead ?? false;

                var client = _httpClientFactory.CreateClient("ReportServer");

                var json = JsonSerializer.Serialize(bill);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/billreceipt/getbill", content);



                if (!response.IsSuccessStatusCode)

                {

                    var error = await response.Content.ReadAsStringAsync();

                    throw new Exception($"Report server error {response.StatusCode}: {error}");

                }



                // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ returns base64 string ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â same as statement and summary

                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.BillPDF: {ex.Message}");

                throw;

            }

        }



        public async Task<string> WorklistPDF(

            Guid? requestguid,

            DateTime? fromdate,

            DateTime? todate,

            string? gcode,

            string tenant_code)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 1: Company info ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                string companySql = @"

            SELECT

                legal_name,

                COALESCE(address_line1,  '') AS address_line1,

                COALESCE(contact_number, '') AS contact_number,

                COALESCE(contact_email,  '') AS contact_email,

                COALESCE(host_url,        '') AS host_url

            FROM mastertenant.tenants

            WHERE tenant_code = @tenant_code;

        ";



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    companySql,

                    new { tenant_code }

                );



                var client = _httpClientFactory.CreateClient("ReportServer");



                if (requestguid.HasValue)

                {

                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Patient-wise (single patient worklist) ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string billSql = @"

                SELECT

                    COALESCE(cm.custcode, '')                                    AS PatientId,

                    COALESCE(lrm.requestsno::text)                               AS BillNo,

                    lrm.requestsnoprint::text                                    AS RequestSnoPrint,

                    lrm.requestdatetime::timestamp                               AS BillDate,



                    COALESCE(lrm.name,    '')                                    AS PatientName,

                    CONCAT(

                        COALESCE(lrm.ageyears,  '0'), ' Y ',

                        COALESCE(lrm.agemonths, '0'), ' M'

                    )                                                            AS Age,

                    COALESCE(lrm.mobileno, '')                                   AS CusMobileNo,

                    COALESCE(cm.careof, '')                                      AS CareOf,

                    COALESCE(lrm.gender,  '')                                    AS Gender,

                    COALESCE(lrm.address, '')                                    AS PatientAddress,

                    COALESCE(dm.name,     '')                                    AS DoctorName,



                    COALESCE(lrm.onlinecode,     '')                             AS OnlineCode,

                    COALESCE(lrm.onlinepassword, '')                             AS Password,



                    COALESCE(um.name, '')                                        AS CreatedBy,

                    COALESCE(lrm.entereddate, lrm.requestdatetime)::timestamp    AS CreatedTime,



                    COALESCE(lrm.requestamount, 0)::numeric                      AS TotalAmount,



                    COALESCE(

                        COALESCE(lrm.discountamount,   0)

                        + COALESCE(lrm.ourdiscount,    0)

                        + COALESCE(lrm.specialdiscount, 0),

                    0)::numeric                                                  AS DiscountAmount,

                    COALESCE(

                        COALESCE(lrm.requestamount, 0)

                        - COALESCE(lrm.discountamount,   0)

                        - COALESCE(lrm.ourdiscount,    0)

                        - COALESCE(lrm.specialdiscount, 0),

                    0)::numeric                                                  AS NetAmount,



                    COALESCE(

                        COALESCE(lrm.paidamount,       0),

                    0)::numeric                                                  AS ReceivedAmount,



                    COALESCE(

                        COALESCE(lrm.requestamount,      0)

                        - COALESCE(lrm.discountamount,   0)

                        - COALESCE(lrm.ourdiscount,    0)

                        - COALESCE(lrm.specialdiscount,  0)

                        - COALESCE(lrm.paidamount,       0)

                        - 0

                        - 0,

                    0)::numeric AS BalanceAmount,



                    lrm.tenant_code                                              AS TenantId



                FROM lab_request_master lrm



                LEFT JOIN customerdb.customer_master cm ON cm.custid     = lrm.custid

                LEFT JOIN doctor_master              dm ON dm.dcode       = lrm.dcode

                LEFT JOIN mastertenant.user_master                um ON um.user_code   = lrm.usercode



                WHERE lrm.requestguid = @requestguid

                  AND lrm.tenant_code = @tenant_code;

            ";



                    var bill = await db.QueryFirstOrDefaultAsync<CashBillModel>(

                        billSql,

                        new { requestguid = requestguid.Value.ToString(), tenant_code }

                    );



                    if (bill == null)

                        throw new Exception($"Worklist details not found for requestguid={requestguid}");



                    bill.BillDate = AppTimeZoneHelper.ToLocalTimeSafe(bill.BillDate);
                    bill.CreatedTime = AppTimeZoneHelper.ToLocalTimeSafe(bill.CreatedTime);
                    bill.LabName = companyInfo?.legal_name ?? string.Empty;

                    bill.Address = companyInfo?.address_line1 ?? string.Empty;

                    bill.MobileNo = companyInfo?.contact_number ?? string.Empty;

                    bill.ContactNo = companyInfo?.contact_number ?? string.Empty;

                    bill.Email = companyInfo?.contact_email ?? string.Empty;

                    bill.Website = companyInfo?.host_url ?? string.Empty;

                    bill.HelplineNo = companyInfo?.contact_number ?? string.Empty;



                    string itemSql = @"

                SELECT

                    ROW_NUMBER() OVER (ORDER BY lrd.testsno) AS SNo,

                    lrd.tcode AS TCode,

                    COALESCE(tm.name, '') AS TestName,

                    COALESCE(lrd.testamount, 0)::numeric AS Amount,

                    COALESCE(gm.name, '') AS GroupName

                FROM lab_request_details lrd

                LEFT JOIN test_master tm ON tm.tcode = lrd.tcode

                LEFT JOIN group_master gm ON gm.gcode = tm.gcode

                WHERE lrd.requestguid = @requestguid

                  AND lrd.tenant_code = @tenant_code

                ORDER BY lrd.testsno;

            ";



                    bill.Items = (

                        await db.QueryAsync<CashBillItemModel>(

                            itemSql,

                            new { requestguid = requestguid.Value.ToString(), tenant_code }

                        )

                    ).GroupBy(i => i.TCode)

                     .Select((g, index) => {

                         var firstItem = g.First();

                         firstItem.SNo = index + 1;

                         return firstItem;

                     })

                     .ToList();



                    // Query sub-parameters

                    string subParamsSql = @"

                SELECT DISTINCT

                    COALESCE(parent_trm.tcode, trm.fromtcode) AS ParentTCode,

                    COALESCE(trm.col2, tm.name) AS SubTestName,

                    trm.slno

                FROM test_result_master trm

                INNER JOIN test_master tm ON tm.tcode = trm.tcode

                LEFT JOIN test_result_master parent_trm ON parent_trm.testresultid = trm.fromtestresultid AND parent_trm.tenant_code = @tenant_code

                WHERE (

                    trm.fromtcode IN (

                        SELECT DISTINCT lrd2.tcode

                        FROM lab_request_details lrd2

                        WHERE lrd2.tenant_code = @tenant_code

                          AND lrd2.requestguid = @requestguid

                    )

                    OR

                    trm.fromtestresultid IN (

                        SELECT DISTINCT parent_trm2.testresultid

                        FROM lab_request_details lrd2

                        INNER JOIN test_result_master parent_trm2 ON parent_trm2.tcode = lrd2.tcode AND parent_trm2.tenant_code = @tenant_code

                        WHERE lrd2.tenant_code = @tenant_code

                          AND lrd2.requestguid = @requestguid

                    )

                )

                AND trm.tenant_code = @tenant_code

                ORDER BY ParentTCode, trm.slno;

            ";



                    var subParams = (await db.QueryAsync<dynamic>(

                        subParamsSql,

                        new { requestguid = requestguid.Value.ToString(), tenant_code }

                    )).ToList();



                    foreach (var item in bill.Items)

                    {

                        item.SubParameters = subParams

                            .Where(sp => (int)sp.parenttcode == item.TCode)

                            .Select(sp => (string)sp.subtestname)

                            .Distinct()

                            .ToList();

                    }



                    var json = JsonSerializer.Serialize(bill);

                    var content = new StringContent(json, Encoding.UTF8, "application/json");



                    var response = await client.PostAsync("/api/billreceipt/getworklist", content);



                    if (!response.IsSuccessStatusCode)

                    {

                        var error = await response.Content.ReadAsStringAsync();

                        throw new Exception($"Report server error {response.StatusCode}: {error}");

                    }



                    return await response.Content.ReadAsStringAsync();

                }

                else if (fromdate.HasValue && todate.HasValue)

                {

                    // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Department-wise / Multi-patient Worklist ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

                    string billsSql = @"

                SELECT DISTINCT

                    lrm.requestguid                                              AS requestguid,

                    COALESCE(cm.custcode, '')                                    AS PatientId,

                    COALESCE(lrm.requestsno::text)                               AS BillNo,

                    lrm.requestsnoprint::text                                    AS RequestSnoPrint,

                    lrm.requestdatetime::timestamp                               AS BillDate,



                    COALESCE(lrm.name,    '')                                    AS PatientName,

                    CONCAT(

                        COALESCE(lrm.ageyears,  '0'), ' Y ',

                        COALESCE(lrm.agemonths, '0'), ' M'

                    )                                                            AS Age,

                    COALESCE(lrm.mobileno, '')                                   AS CusMobileNo,

                    COALESCE(cm.careof, '')                                      AS CareOf,

                    COALESCE(lrm.gender,  '')                                    AS Gender,

                    COALESCE(lrm.address, '')                                    AS PatientAddress,

                    COALESCE(dm.name,     '')                                    AS DoctorName,



                    COALESCE(lrm.onlinecode,     '')                             AS OnlineCode,

                    COALESCE(lrm.onlinepassword, '')                             AS Password,



                    COALESCE(um.name, '')                                        AS CreatedBy,

                    COALESCE(lrm.entereddate, lrm.requestdatetime)::timestamp    AS CreatedTime,



                    COALESCE(lrm.requestamount, 0)::numeric                      AS TotalAmount,

                    COALESCE(

                        COALESCE(lrm.discountamount,   0)

                        + COALESCE(lrm.ourdiscount,    0)

                        + COALESCE(lrm.specialdiscount, 0),

                    0)::numeric                                                  AS DiscountAmount,

                    COALESCE(

                        COALESCE(lrm.requestamount, 0)

                        - COALESCE(lrm.discountamount,   0)

                        - COALESCE(lrm.ourdiscount,    0)

                        - COALESCE(lrm.specialdiscount, 0),

                    0)::numeric                                                  AS NetAmount,

                    COALESCE(

                        COALESCE(lrm.paidamount,       0),

                    0)::numeric                                                  AS ReceivedAmount,

                    COALESCE(

                        COALESCE(lrm.requestamount,      0)

                        - COALESCE(lrm.discountamount,   0)

                        - COALESCE(lrm.ourdiscount,    0)

                        - COALESCE(lrm.specialdiscount,  0)

                        - COALESCE(lrm.paidamount,       0)

                        - 0

                        - 0,

                    0)::numeric                                                  AS BalanceAmount,



                    lrm.tenant_code                                              AS TenantId



                FROM lab_request_master lrm

                INNER JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid

                INNER JOIN test_master tm ON tm.tcode = lrd.tcode

                LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid

                LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode 

                LEFT JOIN mastertenant.user_master um ON um.user_code = lrm.usercode



                WHERE lrm.tenant_code = @tenant_code

                  AND COALESCE(lrm.deleted, false) = false

                  AND lrm.requestdatetime >= @fromUtc
                  AND lrm.requestdatetime < @toUtc
                  AND (@gcode IS NULL OR @gcode = '' OR @gcode = '0' OR tm.gcode::text = @gcode);

            ";



                    var billsWithGuids = (await db.QueryAsync<dynamic>(

                        billsSql,

                        new { fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Value.Date), toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Value.Date.AddDays(1)), gcode, tenant_code }

                    )).Select(b => new {

                        Bill = new CashBillModel

                        {

                            TenantId = b.tenantid,

                            BillNo = b.billno,

                            RequestSnoPrint = b.requestsnoprint,

                            BillDate = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)b.billdate),

                            PatientName = b.patientname,

                            PatientId = b.patientid,

                            Age = b.age,

                            Gender = b.gender,

                            PatientAddress = b.patientaddress,

                            CusMobileNo = b.cusmobileno,

                            CareOf = b.careof,

                            DoctorName = b.doctorname,

                            OnlineCode = b.onlinecode,

                            Password = b.password,

                            CreatedBy = b.createdby,

                            CreatedTime = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)b.createdtime),

                            TotalAmount = b.totalamount ?? 0,

                            DiscountAmount = b.discountamount ?? 0,

                            NetAmount = b.netamount ?? 0,

                            ReceivedAmount = b.receivedamount ?? 0,

                            BalanceAmount = b.balanceamount ?? 0,



                            LabName = companyInfo?.legal_name ?? string.Empty,

                            Address = companyInfo?.address_line1 ?? string.Empty,

                            MobileNo = companyInfo?.contact_number ?? string.Empty,

                            ContactNo = companyInfo?.contact_number ?? string.Empty,

                            Email = companyInfo?.contact_email ?? string.Empty,

                            Website = companyInfo?.host_url ?? string.Empty,

                            HelplineNo = companyInfo?.contact_number ?? string.Empty

                        },

                        RequestGUID = (string)b.requestguid

                    }).ToList();



                    // Details query

                    string itemsSql = @"

                SELECT

                    lrd.requestguid                                 AS RequestGUID,

                    lrd.tcode                                       AS TCode,

                    COALESCE(tm.name, '')                           AS TestName,

                    COALESCE(lrd.testamount, 0)::numeric            AS Amount,

                    COALESCE(gm.name, '')                           AS GroupName

                FROM lab_request_details lrd

                INNER JOIN test_master tm ON tm.tcode = lrd.tcode

                LEFT JOIN group_master gm ON gm.gcode = tm.gcode

                WHERE lrd.tenant_code = @tenant_code

                  AND lrd.requestguid IN (

                      SELECT lrm2.requestguid

                      FROM lab_request_master lrm2

                      WHERE lrm2.tenant_code = @tenant_code

                        AND COALESCE(lrm2.deleted, false) = false

                        AND lrm2.requestdatetime >= @fromdate

                        AND lrm2.requestdatetime < @todate + INTERVAL '1 day'

                  )

                  AND (@gcode IS NULL OR @gcode = '' OR @gcode = '0' OR tm.gcode::text = @gcode)

                ORDER BY lrd.requestguid, lrd.testsno;

            ";



                    var items = (await db.QueryAsync<dynamic>(

                        itemsSql,

                        new { fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Value.Date), toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Value.Date.AddDays(1)), gcode, tenant_code }

                    )).ToList();



                    // Query sub-parameters for multi-patient

                    string multiSubParamsSql = @"

                SELECT DISTINCT

                    COALESCE(parent_trm.tcode, trm.fromtcode) AS ParentTCode,

                    COALESCE(trm.col2, tm.name) AS SubTestName,

                    trm.slno

                FROM test_result_master trm

                INNER JOIN test_master tm ON tm.tcode = trm.tcode

                LEFT JOIN test_result_master parent_trm ON parent_trm.testresultid = trm.fromtestresultid AND parent_trm.tenant_code = @tenant_code

                WHERE (

                    trm.fromtcode IN (

                        SELECT DISTINCT lrd2.tcode

                        FROM lab_request_details lrd2

                        INNER JOIN lab_request_master lrm2 ON lrm2.requestguid = lrd2.requestguid

                        INNER JOIN test_master tm2 ON tm2.tcode = lrd2.tcode

                        WHERE lrd2.tenant_code = @tenant_code

                          AND COALESCE(lrm2.deleted, false) = false

                          AND lrm2.requestdatetime >= @fromdate

                          AND lrm2.requestdatetime < @todate + INTERVAL '1 day'

                          AND (@gcode IS NULL OR @gcode = '' OR @gcode = '0' OR tm2.gcode::text = @gcode)

                    )

                    OR

                    trm.fromtestresultid IN (

                        SELECT DISTINCT parent_trm2.testresultid

                        FROM lab_request_details lrd2

                        INNER JOIN lab_request_master lrm2 ON lrm2.requestguid = lrd2.requestguid

                        INNER JOIN test_result_master parent_trm2 ON parent_trm2.tcode = lrd2.tcode AND parent_trm2.tenant_code = @tenant_code

                        INNER JOIN test_master tm2 ON tm2.tcode = lrd2.tcode

                        WHERE lrd2.tenant_code = @tenant_code

                          AND COALESCE(lrm2.deleted, false) = false

                          AND lrm2.requestdatetime >= @fromdate

                          AND lrm2.requestdatetime < @todate + INTERVAL '1 day'

                          AND (@gcode IS NULL OR @gcode = '' OR @gcode = '0' OR tm2.gcode::text = @gcode)

                    )

                )

                AND trm.tenant_code = @tenant_code

                ORDER BY ParentTCode, trm.slno;

            ";



                    var multiSubParams = (await db.QueryAsync<dynamic>(

                        multiSubParamsSql,

                        new { fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Value.Date), toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Value.Date.AddDays(1)), gcode, tenant_code }

                    )).ToList();



                    foreach (var item in billsWithGuids)

                    {

                        var uniqueBillItems = items

                            .Where(i => (string)i.requestguid == item.RequestGUID)

                            .GroupBy(i => (int)i.tcode)

                            .Select(g => g.First())

                            .ToList();



                        item.Bill.Items = uniqueBillItems

                            .Select((i, index) => {

                                var tcode = (int)i.tcode;

                                return new CashBillItemModel

                                {

                                    SNo = index + 1,

                                    TCode = tcode,

                                    TestName = i.testname,

                                    Amount = i.amount ?? 0,

                                    GroupName = i.groupname,

                                    SubParameters = multiSubParams

                                        .Where(sp => (int)sp.parenttcode == tcode)

                                        .Select(sp => (string)sp.subtestname)

                                        .Distinct()

                                        .ToList()

                                };

                            }).ToList();

                    }



                    var bills = billsWithGuids.Select(x => x.Bill).ToList();



                    // Build WorklistRequestModel

                    var request = new WorklistRequestModel

                    {

                        Bills = bills,

                        GroupBy = "Department",

                        DateRangeText = fromdate.Value.Date == todate.Value.Date

                            ? $"{fromdate.Value:dd/MM/yyyy}"

                            : $"{fromdate.Value:dd/MM/yyyy} - {todate.Value:dd/MM/yyyy}",

                        LabName = companyInfo?.legal_name ?? string.Empty,

                        Address = companyInfo?.address_line1 ?? string.Empty,

                        MobileNo = companyInfo?.contact_number ?? string.Empty,

                        Email = companyInfo?.contact_email ?? string.Empty

                    };



                    // POST to ReportingServer GetMultiWorklist

                    var json = JsonSerializer.Serialize(request);

                    var content = new StringContent(json, Encoding.UTF8, "application/json");



                    var response = await client.PostAsync("/api/billreceipt/getmultiworklist", content);



                    if (!response.IsSuccessStatusCode)

                    {

                        var error = await response.Content.ReadAsStringAsync();

                        throw new Exception($"Report server error {response.StatusCode}: {error}");

                    }



                    return await response.Content.ReadAsStringAsync();

                }

                else

                {

                    throw new ArgumentException("Either requestguid or both fromdate and todate must be specified.");

                }

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.WorklistPDF: {ex.Message}");

                throw;

            }

        }



        public async Task<string?> GetCultureReportAsync(Guid requestguid, string tenant_code, bool? isletterhead, string? timezone = null, string? paper_size = null, string? orientation = null)

        {

            using var db = new NpgsqlConnection(_conn);



            static string? CombineGramStaining(string? gramStain, string? pusCells)

            {

                if (string.IsNullOrWhiteSpace(gramStain) && string.IsNullOrWhiteSpace(pusCells))

                    return null;

                if (string.IsNullOrWhiteSpace(gramStain))

                    return pusCells;

                if (string.IsNullOrWhiteSpace(pusCells))

                    return gramStain;

                return $"{pusCells}, {gramStain}";

            }



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 1: Patient + Request header ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var header = await db.QueryFirstOrDefaultAsync<dynamic>(@"

        SELECT

            lrm.requestsno                                          AS sid,

            cm.custcode                                             AS patid,

            lrm.name                                               AS patientname,

            COALESCE(lrm.ageyears::text, '0') || ' Yrs'            AS age,

            lrm.gender                                             AS gender,

            dm.name                                                AS doctorname,

            CASE WHEN lrm.dcode IS NULL THEN 'SELF'

                 ELSE dm.name END                                  AS refby,

            lrm.requestdatetime                                    AS receivedon,

            lrm.requestsnoprint                                    AS barcode

        FROM lab_request_master lrm

        LEFT JOIN customerdb.customer_master cm

               ON cm.custid      = lrm.custid

        LEFT JOIN doctor_master dm

               ON dm.dcode       = lrm.dcode

              AND dm.tenant_code = lrm.tenant_code

        WHERE lrm.requestguid = @requestguid

          AND lrm.tenant_code = @tenant_code

          AND lrm.deleted     = false

        LIMIT 1",

                new { requestguid = requestguid.ToString(), tenant_code });



            if (header == null) return null;



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 2: All culture masters for this request ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var cultureMasters = (await db.QueryAsync<dynamic>(@"

        SELECT

            lcm.resultcultureguid::text AS resultcultureguid,

            lcm.isgrowth,

            lcm.reportingmethod,

            lcm.sample                  AS specimen,

            lcm.growthgrade,

            lcm.samplereceiveddate,

            lcm.culturereporteddate,

            lcm.smearafb,

            lcm.puscells,

            lcm.gramsstaining,

            lcm.diagnosis,

            lcm.organismsgrown,

            lcm.organismsgrownb,

            lcm.organismsgrownc,

            lcm.isisolationa,

            lcm.isisolationb,

            lcm.isisolationc,

            lcm.colonycount,

            lcm.colonycountb,

            lcm.colonycountc,

            lcm.comments,

            lcm.commentsa,

            lcm.commentsb,

            lcm.commentsc,

            lcm.reportstatus,

            lcm.isauthorized,

            COALESCE(tm.name,  tm2.name)  AS testname,

            COALESCE(gm.name,  gm2.name)  AS department,

            au.name                       AS signaturedoctorname,

            NULL::text                    AS signaturedoctordesignation,

            -- ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Return as TEXT (MinIO path), NOT bytea

            au.signature_image::text      AS signatureimagepath

        FROM lab_culture_master lcm

        LEFT JOIN LATERAL (

            SELECT tcode FROM lab_culture_details

            WHERE  resultcultureguid = lcm.resultcultureguid

              AND  tenant_code       = lcm.tenant_code

            LIMIT  1

        ) lcd ON true

        LEFT JOIN test_master  tm  ON tm.tcode  = lcd.tcode

        LEFT JOIN group_master gm  ON gm.gcode  = tm.gcode

        LEFT JOIN LATERAL (

            SELECT lrd.tcode

            FROM lab_request_details lrd

            WHERE lrd.requestguid = lcm.requestguid

              AND lrd.tenant_code = lcm.tenant_code

              AND lrd.tcode IN (

                  SELECT tcode FROM lab_culture_details

                  WHERE resultcultureguid = lcm.resultcultureguid

                    AND tenant_code       = lcm.tenant_code

              )

            LIMIT 1

        ) lrd2 ON true

        LEFT JOIN test_master  tm2 ON tm2.tcode = lrd2.tcode

        LEFT JOIN group_master gm2 ON gm2.gcode = tm2.gcode

        LEFT JOIN mastertenant.user_master au

               ON au.user_code = lcm.resultauthorizedby

        WHERE lcm.requestguid = @requestguid

          AND lcm.tenant_code = @tenant_code

          AND (lcm.deleted IS NULL OR lcm.deleted = false)

        ORDER BY COALESCE(tm.orderno, tm2.orderno)",

                new { requestguid = requestguid.ToString(), tenant_code })).ToList();



            if (cultureMasters.Count == 0) return null;



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 3: Collect all unique signature MinIO paths & batch-fetch ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var allSignaturePaths = cultureMasters

                .Select(cm => (string?)GetDynVal(cm, "signatureimagepath"))

                .Distinct(StringComparer.OrdinalIgnoreCase);



            var imageCache = await BuildImageCacheAsync(allSignaturePaths);



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 4: Build Tests list ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var tests = new List<CultureTestItemModel>();



            foreach (var cm in cultureMasters)

            {

                var rcGuidStr = (string?)GetDynVal(cm, "resultcultureguid");

                if (string.IsNullOrWhiteSpace(rcGuidStr)) continue;

                var rcGuid = Guid.Parse(rcGuidStr);



                var isGrowth = (bool?)GetDynVal(cm, "isgrowth") ?? false;

                var isIsoA = (bool?)GetDynVal(cm, "isisolationa") ?? false;

                var isIsoB = (bool?)GetDynVal(cm, "isisolationb") ?? false;

                var isIsoC = (bool?)GetDynVal(cm, "isisolationc") ?? false;

                var orgA = (string?)GetDynVal(cm, "organismsgrown");

                var orgB = (string?)GetDynVal(cm, "organismsgrownb");

                var orgC = (string?)GetDynVal(cm, "organismsgrownc");



                var organisms = new List<OrganismModel>();



                if (isGrowth)

                {

                    List<dynamic> isoRows;

                    try

                    {

                        isoRows = (await db.QueryAsync<dynamic>(@"

                            SELECT

                                lci.columnname,

                                lci.isolation_a,

                                lci.isolation_b,

                                lci.isolation_c,

                                lci.diskcontenta,

                                lci.diskcontentb,

                                lci.diskcontentc,

                                lci.mma1,

                                lci.mma2,

                                lci.mma3,

                                lci.actualsno,

                                lci.sno

                            FROM lab_culture_isolation lci

                            WHERE lci.resultcultureguid = @rcGuid

                              AND lci.tenant_code       = @tenant_code

                              AND lci.columnname        IS NOT NULL

                            ORDER BY lci.actualsno, lci.sno",

                            new { rcGuid, tenant_code })).ToList();

                    }

                    catch (Exception ex)

                    {

                        Console.WriteLine($"Warning: lab_culture_isolation query failed: {ex.Message}. Falling back to empty isolation list.");

                        isoRows = new List<dynamic>();

                    }



                    if (isIsoA && !string.IsNullOrWhiteSpace(orgA))

                    {

                        var rowsA = isoRows

                            .Where(r => !string.IsNullOrWhiteSpace((string?)GetDynVal(r, "isolation_a")))

                            .ToList();

                        organisms.Add(BuildOrganism(

                            orgA,

                            (string?)GetDynVal(cm, "colonycount"),

                            (string?)GetDynVal(cm, "commentsa"),

                            rowsA, "isolation_a", "diskcontenta", "mma1"));

                    }



                    if (isIsoB && !string.IsNullOrWhiteSpace(orgB))

                    {

                        var rowsB = isoRows

                            .Where(r => !string.IsNullOrWhiteSpace((string?)GetDynVal(r, "isolation_b")))

                            .ToList();

                        organisms.Add(BuildOrganism(

                            orgB,

                            (string?)GetDynVal(cm, "colonycountb"),

                            (string?)GetDynVal(cm, "commentsb"),

                            rowsB, "isolation_b", "diskcontentb", "mma2"));

                    }



                    if (isIsoC && !string.IsNullOrWhiteSpace(orgC))

                    {

                        var rowsC = isoRows

                            .Where(r => !string.IsNullOrWhiteSpace((string?)GetDynVal(r, "isolation_c")))

                            .ToList();

                        organisms.Add(BuildOrganism(

                            orgC,

                            (string?)GetDynVal(cm, "colonycountc"),

                            (string?)GetDynVal(cm, "commentsc"),

                            rowsC, "isolation_c", "diskcontentc", "mma3"));

                    }

                }



                tests.Add(new CultureTestItemModel

                {

                    Department = (string?)GetDynVal(cm, "department") ?? "Microbiology",

                    ReportType = (string?)GetDynVal(cm, "reportstatus") ?? "Final Report",

                    TestName = (string?)GetDynVal(cm, "testname") ?? "",

                    Specimen = (string?)GetDynVal(cm, "specimen"),

                    ReportingMethod = (string?)GetDynVal(cm, "reportingmethod") ?? "",

                    GramStaining = CombineGramStaining((string?)GetDynVal(cm, "gramsstaining"), (string?)GetDynVal(cm, "puscells")),

                    PusCells = (string?)GetDynVal(cm, "puscells"),

                    Diagnosis = (string?)GetDynVal(cm, "diagnosis") ?? "",

                    Interpretation = BuildInterpretation(cm),

                    Organisms = organisms

                });

            }



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 5: Resolve signature for last authorized record ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var lastAuth = cultureMasters

                               .LastOrDefault(x => (bool?)GetDynVal(x, "isauthorized") == true)

                           ?? cultureMasters.Last();



            var signaturePath = (string?)GetDynVal(lastAuth, "signatureimagepath");

            var signatureBytes = GetImage(signaturePath, imageCache);



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 6: Company info ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var res = await db.QueryFirstOrDefaultAsync<Tenant>(

                @"SELECT legal_name, address_line1, contact_number, contact_email

          FROM mastertenant.tenants

          WHERE tenant_code = @tenant_code",

                new { tenant_code }

            );



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 7: Assemble final DTO ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var headerDict = (IDictionary<string, object>)header;

            var firstCulture = (IDictionary<string, object>)cultureMasters.First();



            static DateTime? SafeDate(IDictionary<string, object> d, string key)

            {

                if (!d.TryGetValue(key, out var v)) return null;

                if (v is DateTime dt) return dt;

                if (v is DateTimeOffset dto) return dto.DateTime;

                if (v != null && DateTime.TryParse(v.ToString(), out var parsed)) return parsed;

                return null;

            }



            var results = new CultureReportDto

            {

                TenantId = tenant_code,

                logo = null,

                headerimage = null,

                footerimage = null,

                isletterhead = isletterhead ?? false,



                LabName = res?.legal_name ?? string.Empty,

                Address = res?.address_line1 ?? string.Empty,

                MobileNo = res?.contact_number ?? string.Empty,

                Email = res?.contact_email ?? string.Empty,



                SID = headerDict.TryGetValue("sid", out var sid) ? sid?.ToString() ?? "" : "",

                PatId = headerDict.TryGetValue("patid", out var pid) ? pid?.ToString() ?? "" : "",

                PatientName = headerDict.TryGetValue("patientname", out var pn) ? pn?.ToString() ?? "" : "",

                Age = headerDict.TryGetValue("age", out var age) ? age?.ToString() ?? "" : "",

                Gender = headerDict.TryGetValue("gender", out var gen) ? gen?.ToString() ?? "" : "",

                DoctorName = headerDict.TryGetValue("doctorname", out var dn) ? dn?.ToString() : null,

                RefBy = headerDict.TryGetValue("refby", out var rb) ? rb?.ToString() ?? "SELF" : "SELF",



                CollectedOn = AppTimeZoneHelper.ToLocalTimeSafe(SafeDate(firstCulture, "samplereceiveddate")) ?? AppTimeZoneHelper.ToLocalTimeSafe(DateTime.UtcNow),
                ReceivedOn = AppTimeZoneHelper.ToLocalTimeSafe(SafeDate(headerDict, "receivedon")) ?? AppTimeZoneHelper.ToLocalTimeSafe(DateTime.UtcNow),
                ReportedOn = AppTimeZoneHelper.ToLocalTimeSafe(GetDynVal(lastAuth, "culturereporteddate") is DateTime repDt ? repDt : DateTime.UtcNow),

                Barcode = headerDict.TryGetValue("barcode", out var bc) ? bc?.ToString() ?? "" : "",



                GramStaining = CombineGramStaining(

                    firstCulture.TryGetValue("gramsstaining", out var gs) ? gs?.ToString() : null,

                    firstCulture.TryGetValue("puscells", out var pc) ? pc?.ToString() : null),

                PusCells = firstCulture.TryGetValue("puscells", out var pc2) ? pc2?.ToString() : null,



                Tests = tests,



                SignatureImage = signatureBytes,

                SignatureDoctorName = (string?)GetDynVal(lastAuth, "signaturedoctorname"),

                SignatureDoctorDesignation = (string?)GetDynVal(lastAuth, "signaturedoctordesignation"),

                paper_size = !string.IsNullOrWhiteSpace(paper_size) ? paper_size : "A4",

                orientation = !string.IsNullOrWhiteSpace(orientation) ? orientation : "Portrait"

            };



            // ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ Step 8: POST to report server ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬ÃƒÂ¢Ã¢â‚¬ÂÃ¢â€šÂ¬

            var json = JsonSerializer.Serialize(results);

            var content = new StringContent(json, Encoding.UTF8, "application/json");



            var response = await client.PostAsync("/api/culture/getculturereport", content);



            if (!response.IsSuccessStatusCode)

            {

                var error = await response.Content.ReadAsStringAsync();

                throw new Exception($"Report server error {response.StatusCode}: {error}");

            }



            return await response.Content.ReadAsStringAsync();

        }



        private static OrganismModel BuildOrganism(

            string? name,

            string? colonyCount,

            string? comments,

            IList<dynamic> isoRows,

            string isolationCol,

            string diskCol,

            string micCol)

        {

            var antibiotics = isoRows

                .Where(r => !string.IsNullOrWhiteSpace((string?)GetDynVal(r, "columnname")))

                .Select(r => new AntibioticSensitivityModel

                {

                    AntibioticName = (string?)GetDynVal(r, "columnname"),

                    Result = (string?)GetDynVal(r, isolationCol),

                    Disk = GetDynVal(r, diskCol)?.ToString(),

                    MIC = GetDynVal(r, micCol)?.ToString()

                })

                .ToList();



            return new OrganismModel

            {

                OrganismName = name,

                ColonyCount = colonyCount,

                Comments = comments,

                Antibiotics = antibiotics

            };

        }



        private static string BuildInterpretation(dynamic cm)

        {

            var parts = new List<string>();



            var puscells = GetDynVal(cm, "puscells")?.ToString();

            var gramsstaining = GetDynVal(cm, "gramsstaining")?.ToString();

            var smearafb = GetDynVal(cm, "smearafb")?.ToString();

            var comments = GetDynVal(cm, "comments")?.ToString();



            if (!string.IsNullOrWhiteSpace(puscells)) parts.Add($"Pus Cells: {puscells}");

            if (!string.IsNullOrWhiteSpace(gramsstaining)) parts.Add($"Gram Staining: {gramsstaining}");

            if (!string.IsNullOrWhiteSpace(smearafb)) parts.Add($"Smear AFB: {smearafb}");

            if (!string.IsNullOrWhiteSpace(comments)) parts.Add(comments);



            return string.Join(". ", parts);

        }



        private static object? GetDynVal(dynamic obj, string prop)

        {

            if (obj == null) return null;

            try

            {

                var dict = (IDictionary<string, object>)obj;

                return dict.TryGetValue(prop, out var val) ? val : null;

            }

            catch { return null; }

        }



        private async Task<byte[]?> FetchImageBytesAsync(string? minioKey)

        {

            if (string.IsNullOrWhiteSpace(minioKey)) return null;



            try

            {

                var result = await _s3Service.DownloadAsync(minioKey);



                if (result == null) return null;



                return result.Value.Data;

            }

            catch (Exception ex)

            {

                Console.WriteLine($"[ReportClass] Image fetch failed for '{minioKey}': {ex.Message}");

                return null;

            }

        }

        /// <summary>
        /// Loads the letterhead logo image.
        /// Priority:
        ///   1) lab_settings.logo_path  (tenant / branch specific)
        ///   2) tenants.logo_url        (legacy fallback)
        /// Returns null when neither path resolves to bytes.
        /// </summary>
        private async Task<byte[]?> LoadLogoImageAsync(
            string tenant_code,
            int? bh_code = null,
            LabSettingModel.lab_settings? existingConfig = null,
            IDbConnection? existingDb = null)
        {
            IDbConnection? db = existingDb;
            bool ownsDb = false;
            try
            {
                if (db == null)
                {
                    db = new NpgsqlConnection(_conn);
                    ownsDb = true;
                }

                // Resolve lab_settings when caller didn't pass it
                LabSettingModel.lab_settings? lsConfig = existingConfig;
                if (lsConfig == null)
                {
                    const string lsSql = @"
                SELECT * FROM lab_settings
                WHERE (LOWER(tenant_code) = LOWER(@tenant_code) OR tenant_code IS NULL)
                  AND COALESCE(deleted, false) = false
                  AND (@bh_code = 0 OR bh_code = @bh_code OR bh_code = 0 OR bh_code IS NULL)
                ORDER BY CASE WHEN bh_code = @bh_code AND @bh_code <> 0 THEN 1
                              WHEN bh_code = 0 THEN 2 ELSE 3 END,
                         lsid DESC
                LIMIT 1";

                    lsConfig = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(
                        lsSql, new { tenant_code, bh_code = bh_code ?? 0 });
                }

                // 1) Prefer lab_settings.logo_path
                if (lsConfig != null && !string.IsNullOrWhiteSpace(lsConfig.logo_path))
                {
                    try
                    {
                        var res = await _s3Service.DownloadAsync(lsConfig.logo_path);
                        if (res.HasValue && res.Value.Data != null && res.Value.Data.Length > 0)
                            return res.Value.Data;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[LoadLogoImageAsync] logo_path fetch failed: {ex.Message}");
                    }
                }

                // 2) Fallback to tenants.logo_url
                try
                {
                    var tenantLogoUrl = await db.QueryFirstOrDefaultAsync<string>(
                        "SELECT logo_url FROM mastertenant.tenants WHERE tenant_code = @tenant_code LIMIT 1",
                        new { tenant_code });

                    if (!string.IsNullOrWhiteSpace(tenantLogoUrl))
                    {
                        var res = await _s3Service.DownloadAsync(tenantLogoUrl);
                        if (res.HasValue && res.Value.Data != null && res.Value.Data.Length > 0)
                            return res.Value.Data;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[LoadLogoImageAsync] logo_url fallback failed: {ex.Message}");
                }

                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[LoadLogoImageAsync] {ex.Message}");
                return null;
            }
            finally
            {
                if (ownsDb && db != null) db.Dispose();
            }
        }

        private async Task<Dictionary<string, byte[]>> BuildImageCacheAsync(

            IEnumerable<string?> paths)

        {

            var unique = paths

                .Where(p => !string.IsNullOrWhiteSpace(p))

                .Select(p => p!)

                .Distinct(StringComparer.OrdinalIgnoreCase)

                .ToList();



            var cache = new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);



            await Task.WhenAll(unique.Select(async path =>

            {

                var bytes = await FetchImageBytesAsync(path);

                if (bytes != null)

                    cache[path] = bytes;

            }));



            return new Dictionary<string, byte[]>(cache, StringComparer.OrdinalIgnoreCase);

        }



        private static byte[]? GetImage(string? path, Dictionary<string, byte[]> cache)

            => string.IsNullOrWhiteSpace(path) ? null

               : cache.TryGetValue(path, out var b) ? b : null;



        private static DateTime? ToLocalReportTime(DateTime? dt, DateTime baseRef)
        {
            if (!dt.HasValue || dt.Value == DateTime.MinValue) return dt;
            return AppTimeZoneHelper.ToLocalTimeSafe(dt.Value);
        }



        private static RoutineReportModel MapRow(

RawReportRow r, Dictionary<string, byte[]> cache) => new()

{

TenantId = r.TenantId ?? "",

RequestSno = r.RequestSno,

RequestBarCode = string.IsNullOrWhiteSpace(r.RequestBarCode)

? GenerateBlankPng()

: GenerateBarcodePng(r.RequestBarCode),

RequestDateTime = ToLocalReportTime(r.RequestDateTime, DateTime.MinValue) ?? r.RequestDateTime,

RequestedDateTime = ToLocalReportTime(r.RequestedDateTime, DateTime.MinValue) ?? r.RequestedDateTime,

Name = r.Name ?? "",

Gender = r.Gender ?? "",

DateofBirth = r.DateofBirth ?? "",

AgeYears = r.AgeYears,

AgeMonths = r.AgeMonths,

AgeDays = r.AgeDays,

Address = r.Address ?? "",

MobileNo = r.MobileNo ?? "",

RequestAmount = r.RequestAmount,

Description = r.Description ?? "",

CustCode = r.CustCode ?? "",

Sample = r.Sample ?? "",

TestName = r.TestName ?? "",

GroupName = r.GroupName ?? "",

Doctor = r.Doctor ?? "",

Initial = r.Initial ?? "",

NameTitle = r.NameTitle ?? "",

Reference = r.Reference ?? "",

DoctorCode = r.DoctorCode ?? "",

EnteredResult = r.EnteredResult ?? "",

Reporting = r.Reporting ?? "",

CityName = r.CityName ?? "",

AreaPinCode = r.AreaPinCode ?? "",

AreaName = r.AreaName ?? "",

RequestGUID = r.RequestGUID ?? "",

TestSno = r.TestSno,

Col2 = r.Col2 ?? "",

Units = (!string.IsNullOrWhiteSpace(r.Units) ? r.Units : r.TRPUName) ?? "",

ResultSno = r.ResultSno,

CustomerImage = GetImage(r.CustomerImage, cache),

SignatureImage = GetImage(r.SignatureImage, cache),

ResultGUID = r.ResultGUID ?? "",

ValueType = r.ValueType ?? "",

TCode = r.TCode,

ResultDateTime = ToLocalReportTime(r.ResultDateTime, r.RequestDateTime),

ResultType = r.ResultType ?? "",

PrintInSeparatePage = r.PrintInSeparatePage,

TestOrderNo = r.TestOrderNo,

GroupOrderNo = r.GroupOrderNo,

RoomNo = r.RoomNo ?? "",

OPID = r.OPID ?? "",

IPID = (!string.IsNullOrWhiteSpace(r.IPID) && Guid.TryParse(r.IPID, out _) ? "" : (r.IPID ?? "")),

HospitalID = r.HospitalID ?? "",

Email = r.Email ?? "",

AlteredBHCode = r.AlteredBHCode ?? "",

CollectedDateTime = ToLocalReportTime(r.CollectedDateTime, r.RequestDateTime),

OnlineCode = r.OnlineCode ?? "",

ResultValueType = r.ResultValueType ?? "",

DefaultValue = r.DefaultValue ?? "",

SimpleNormalValues = r.SimpleNormalValues,

DetailedNormalValues = r.DetailedNormalValues,

RangeType = r.RangeType ?? "",

FromNormalValue = r.FromNormalValue,

ToNormalValue = r.ToNormalValue,

ConclusionForHigher = r.ConclusionForHigher ?? "",

ConclusionForLower = r.ConclusionForLower ?? "",

ConclusionForFixedText = r.ConclusionForFixedText ?? "",

PrintFixedTextConclusionInReport = r.PrintFixedTextConclusionInReport,

ShowAgedBased = r.ShowAgedBased,

ShowAlertOnHigherLower = r.ShowAlertOnHigherLower,

FooterMessage = r.FooterMessage ?? "",

TRPUName = r.TRPUName ?? "",

FixedValues = r.FixedValues ?? "",

DecimalPlaces = r.DecimalPlaces,

ReportingMethod = r.ReportingMethod ?? "",

TestResultID = r.TestResultID,

RequestSnoPrint = r.RequestSnoPrint ?? "",

PrintResultOnly = r.PrintResultOnly,

ResultNormal = r.ResultNormal,

ResultHigh = r.ResultHigh,

ResultLow = r.ResultLow,

IsInvestigationPartial = r.IsInvestigationPartial,

ResultSample = r.ResultSample ?? "",

DoctorFullName = r.DoctorFullName ?? "",

DCode = r.DCode,

FrontHospitalID = r.FrontHospitalID ?? "",

FrontHospitalPatientID = r.FrontHospitalPatientID ?? "",

IsAuthorized1 = r.IsAuthorized1,

DoctorTitle = r.DoctorTitle ?? "",

SecondDoctorName = r.SecondDoctorName ?? "",

SecondDCode = r.SecondDCode,

DefaultAuthorizeImage = GetImage(r.DefaultAuthorizeImage, cache),

DefaultAuthorizeName = r.DefaultAuthorizeName ?? "",

DefaultAuthorizeDesignation = r.DefaultAuthorizeDesignation ?? "",

NormalValues = r.NormalValues ?? "",

RowNum = r.RowNum,

MCCode = r.MCCode,

};



        private static AuthorizedUser MapAuth(

            RawAuthUser a, Dictionary<string, byte[]> cache) => new()

            {

                EnteredSign = GetImage(a.EnteredSign, cache) ?? GenerateBlankPng(),

                EnteredBy = a.EnteredBy ?? "",

                EnteredByDesignation = a.EnteredByDesignation ?? "",

                AuthorizedSign = GetImage(a.AuthorizedSign, cache) ?? GenerateBlankPng(),

                AuthorizedBy = a.AuthorizedBy ?? "",

                AuthorizedByDesignation = a.AuthorizedByDesignation ?? "",

                AuthorizedSign2 = GetImage(a.AuthorizedSign2, cache) ?? GenerateBlankPng(),

                AuthorizedBy2 = a.AuthorizedBy2 ?? "",

                AuthorizedByDesignation2 = a.AuthorizedByDesignation2 ?? "",

            };



        public async Task<(byte[]? HeaderImage, byte[]? FooterImage)> GetHeaderFooterImagesAsync(string tenant_code, int? bh_code, string segment = "lab")

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string sql = "SELECT header_path, header_image_path, footer_path, footer_image_path, hospital_header_path, hospital_footer_path, lab_header_path, lab_footer_path, pharmacy_header_path, pharmacy_footer_path FROM lab_settings WHERE tenant_code = @tenant_code AND deleted = false";

                if (bh_code.HasValue && bh_code.Value != 0)

                {

                    sql += " AND bh_code = @bh_code";

                }

                else

                {

                    sql += " AND (bh_code = 0 OR bh_code IS NULL)";

                }



                var row = await db.QueryFirstOrDefaultAsync<dynamic>(sql, new { tenant_code, bh_code });



                if (row == null && bh_code.HasValue && bh_code.Value != 0)

                {

                    string fallbackSql = "SELECT header_path, header_image_path, footer_path, footer_image_path, hospital_header_path, hospital_footer_path, lab_header_path, lab_footer_path, pharmacy_header_path, pharmacy_footer_path FROM lab_settings WHERE tenant_code = @tenant_code AND deleted = false AND (bh_code = 0 OR bh_code IS NULL)";

                    row = await db.QueryFirstOrDefaultAsync<dynamic>(fallbackSql, new { tenant_code });

                }



                if (row == null)

                    return (null, null);



                var dict = (IDictionary<string, object>)row;

                string? headerKey = null;
                string? footerKey = null;
                string seg = segment?.ToLowerInvariant() ?? "lab";
                if (seg == "hospital")
                {
                    headerKey = (dict.TryGetValue("hospital_header_path", out var hhp) && hhp != null && !string.IsNullOrWhiteSpace(hhp.ToString())) ? hhp.ToString() : null;
                    footerKey = (dict.TryGetValue("hospital_footer_path", out var hfp) && hfp != null && !string.IsNullOrWhiteSpace(hfp.ToString())) ? hfp.ToString() : null;
                }
                else if (seg == "pharmacy")
                {
                    headerKey = (dict.TryGetValue("pharmacy_header_path", out var php) && php != null && !string.IsNullOrWhiteSpace(php.ToString())) ? php.ToString() : null;
                    footerKey = (dict.TryGetValue("pharmacy_footer_path", out var pfp) && pfp != null && !string.IsNullOrWhiteSpace(pfp.ToString())) ? pfp.ToString() : null;
                }
                else
                {
                    headerKey = (dict.TryGetValue("lab_header_path", out var lhp) && lhp != null && !string.IsNullOrWhiteSpace(lhp.ToString())) ? lhp.ToString() : null;
                    footerKey = (dict.TryGetValue("lab_footer_path", out var lfp) && lfp != null && !string.IsNullOrWhiteSpace(lfp.ToString())) ? lfp.ToString() : null;
                }

                if (string.IsNullOrWhiteSpace(headerKey))
                {
                    headerKey = (dict.TryGetValue("header_path", out var hp) && hp != null) ? hp.ToString() : (dict.TryGetValue("header_image_path", out var hip) && hip != null ? hip.ToString() : null);
                }
                if (string.IsNullOrWhiteSpace(footerKey))
                {
                    footerKey = (dict.TryGetValue("footer_path", out var fp) && fp != null) ? fp.ToString() : (dict.TryGetValue("footer_image_path", out var fip) && fip != null ? fip.ToString() : null);
                }



                byte[]? headerBytes = await FetchImageBytesAsync(headerKey);

                byte[]? footerBytes = await FetchImageBytesAsync(footerKey);



                return (headerBytes, footerBytes);

            }

            catch (Exception ex)

            {

                Console.WriteLine($"GetHeaderFooterImagesAsync ERROR: {ex.Message}");

                return (null, null);

            }

        }



        private static string CleanNormalValues(string? raw)

        {

            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;



            var lines = raw.Split(new[] { "@", "\r\n", "\n", "<br/>", "<br>" }, StringSplitOptions.RemoveEmptyEntries);

            var cleanedLines = new List<string>();



            foreach (var line in lines)

            {

                string trimmed = line.Trim();

                if (trimmed.StartsWith(":"))

                {

                    trimmed = trimmed.Substring(1).Trim();

                }

                if (!string.IsNullOrWhiteSpace(trimmed))

                {

                    if (!cleanedLines.Contains(trimmed))

                    {

                        cleanedLines.Add(trimmed);

                    }

                }

            }



            return string.Join("<br/>", cleanedLines);

        }



        private static async Task<bool> GetAuthorizeReportFlagAsync(IDbConnection db, string tenantCode, int bhCode)
        {
            const string sql = @"
        SELECT is_authorizereport
        FROM lab_settings
        WHERE (LOWER(tenant_code) = LOWER(@tenantCode) OR tenant_code IS NULL)
          AND (bh_code = @bhCode OR bh_code = 0 OR bh_code IS NULL)
          AND (deleted = false OR deleted IS NULL)
          AND is_authorizereport IS NOT NULL
        ORDER BY CASE WHEN bh_code = @bhCode AND bh_code <> 0 THEN 1
                      WHEN bh_code = 0 THEN 2 ELSE 3 END,
                 lsid DESC
        LIMIT 1";

            return await db.QueryFirstOrDefaultAsync<bool?>(sql, new { tenantCode, bhCode }) ?? false;
        }

        public async Task<string?> GetLabReportAsync(Guid requestguid, string tenant_code, bool? isletterhead, string? timezone = null, IList<int>? tcodes = null, string? paper_size = null, string? orientation = null)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                const string resultSql = @"

SELECT

    lrm.tenant_code                                                     AS TenantId,

    COALESCE(lrm.requestsno, 0)                                         AS RequestSno,

    COALESCE(

        NULLIF(lrm.requestconvertedbarcode, ''),

        NULLIF(lrm.requestbarcode, ''),

        lrm.requestsnoprint,

        ''

    )                                                                    AS RequestBarCode,

    lrm.requestdatetime::timestamp                                      AS RequestDateTime,

    COALESCE(lrm.requesteddatetime,

             lrm.requestdatetime)::timestamp                            AS RequestedDateTime,

    COALESCE(lrm.name,        '')                                       AS Name,

    COALESCE(lrm.gender,      '')                                       AS Gender,

    COALESCE(lrm.dateofbirth, '')                                       AS DateofBirth,

    CASE WHEN COALESCE(NULLIF(TRIM(lrm.ageyears::text), '')::int, 0) = 0 AND COALESCE(NULLIF(TRIM(lrm.agemonths::text), '')::int, 0) = 0 AND COALESCE(NULLIF(TRIM(lrm.agedays::text), '')::int, 0) = 0 THEN COALESCE(cm.ageyears, 0) ELSE COALESCE(NULLIF(TRIM(lrm.ageyears::text), '')::int, 0) END AS AgeYears,

    CASE WHEN COALESCE(NULLIF(TRIM(lrm.ageyears::text), '')::int, 0) = 0 AND COALESCE(NULLIF(TRIM(lrm.agemonths::text), '')::int, 0) = 0 AND COALESCE(NULLIF(TRIM(lrm.agedays::text), '')::int, 0) = 0 THEN COALESCE(cm.agemonths, 0) ELSE COALESCE(NULLIF(TRIM(lrm.agemonths::text), '')::int, 0) END AS AgeMonths,

    CASE WHEN COALESCE(NULLIF(TRIM(lrm.ageyears::text), '')::int, 0) = 0 AND COALESCE(NULLIF(TRIM(lrm.agemonths::text), '')::int, 0) = 0 AND COALESCE(NULLIF(TRIM(lrm.agedays::text), '')::int, 0) = 0 THEN COALESCE(cm.agedays, 0) ELSE COALESCE(NULLIF(TRIM(lrm.agedays::text), '')::int, 0) END AS AgeDays,

    COALESCE(lrm.address,  '')                                          AS Address,

    COALESCE(lrm.mobileno, '')                                          AS MobileNo,

    COALESCE(lrm.requestamount, 0)::float8                              AS RequestAmount,

    COALESCE(NULLIF(lrdd.description, ''), NULLIF(lrdd.quotescolumn, ''), tm.name, '') AS Description,

    COALESCE(crm.custcode, cm.custcode, '')                             AS CustCode,

    COALESCE(sm.name,             '')                                   AS Sample,

    COALESCE(tm.name,             '')                                   AS TestName,

    COALESCE(gm.name,             '')                                   AS GroupName,

    COALESCE(NULLIF(TRIM(dm.name), ''), CASE WHEN lrm.dcode IS NULL OR lrm.dcode = 0 THEN 'SELF' ELSE '' END) AS Doctor,

    COALESCE(dm.initial,   '')                                          AS Initial,

    COALESCE(dm.nametitle, '')                                          AS NameTitle,

    COALESCE(dm.reference, '')                                          AS Reference,

    COALESCE(lrm.dcode::text, '')                                       AS DoctorCode,

    COALESCE(lrdd.enteredresult, '')                                    AS EnteredResult,

    COALESCE(rtm.name,           '')                                    AS Reporting,

    ''                                                                  AS CityName,

    COALESCE(ar.areapincode, '')                                        AS AreaPinCode,

    COALESCE(ar.areaname,    '')                                        AS AreaName,

    lrm.requestguid::text                                               AS RequestGUID,

    COALESCE(lrd.testsno,       0)                                      AS TestSno,

    COALESCE(lrdd.quotescolumn, '')                                     AS Col2,

    COALESCE(

        NULLIF(lrdd.units, ''),

        NULLIF(uom.name,   ''),

        ''

    )                                                                   AS Units,

    COALESCE(lrdd.testsno,      0)                                      AS ResultSno,

    NULL::text                                                          AS CustomerImage,

    NULL::text                                                          AS SignatureImage,

    COALESCE(lrm_res.resultguid::text, '')                              AS ResultGUID,

    COALESCE(lrdd.valuetype,     '')                                    AS ValueType,

    COALESCE(NULLIF(TRIM(lrd.tcode::text), '')::int, 0)                 AS TCode,

    lrm_res.resultdatetime                                              AS ResultDateTime,

    CASE

        WHEN lrdd.resulttype IN ('F', 'Footer', 'footer') THEN 'Footer'

        WHEN lrdd.resulttype IS NULL OR lrdd.resulttype = '' THEN ''

        ELSE 'Result'

    END                                                                 AS ResultType,

    COALESCE(tm.printinseparatepage, false)                             AS PrintInSeparatePage,

    COALESCE(tm.orderno, 0)                                             AS TestOrderNo,

    COALESCE(gm.orderno, 0)                                             AS GroupOrderNo,

    COALESCE(lrm.roomno,     '')                                        AS RoomNo,

    COALESCE(lrm.hospitalid, '')                                        AS HospitalID,

    COALESCE(NULLIF(lrm.opvisitid, ''), NULLIF(lrm.sheet_id, ''), '')   AS OPID,

    COALESCE(NULLIF(ipr.ip_no, ''), CASE WHEN lrm.ip_id IS NOT NULL AND lrm.ip_id::text ~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' THEN '' ELSE COALESCE(lrm.ip_id::text, '') END) AS IPID,

    COALESCE(cm.email,       '')                                        AS Email,

    COALESCE(lrm.collecteddatetime, sc.collectedtime)::timestamp        AS CollectedDateTime,

    COALESCE(lrm.onlinecode, '')                                        AS OnlineCode,

    COALESCE(NULLIF(lrp.resultvaluetype, ''), NULLIF(lrdd.valuetype, ''), trp_master.resultvaluetype, '') AS ResultValueType,

    COALESCE(NULLIF(lrp.defaultvalue, ''), trp_master.defaultvalue, '') AS DefaultValue,

    COALESCE(lrp.simplenormalvalues, trp_master.simplenormalvalues, false) AS SimpleNormalValues,

    COALESCE(lrp.detailednormalvalues, trp_master.detailednormalvalues, false) AS DetailedNormalValues,

    COALESCE(NULLIF(lrp.rangetype, ''), trp_master.rangetype, '')       AS RangeType,

    COALESCE(lrp.fromnormalvalue, trp_master.fromnormalvalue, 0)::float8 AS FromNormalValue,

    COALESCE(lrp.tonormalvalue,   trp_master.tonormalvalue, 0)::float8 AS ToNormalValue,

    COALESCE(NULLIF(lrp.conclusionforhigher, ''), trp_master.conclusionforhigher, '') AS ConclusionForHigher,

    COALESCE(NULLIF(lrp.conclusionforlower, ''), trp_master.conclusionforlower, '') AS ConclusionForLower,

    COALESCE(NULLIF(NULLIF(lrp.conclusionforfixedtext, '0'), ''), NULLIF(NULLIF(trp_master.conclusionforfixedtext, '0'), ''), '') AS ConclusionForFixedText,

    COALESCE(lrp.printfixedtextconclusioninreport, trp_master.printfixedtextconclusioninreport, false) AS PrintFixedTextConclusionInReport,

    COALESCE(lrp.showagedbased,         trp_master.showagedbased, false) AS ShowAgedBased,

    COALESCE(lrp.showalertonhigherlower, trp_master.showalertonhigherlower, false) AS ShowAlertOnHigherLower,

    COALESCE(NULLIF(lrp.footermessage, ''), trp_master.footermessage, '') AS FooterMessage,

    COALESCE(uom.name,                   '')                            AS TRPUName,

    COALESCE(lrp.decimalvalue,           trp_master.decimalvalue, 0)   AS DecimalPlaces,

    COALESCE(rtm_master.name, rtm.name,  '')                            AS ReportingMethod,

    COALESCE(

        NULLIF(lrdd.testresultid, '00000000-0000-0000-0000-000000000000'::uuid),

        NULLIF(lrp.mastertestresultid, '00000000-0000-0000-0000-000000000000'::uuid),

        trm_master.testresultid,

        '00000000-0000-0000-0000-000000000000'::uuid

    )                                                                   AS TestResultID,

    COALESCE(lrm.requestsnoprint, '')                                   AS RequestSnoPrint,

    COALESCE(lrp.printresultonly, trp_master.printresultonly, false)    AS PrintResultOnly,

    COALESCE(lrp.resultnormal,    false)                                AS ResultNormal,

    COALESCE(lrp.resulthigh,      false)                                AS ResultHigh,

    COALESCE(lrp.resultlow,       false)                                AS ResultLow,

    COALESCE(lrm.isinvestigationpartial, false)                         AS IsInvestigationPartial,

    COALESCE(sm.name,  '')                                              AS ResultSample,

    COALESCE(NULLIF(TRIM(dm.name), ''), CASE WHEN lrm.dcode IS NULL OR lrm.dcode = 0 THEN 'SELF' ELSE '' END) AS DoctorFullName,

    COALESCE(lrm.dcode::int,  0)                                        AS DCode,

    COALESCE(NULLIF(lrm.fronthospitalid, ''), NULLIF(lrm.hospitalid, ''), NULLIF(lrm.fronthospitalpatientid, ''), '')   AS FrontHospitalID,

    COALESCE(NULLIF(lrm.hospitalid, ''), NULLIF(lrm.fronthospitalid, ''), NULLIF(lrm.fronthospitalpatientid, ''), '')   AS HospitalID,

    COALESCE(NULLIF(lrm.fronthospitalpatientid, ''), '')                      AS FrontHospitalPatientID,

    COALESCE(lrd.isauthorized1, false)                                  AS IsAuthorized1,

    COALESCE(lrd.isauthorized2, false)                                  AS IsAuthorized2,

    COALESCE(dm.nametitle,  '')                                         AS DoctorTitle,

    COALESCE(lrm.seconddoctorname, '')                                  AS SecondDoctorName,

    COALESCE(lrm.seconddcode::int,  0)                                  AS SecondDCode,

    au.signature_image                                                  AS DefaultAuthorizeImage,

    COALESCE(au.name,        '')                                        AS DefaultAuthorizeName,

    COALESCE(au.description, '')                                        AS DefaultAuthorizeDesignation,

    -- Raw fallback only. Age/sex-based detailed ranges, text-normal-value matching,

    -- and fixed-text conclusion appending are all handled in C# by SetNormalRanges().

    COALESCE(

        NULLIF(lrdd.normalvalues, ''),

        NULLIF(lrp.normalvalue, ''),

        NULLIF(trp_master.normalvalue, ''),

        ''

    )                                                                   AS NormalValues,

    ROW_NUMBER() OVER (

        ORDER BY COALESCE(NULLIF(gm.orderno, 0), 9999),

                 COALESCE(NULLIF(tm.orderno, 0), 9999),

                 COALESCE(lrd.testsno, 0),

                 COALESCE(lrdd.testsno, 0)

    )::int                                                              AS RowNum,

    COALESCE(lrp.mccode, trp_master.mccode, 0)                          AS MCCode,

    COALESCE(NULLIF(TRIM(lrm.alteredbhcode::text), ''), lrm.enteredbhcode::text, '0') AS AlteredBHCode,

    lrp.image_path                                                      AS ResultImagePath

FROM lab_request_master lrm

LEFT JOIN ip_registration ipr
       ON (ipr.ip_id = lrm.ip_id OR ipr.ip_no = lrm.ip_id::text)
      AND (LOWER(ipr.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(ipr.tenant_code) = LOWER(@tenant_code) OR ipr.tenant_code IS NULL OR @tenant_code IS NULL OR @tenant_code = '' OR @tenant_code = '0')
      AND COALESCE(ipr.isdeleted, false) = false

LEFT JOIN customerdb.customer_master cm

       ON cm.custid      = lrm.custid

LEFT JOIN customerdb.customer_registration_master crm

       ON crm.custid = cm.custid AND (LOWER(crm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(crm.tenant_code) = LOWER(@tenant_code) OR crm.tenant_code = '0' OR crm.tenant_code IS NULL)

LEFT JOIN doctor_master dm

       ON dm.dcode       = lrm.dcode

      AND (LOWER(dm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(dm.tenant_code) = LOWER(@tenant_code) OR dm.tenant_code = '0' OR dm.tenant_code IS NULL)

LEFT JOIN lab_request_details lrd

       ON lrd.requestguid::text = lrm.requestguid::text

      AND (LOWER(lrd.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(lrd.tenant_code) = LOWER(@tenant_code) OR lrd.tenant_code = '0' OR lrd.tenant_code IS NULL)

      AND (lrd.ttid = 1 OR lrd.ttid = 0 OR lrd.ttid IS NULL)

LEFT JOIN test_master tm

       ON tm.tcode       = lrd.tcode

      AND (LOWER(tm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(tm.tenant_code) = LOWER(@tenant_code) OR tm.tenant_code = '0' OR tm.tenant_code IS NULL)

LEFT JOIN group_master gm

       ON gm.gcode       = tm.gcode

      AND (LOWER(gm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(gm.tenant_code) = LOWER(@tenant_code) OR gm.tenant_code = '0' OR gm.tenant_code IS NULL)

LEFT JOIN LATERAL (

    SELECT *

    FROM lab_result_master lrm_sub

    WHERE lrm_sub.requestguid::text = lrm.requestguid::text

      AND (LOWER(lrm_sub.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(lrm_sub.tenant_code) = LOWER(@tenant_code) OR lrm_sub.tenant_code = '0' OR lrm_sub.tenant_code IS NULL)

      AND COALESCE(lrm_sub.deleted, false) = false

    ORDER BY lrm_sub.entereddate DESC NULLS LAST, lrm_sub.resultdatetime DESC NULLS LAST

    LIMIT 1

) lrm_res ON true

LEFT JOIN lab_result_details lrdd

       ON lrdd.resultguid  = lrm_res.resultguid

      AND lrdd.tcode       = lrd.tcode

      AND (LOWER(lrdd.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(lrdd.tenant_code) = LOWER(@tenant_code) OR lrdd.tenant_code = '0' OR lrdd.tenant_code IS NULL)

LEFT JOIN lab_result_properties lrp

       ON lrp.testresultid = lrdd.testresultid

      AND (LOWER(lrp.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(lrp.tenant_code) = LOWER(@tenant_code) OR lrp.tenant_code = '0' OR lrp.tenant_code IS NULL)

LEFT JOIN LATERAL (

    SELECT trm.testresultid

    FROM test_result_master trm

    WHERE trm.tcode = lrd.tcode

      AND (LOWER(trm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(trm.tenant_code) = LOWER(@tenant_code) OR trm.tenant_code = '0' OR trm.tenant_code IS NULL)

    ORDER BY (LOWER(trm.tenant_code) = LOWER(lrm.tenant_code)) DESC

    LIMIT 1

) trm_master ON true

LEFT JOIN LATERAL (

    SELECT trp.*

    FROM test_result_properties trp

    WHERE trp.testresultid = COALESCE(

        NULLIF(lrp.mastertestresultid, '00000000-0000-0000-0000-000000000000'::uuid),

        trm_master.testresultid

    )

      AND (LOWER(trp.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(trp.tenant_code) = LOWER(@tenant_code) OR trp.tenant_code = '0' OR trp.tenant_code IS NULL)

    ORDER BY (LOWER(trp.tenant_code) = LOWER(lrm.tenant_code)) DESC, (trp.usedefault = true) DESC

    LIMIT 1

) trp_master ON true

LEFT JOIN sample_master sm

       ON sm.scode       = COALESCE(lrp.scode, trp_master.scode)

      AND (LOWER(sm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(sm.tenant_code) = LOWER(@tenant_code) OR sm.tenant_code = '0' OR sm.tenant_code IS NULL)

LEFT JOIN uom_master uom

       ON uom.ucode       = COALESCE(lrp.defaultunitscode, trp_master.defaultunitscode)::bigint

      AND (LOWER(uom.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(uom.tenant_code) = LOWER(@tenant_code) OR uom.tenant_code = '0' OR uom.tenant_code IS NULL)

LEFT JOIN report_method rtm

       ON rtm.rtmcode     = lrp.rtmcode::bigint

      AND (LOWER(rtm.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(rtm.tenant_code) = LOWER(@tenant_code) OR rtm.tenant_code = '0' OR rtm.tenant_code IS NULL)

LEFT JOIN report_method rtm_master

       ON rtm_master.rtmcode     = trp_master.rtmcode::bigint

      AND (LOWER(rtm_master.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(rtm_master.tenant_code) = LOWER(@tenant_code) OR rtm_master.tenant_code = '0' OR rtm_master.tenant_code IS NULL)

LEFT JOIN LATERAL (

    SELECT sc_sub.collectedtime

    FROM   lab_request_specimencollection sc_sub

    WHERE  sc_sub.requestguid::text = lrm.requestguid::text

      AND  sc_sub.scode       = COALESCE(lrp.scode, trp_master.scode)

      AND  (LOWER(sc_sub.tenant_code) = LOWER(lrm.tenant_code) OR LOWER(sc_sub.tenant_code) = LOWER(@tenant_code) OR sc_sub.tenant_code = '0' OR sc_sub.tenant_code IS NULL)

      AND  COALESCE(sc_sub.isdeleted, false) = false

    ORDER  BY sc_sub.collectedtime DESC

    LIMIT  1

) sc ON true

LEFT JOIN area_master ar

       ON ar.areacode     = lrm.areacode

LEFT JOIN LATERAL (

    SELECT u.name, u.description, u.signature_image

    FROM mastertenant.user_master u

    WHERE u.user_code = lrd.resultauthorizedby

    LIMIT 1

) au ON true

WHERE (lrm.requestguid::text = @requestguid OR LOWER(lrm.requestguid::text) = LOWER(@requestguid))

  AND (LOWER(lrm.tenant_code) = LOWER(@tenant_code) OR lrm.tenant_code IS NULL OR lrm.tenant_code = '0' OR @tenant_code IS NULL OR @tenant_code = '' OR @tenant_code = '0')

  AND COALESCE(lrm.deleted, false) = false

ORDER BY COALESCE(NULLIF(gm.orderno, 0), 9999),

         COALESCE(NULLIF(tm.orderno, 0), 9999),

         COALESCE(lrd.testsno, 0),

         COALESCE(lrdd.testsno, 0);";



                var rawRows = (await db.QueryAsync<RawReportRow>(

                    resultSql, new { requestguid = requestguid.ToString(), tenant_code }

                )).ToList();



                if (rawRows.Count == 0) return null;

                if (tcodes != null && tcodes.Count > 0)
                {
                    var tcodeSet = tcodes.ToHashSet();
                    rawRows = rawRows.Where(r => tcodeSet.Contains(r.TCode)).ToList();
                    if (rawRows.Count == 0) return null;
                }

                int? bhCode = null;
                var firstRowEarly = rawRows.FirstOrDefault();
                if (firstRowEarly != null && !string.IsNullOrWhiteSpace(firstRowEarly.AlteredBHCode) && int.TryParse(firstRowEarly.AlteredBHCode, out int pBhEarly))
                    bhCode = pBhEarly;

                bool isAuthorizeReport = await GetAuthorizeReportFlagAsync(db, tenant_code, bhCode ?? 0);
                if (isAuthorizeReport)
                {
                    rawRows = rawRows.Where(r => r.IsAuthorized2).ToList();
                    if (rawRows.Count == 0) return null;
                }

                rawRows = (await SetNormalRanges(rawRows.ToList(), db)).ToList();


                const string authSql = @"
SELECT DISTINCT

    COALESCE(eu.name,        '')    AS EnteredBy,

    COALESCE(eu.description, '')    AS EnteredByDesignation,

    eu.signature_image               AS EnteredSign,

    COALESCE(au1.name,        '')   AS AuthorizedBy,

    COALESCE(au1.description, '')   AS AuthorizedByDesignation,

    au1.signature_image              AS AuthorizedSign,

    COALESCE(au2.name,        '')   AS AuthorizedBy2,

    COALESCE(au2.description, '')   AS AuthorizedByDesignation2,

    au2.signature_image              AS AuthorizedSign2

FROM lab_request_details lrd

LEFT JOIN mastertenant.user_master eu

       ON eu.user_code  = lrd.resultenteredby

LEFT JOIN mastertenant.user_master au1

       ON au1.user_code = lrd.resultauthorizedby

LEFT JOIN mastertenant.user_master au2

       ON au2.user_code = lrd.resultauthorizedby2

WHERE lrd.requestguid::text = @requestguid::text

  AND (lrd.tenant_code = @tenant_code OR lrd.tenant_code = '0' OR lrd.tenant_code IS NULL)

  AND (lrd.ttid = 1 OR lrd.ttid = 0 OR lrd.ttid IS NULL)

  AND (@onlyAuthorized = false OR COALESCE(lrd.isauthorized2, false) = true)";



                var rawAuth = (await db.QueryAsync<RawAuthUser>(

                    authSql, new { requestguid = requestguid.ToString(), tenant_code, onlyAuthorized = isAuthorizeReport }

                )).ToList();



                var allPaths = rawRows

                    .SelectMany(r => new[]

                    {

                r.DefaultAuthorizeImage,

                r.CustomerImage,

                r.SignatureImage,

                r.ResultImagePath

                    })

                    .Concat(rawAuth.SelectMany(a => new[]

                    {

                a.EnteredSign,

                a.AuthorizedSign,

                a.AuthorizedSign2

                    }));



                var imageCache = await BuildImageCacheAsync(allPaths);



                var results = rawRows.Select(r => MapRow(r, imageCache)).ToList();



                // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ UTC fix: force Kind=Utc so JSON carries the trailing 'Z'

                foreach (var r in results)

                {

                    if (r.CollectedDateTime.HasValue)

                    {

                        var dt = r.CollectedDateTime.Value;

                        if (dt.Kind == DateTimeKind.Local)

                        {

                            // Legacy Npgsql reads timestamptz as Local (IST) ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ convert back to UTC

                            r.CollectedDateTime = dt.ToUniversalTime();

                        }

                        else if (dt.Kind == DateTimeKind.Unspecified)

                        {

                            // Plain timestamp column (no tz) ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â assume value is UTC and tag it

                            r.CollectedDateTime = DateTime.SpecifyKind(dt, DateTimeKind.Utc);

                        }

                        // If Kind == Utc, leave unchanged

                    }

                }



                var authUsers = rawAuth.Select(a => MapAuth(a, imageCache)).ToList();



                // Check lab_settings for fixed (true) vs dynamic (false) signatures mode and QR/collection toggles

                string lsSql = @"

                    SELECT *

                    FROM lab_settings

                    WHERE (LOWER(tenant_code) = LOWER(@tenant_code) OR tenant_code IS NULL)

                      AND (bh_code = @bhCode OR bh_code = 0 OR bh_code IS NULL)

                      AND (deleted = false OR deleted IS NULL)

                    ORDER BY CASE WHEN bh_code = @bhCode AND bh_code <> 0 THEN 1 WHEN bh_code = 0 THEN 2 ELSE 3 END, lsid DESC

                    LIMIT 1;";

                bool reportQr = true;         // default: show QR

                bool sampleCollection = true;  // default: show collected datetime

                bool showReportImages = true;

                bool? refBy = null;

                bool? criticalValueIndication = true; // default: show arrows

                double? iscanMarginTop = null;

                double? iscanMarginBottom = null;

                double? iscanMarginLeft = null;

                double? iscanMarginRight = null;

                bool? lsSignatureOnEnd = null;

                bool? lsSignatureOnEachPage = null;

                bool? showNameAgeSingleRow = false;

                bool? resultRowAlignTop = false;

                try

                {

                    var lsConfig = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(lsSql, new { tenant_code, bhCode = bhCode ?? 0 });

                    if (lsConfig != null && lsConfig.use_labsetting_signatures == true)

                    {

                        var sig1 = !string.IsNullOrEmpty(lsConfig.auth1_signature_path) ? await FetchImageBytesAsync(lsConfig.auth1_signature_path) ?? GenerateBlankPng() : GenerateBlankPng();

                        var sig2 = !string.IsNullOrEmpty(lsConfig.auth2_signature_path) ? await FetchImageBytesAsync(lsConfig.auth2_signature_path) ?? GenerateBlankPng() : GenerateBlankPng();

                        var sig3 = !string.IsNullOrEmpty(lsConfig.auth3_signature_path) ? await FetchImageBytesAsync(lsConfig.auth3_signature_path) ?? GenerateBlankPng() : GenerateBlankPng();



                        var fixedAuth = new AuthorizedUser

                        {

                            Auth1Show = lsConfig.auth1_show ?? true,

                            EnteredBy = lsConfig.auth1_name ?? "",

                            EnteredByDesignation = lsConfig.auth1_designation ?? "",

                            EnteredSign = sig1,



                            Auth2Show = lsConfig.auth2_show ?? true,

                            AuthorizedBy = lsConfig.auth2_name ?? "",

                            AuthorizedByDesignation = lsConfig.auth2_designation ?? "",

                            AuthorizedSign = sig2,



                            Auth3Show = lsConfig.auth3_show ?? true,

                            AuthorizedBy2 = lsConfig.auth3_name ?? "",

                            AuthorizedByDesignation2 = lsConfig.auth3_designation ?? "",

                            AuthorizedSign2 = sig3,

                        };

                        authUsers = new List<AuthorizedUser> { fixedAuth };

                    }

                    reportQr = lsConfig?.report_qr ?? true;

                    sampleCollection = lsConfig?.sample_collection ?? false;

                    refBy = lsConfig?.ref_by;

                    criticalValueIndication = lsConfig?.critical_value_indication ?? true;

                    showReportImages = lsConfig?.show_report_header_footer_image ?? true;

                    iscanMarginTop = lsConfig?.iscan_margin_top;

                    iscanMarginBottom = lsConfig?.iscan_margin_bottom;

                    iscanMarginLeft = lsConfig?.iscan_margin_left;

                    iscanMarginRight = lsConfig?.iscan_margin_right;

                    lsSignatureOnEnd = lsConfig?.ls_signature_on_end;

                    lsSignatureOnEachPage = lsConfig?.ls_signature_on_each_page;

                    showNameAgeSingleRow = lsConfig?.show_name_age_single_row ?? false;

                    resultRowAlignTop = lsConfig?.result_row_align_top ?? false;

                }

                catch (Exception ex)

                {

                    Console.WriteLine($"Error evaluating signature mode: {ex.Message}");

                }

                // --- Resolve Page Setup (Paper Size, Orientation & Margins) ---
                string? effPaperSize = paper_size;
                string? effOrientation = orientation;

                // 1. Check mastertenant.tenant_report_method for paper_size and orientation only
                try
                {
                    const string trmSql = @"
                        SELECT paper_size, orientation 
                        FROM mastertenant.tenant_report_method 
                        WHERE tenant_code = @tenant_code AND deleted = false 
                        LIMIT 1;";
                    var trm = await db.QueryFirstOrDefaultAsync<TenantReportMethodModel>(trmSql, new { tenant_code });
                    if (trm != null)
                    {
                        if (string.IsNullOrWhiteSpace(effPaperSize) && !string.IsNullOrWhiteSpace(trm.paper_size))
                            effPaperSize = trm.paper_size;
                        if (string.IsNullOrWhiteSpace(effOrientation) && !string.IsNullOrWhiteSpace(trm.orientation))
                            effOrientation = trm.orientation;
                    }
                }
                catch (Exception exTrm)
                {
                    Console.WriteLine($"[TenantReportMethod] Lookup skipped/error: {exTrm.Message}");
                }

                // 2. Check report_page_setup if paper size or orientation still empty
                if (string.IsNullOrWhiteSpace(effPaperSize) || string.IsNullOrWhiteSpace(effOrientation))
                {
                    try
                    {
                        const string rpsSql = @"
                            SELECT paper_size, orientation 
                            FROM report_page_setup 
                            WHERE (LOWER(tenant_code) = LOWER(@tenant_code) OR tenant_code = '0' OR tenant_code IS NULL) 
                              AND (is_deleted = false OR is_deleted IS NULL)
                            ORDER BY CASE WHEN LOWER(tenant_code) = LOWER(@tenant_code) THEN 1 ELSE 2 END
                            LIMIT 1;";
                        var rps = await db.QueryFirstOrDefaultAsync<dynamic>(rpsSql, new { tenant_code });
                        if (rps != null)
                        {
                            var rpsDict = (IDictionary<string, object>)rps;
                            if (string.IsNullOrWhiteSpace(effPaperSize) && rpsDict.TryGetValue("paper_size", out var psVal) && psVal != null)
                                effPaperSize = psVal.ToString();
                            if (string.IsNullOrWhiteSpace(effOrientation) && rpsDict.TryGetValue("orientation", out var orVal) && orVal != null)
                                effOrientation = orVal.ToString();
                        }
                    }
                    catch { }
                }

                // 3. Fallback to lab_settings bill_paper_size / bill_orientation if still empty
                try
                {
                    var lsConfigFallback = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(lsSql, new { tenant_code, bhCode = bhCode ?? 0 });
                    if (lsConfigFallback != null)
                    {
                        if (string.IsNullOrWhiteSpace(effPaperSize) && !string.IsNullOrWhiteSpace(lsConfigFallback.bill_paper_size))
                        {
                            effPaperSize = lsConfigFallback.bill_paper_size;
                        }
                        if (string.IsNullOrWhiteSpace(effOrientation))
                        {
                            if (lsConfigFallback.bill_landscape == true) effOrientation = "Landscape";
                            else if (!string.IsNullOrWhiteSpace(lsConfigFallback.bill_orientation)) effOrientation = lsConfigFallback.bill_orientation;
                            else if (lsConfigFallback.bill_portrait == true) effOrientation = "Portrait";
                        }
                    }
                }
                catch { }

                effPaperSize = !string.IsNullOrWhiteSpace(effPaperSize) ? effPaperSize.Trim() : "A4";
                effOrientation = !string.IsNullOrWhiteSpace(effOrientation) ? effOrientation.Trim() : "Portrait";

                var (headerImg, footerImg) = await GetHeaderFooterImagesAsync(tenant_code, bhCode);

                if (!showReportImages)

                {

                    headerImg = null;

                    footerImg = null;

                }



                if (authUsers == null || authUsers.Count == 0)

                {

                    authUsers = new List<AuthorizedUser>

                    {

                        new AuthorizedUser

                        {

                            Auth1Show = true,

                            Auth2Show = true,

                            Auth3Show = true,

                            EnteredBy = " ",

                            EnteredByDesignation = " ",

                            EnteredSign = GenerateBlankPng(),

                            AuthorizedBy = " ",

                            AuthorizedByDesignation = " ",

                            AuthorizedSign = GenerateBlankPng(),

                            AuthorizedBy2 = " ",

                            AuthorizedByDesignation2 = " ",

                            AuthorizedSign2 = GenerateBlankPng()

                        }

                    };

                }



                var payload = new RoutineLabReport

                {

                    rrm = results,

                    auth = authUsers,

                    HeaderImage = headerImg,

                    FooterImage = footerImg,

                    report_qr = reportQr,

                    sample_collection = sampleCollection,

                    ref_by = refBy,

                    critical_value_indication = criticalValueIndication,

                    iscan_margin_top = iscanMarginTop,

                    iscan_margin_bottom = iscanMarginBottom,

                    iscan_margin_left = iscanMarginLeft,

                    iscan_margin_right = iscanMarginRight,

                    ls_signature_on_end = lsSignatureOnEnd,

                    ls_signature_on_each_page = lsSignatureOnEachPage,

                    show_name_age_single_row = showNameAgeSingleRow ?? false,

                    result_row_align_top = resultRowAlignTop ?? false,

                    show_bill_datetime_in_report = false,

                    test_continue_dont_break = false,

                    patient_details_boxing = false,

                    paper_size = effPaperSize,

                    orientation = effOrientation,

                    TenantId = tenant_code,

                    tenant_code = tenant_code

                };



                // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Remove any row whose TestName contains "ECG" (case-insensitive)

                if (payload.rrm != null && tenant_code == "TEN567")

                {

                    payload.rrm = payload.rrm

                        .Where(r => string.IsNullOrEmpty(r.TestName) ||

                                    !r.TestName.Contains("ECG", StringComparison.OrdinalIgnoreCase))

                        .ToList();

                }



                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var reportTzQuery = !string.IsNullOrWhiteSpace(timezone) ? $"&timezone={Uri.EscapeDataString(timezone)}" : "";

                var response = await client.PostAsync(

                    $"/api/routinereport/medicoroutinereport?tenantId={tenant_code}&isLetterhead={(isletterhead ?? false).ToString().ToLower()}{reportTzQuery}",

                    content);



                if (!response.IsSuccessStatusCode)

                {

                    var error = await response.Content.ReadAsStringAsync();

                    throw new Exception($"Report server error {response.StatusCode}: {error}");

                }



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.GetLabReportAsync: {ex.Message}");

                throw;

            }

        }



        // =====================================================================

        // FULL METHOD 1: SetNormalRanges  (drop-in replacement)

        // Fix applied: removed the extra "fall back to ANY sex" step in the

        // showagedbased == true branch so it never crosses sex boundaries,

        // matching LIMS_Backend's behavior.

        // =====================================================================



        public async Task<IList<RawReportRow>> SetNormalRanges(IList<RawReportRow> _dyn, IDbConnection db)

        {

            try

            {

                if (_dyn == null || !_dyn.Any())

                {

                    return _dyn ?? new List<RawReportRow>();

                }



                var testResultIds = _dyn

                                  .Select(x => x.TestResultID)

                                  .Where(x => x != Guid.Empty)

                                  .Distinct()

                                  .ToArray();

                IList<RawReportRow> dyn = _dyn;



                // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ split into 3 separate single-statement queries.

                // Npgsql cannot bind one @Ids parameter across a multi-statement

                // (semicolon-separated) batch via QueryMultipleAsync ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â that's what

                // caused "syntax error at or near $1".

                var lrp = testResultIds.Length > 0

                    ? (await db.QueryAsync<LabResultPropertiesModel>(

                        "SELECT * FROM lab_result_properties WHERE testresultid = ANY(@Ids)",

                        new { Ids = testResultIds }

                    )).ToList()

                    : new List<LabResultPropertiesModel>();



                var lrd = testResultIds.Length > 0

                    ? (await db.QueryAsync<LabResultDetailedNormalValuesModel>(

                        "SELECT * FROM lab_result_detailednormalvalues WHERE testresultid = ANY(@Ids)",

                        new { Ids = testResultIds }

                    )).ToList()

                    : new List<LabResultDetailedNormalValuesModel>();



                var lrt = testResultIds.Length > 0

                    ? (await db.QueryAsync<LabResultTextNormalValuesModel>(

                        "SELECT * FROM lab_result_textnormalvalues WHERE testresultid = ANY(@Ids)",

                        new { Ids = testResultIds }

                    )).ToList()

                    : new LabResultTextNormalValuesModel[0].ToList();



                // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Fallback to master tables (test_result_*) if transactional lab_result_* tables have no entries

                var missingLrpIds = testResultIds.Where(id => !lrp.Any(x => x.testresultid == id)).ToArray();

                if (missingLrpIds.Length > 0)

                {

                    try

                    {

                        var masterLrp = (await db.QueryAsync<LabResultPropertiesModel>(

                            "SELECT * FROM test_result_properties WHERE testresultid = ANY(@Ids)",

                            new { Ids = missingLrpIds }

                        )).ToList();

                        lrp.AddRange(masterLrp);

                    }

                    catch { }

                }



                var missingLrdIds = testResultIds.Where(id => !lrd.Any(x => x.testresultid == id)).ToArray();

                if (missingLrdIds.Length > 0)

                {

                    try

                    {

                        var masterLrd = (await db.QueryAsync<LabResultDetailedNormalValuesModel>(

                            "SELECT * FROM test_result_detailednormalvalues WHERE testresultid = ANY(@Ids)",

                            new { Ids = missingLrdIds }

                        )).ToList();

                        lrd.AddRange(masterLrd);

                    }

                    catch { }

                }



                var missingLrtIds = testResultIds.Where(id => !lrt.Any(x => x.testresultid == id)).ToArray();

                if (missingLrtIds.Length > 0)

                {

                    try

                    {

                        var masterLrt = (await db.QueryAsync<LabResultTextNormalValuesModel>(

                            "SELECT * FROM test_result_textnormalvalues WHERE testresultid = ANY(@Ids)",

                            new { Ids = missingLrtIds }

                        )).ToList();

                        lrt.AddRange(masterLrt);

                    }

                    catch { }

                }



                lrd = lrd.OrderBy(x => x.sno).ToList();



                List<Guid> spcl = lrd

                    .Select(x => x.specialconditioncode)

                    .Where(x => x.HasValue && x.Value != Guid.Empty)

                    .Select(x => x!.Value)

                    .Distinct()

                    .ToList();



                var spclist = new List<dynamic>();

                if (spcl.Any())

                {

                    var sqlspl = "select * from fixed_values where fxtcode = ANY(@spcl)";

                    spclist = (await db.QueryAsync<dynamic>(sqlspl, new { spcl = spcl.ToArray() })).AsList();

                }

                if (!spclist.Any())

                {

                    try

                    {

                        var sqlspl = "select * from fixed_values";

                        spclist = (await db.QueryAsync<dynamic>(sqlspl)).AsList();

                    }

                    catch { }

                }



                foreach (var it in dyn)

                {

                    var lrp1 = lrp.FirstOrDefault(x => x.testresultid == it.TestResultID && x.usedefault == true)

                            ?? lrp.FirstOrDefault(x => x.testresultid == it.TestResultID);



                    if (lrp1 == null && (it.SimpleNormalValues || it.DetailedNormalValues || lrd.Any(x => x.testresultid == it.TestResultID)))

                    {

                        lrp1 = new LabResultPropertiesModel

                        {

                            testresultid = it.TestResultID,

                            resultvaluetype = !string.IsNullOrWhiteSpace(it.ResultValueType) ? it.ResultValueType : "Number",

                            simplenormalvalues = it.SimpleNormalValues,

                            detailednormalvalues = it.DetailedNormalValues || lrd.Any(x => x.testresultid == it.TestResultID),

                            fromnormalvalue = it.FromNormalValue,

                            tonormalvalue = it.ToNormalValue,

                            rangetype = it.RangeType,

                            showagedbased = it.ShowAgedBased,

                            conclusionforfixedtext = it.ConclusionForFixedText,

                            usedefault = true

                        };

                    }



                    if (lrp1 != null)

                    {

                        if (lrp1.resultvaluetype == "Number" || lrp1.resultvaluetype == "Calculated Value" || lrp1.resultvaluetype == "Numeric")

                        {

                            if (lrp1.simplenormalvalues == true)

                            {

                                double fr = lrp1.fromnormalvalue ?? 0;

                                double tr = lrp1.tonormalvalue ?? 0;



                                if (fr == 0 && tr == 0)

                                {

                                    it.NormalValues = string.Empty;

                                }

                                else

                                {

                                    it.NormalValues = await this.RefRange(lrp1.rangetype, fr, tr, string.Empty);

                                }

                            }

                            else if (lrp1.detailednormalvalues == true || lrd.Any(x => x.testresultid == it.TestResultID))

                            {

                                var testDnvRows = lrd.Where(x => x.testresultid == it.TestResultID).ToList();

                                if (testDnvRows.Any())

                                {

                                    if (lrp1.showagedbased == false)

                                    {

                                        it.NormalValues = this.BuildOutput(testDnvRows, spclist, isAgeBased: false);

                                    }

                                    else

                                    {

                                        int ageYear = int.TryParse(it.AgeYears.ToString(), out int ay) ? ay : 0;

                                        int ageMonth = int.TryParse(it.AgeMonths.ToString(), out int am) ? am : 0;

                                        int ageDay = int.TryParse(it.AgeDays.ToString(), out int ad) ? ad : 0;



                                        if (ageYear == 0 && ageMonth == 0 && ageDay == 0 && !string.IsNullOrWhiteSpace(it.DateofBirth))

                                        {

                                            if (DateTime.TryParse(it.DateofBirth, out DateTime dob))

                                            {

                                                var now = DateTime.Now;

                                                ageYear = now.Year - dob.Year;

                                                if (now < dob.AddYears(ageYear)) ageYear--;

                                            }

                                        }



                                        int age = ageYear > 0 ? ageYear : (ageMonth > 0 ? ageMonth : ageDay);

                                        string agetype = ageYear > 0 ? "Yrs" : (ageMonth > 0 ? "Mths" : "Dys");



                                        static string NormAgeType(string? t) =>

                                            (t ?? "-").Trim().ToLower() switch

                                            {

                                                "yrs" or "yr" or "year" or "years" => "Yrs",

                                                "mths" or "mth" or "month" or "months" => "Mths",

                                                "dys" or "dy" or "day" or "days" => "Dys",

                                                _ => (t ?? "-").Trim()

                                            };



                                        static string NormSex(string? s)

                                        {

                                            string t = (s ?? "").Trim().ToLower();

                                            if (t == "m" || t == "male" || t == "boy" || t == "man" || t == "1") return "male";

                                            if (t == "f" || t == "female" || t == "girl" || t == "woman" || t == "2") return "female";

                                            if (t == "both" || t == "all" || t == "b" || t == "a" || t == "-" || t == "0" || string.IsNullOrEmpty(t)) return "both";

                                            return t;

                                        }



                                        bool SexMatches(string? rowSex, string? patGender)

                                        {

                                            string rs = NormSex(rowSex);

                                            string pg = NormSex(patGender);

                                            if (rs == "both" || pg == "both") return true;

                                            return rs == pg;

                                        }



                                        var sexRows = testDnvRows

                                            .Where(x => (x.mccode == it.MCCode || x.mccode == 0 || it.MCCode == 0))

                                            .Where(x => SexMatches(x.sex, it.Gender))

                                            .ToList();



                                        var exactGenderRows = sexRows.Where(x => !string.IsNullOrWhiteSpace(x.sex) && x.sex != "-" && x.sex != "0" && !x.sex.Equals("Both", StringComparison.OrdinalIgnoreCase) && !x.sex.Equals("All", StringComparison.OrdinalIgnoreCase)).ToList();

                                        if (exactGenderRows.Any())

                                        {

                                            sexRows = exactGenderRows;

                                        }



                                        bool AgeMatches(LabResultDetailedNormalValuesModel x)

                                        {

                                            double af = x.agefrom ?? 0;

                                            double at = x.ageto ?? 0;

                                            string atType = NormAgeType(x.agetotype);

                                            string rtype = (x.agerangetype ?? "-").Trim();



                                            if (af == 0 && at == 0) return false;



                                            if (atType != "-" && !string.Equals(atType, agetype, StringComparison.OrdinalIgnoreCase)) return false;



                                            return rtype.ToLower() switch

                                            {

                                                "-" or "between" or "range" or "" => age >= af && age <= at,

                                                "<" or "less than" => age < at,

                                                "upto" or "<=" or "ÃƒÂ¢Ã¢â‚¬Â°Ã‚Â¤" => age <= at,

                                                ">" or "more than" => age > af,

                                                ">=" or "ÃƒÂ¢Ã¢â‚¬Â°Ã‚Â¥" => age >= af,

                                                _ => (af == 0 || age >= af) && (at == 0 || age <= at)

                                            };

                                        }



                                        // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ FIX: fallback chain now matches LIMS_Backend exactly ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â

                                        // age-matched rows within the sex group, then generic (0/0)

                                        // rows within the sex group, then all rows in the sex group.

                                        // It NEVER falls back to rows for a different sex.

                                        var matchingAgeRows = sexRows.Where(AgeMatches).ToList();

                                        if (!matchingAgeRows.Any())

                                        {

                                            matchingAgeRows = sexRows.Where(x => (x.agefrom ?? 0) == 0 && (x.ageto ?? 0) == 0).ToList();

                                        }

                                        if (!matchingAgeRows.Any())

                                        {

                                            matchingAgeRows = sexRows;

                                        }



                                        if (matchingAgeRows.Any())

                                        {

                                            it.NormalValues = this.BuildOutput(matchingAgeRows, spclist, isAgeBased: true);

                                        }

                                        // NOTE: no further fallback to testDnvRows here. If sexRows

                                        // is empty (no row matches the patient's sex at all), leave

                                        // NormalValues as-is rather than showing a range that

                                        // belongs to a different sex.

                                    }

                                }

                            }

                        }

                        else if (lrp1.resultvaluetype == "Text" || lrp1.resultvaluetype == "TN" || lrp1.resultvaluetype == "Text & Number")

                        {

                            var tnvMatch = lrt

                                .Where(x => x.testresultid == it.TestResultID

                                         && (x.mccode == it.MCCode || x.mccode == 0 || it.MCCode == 0)

                                         && (string.IsNullOrWhiteSpace(x.sex) || x.sex == "-"

                                             || string.Equals(x.sex, it.Gender, StringComparison.OrdinalIgnoreCase)

                                             || string.Equals(x.sex, "Both", StringComparison.OrdinalIgnoreCase)

                                             || string.Equals(x.sex, "All", StringComparison.OrdinalIgnoreCase)))

                                .OrderByDescending(x => string.Equals(x.sex, it.Gender, StringComparison.OrdinalIgnoreCase))

                                .ThenByDescending(x => x.mccode == it.MCCode)

                                .Select(x => x.normalvalue)

                                .FirstOrDefault() ?? "";



                            it.NormalValues = tnvMatch.Replace("\r\n", "<br/>").Replace("\n", "<br/>");

                        }



                        // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ ConclusionForFixedText fallback: if set on lab properties, include/append it

                        var fxtRaw = lrp1?.conclusionforfixedtext?.Trim();

                        if (!string.IsNullOrWhiteSpace(fxtRaw) && fxtRaw != "0")

                        {

                            var fxtVal = fxtRaw.Replace("\r\n", "<br/>").Replace("\n", "<br/>");

                            if (string.IsNullOrWhiteSpace(it.NormalValues))

                            {

                                it.NormalValues = fxtVal;

                            }

                            else if (!it.NormalValues.Contains(fxtRaw))

                            {

                                it.NormalValues = it.NormalValues + "<br/>" + fxtVal;

                            }

                        }

                    }

                }

                return dyn;

            }

            catch (Exception ex)

            {

                Console.WriteLine($"[SetNormalRanges] ERROR: {ex.Message}\n{ex.StackTrace}");

                return _dyn ?? new List<RawReportRow>();

            }

        }





        // =====================================================================

        // FULL METHOD 2: BuildOutput  (drop-in replacement)

        // Fix applied: the non-age-based branch now groups by sex with a header

        // per gender (collapsing a single-value group to one inline line),

        // matching LIMS_Backend's rendering instead of a flat per-row list.

        // =====================================================================



        public string BuildOutput(List<LabResultDetailedNormalValuesModel> data, IList<dynamic> fxd, bool isAgeBased = false)

        {

            try

            {

                if (data == null || !data.Any()) return string.Empty;

                var sb = new StringBuilder();



                static string FormatGenderName(string? sex)

                {

                    if (string.IsNullOrWhiteSpace(sex) || sex == "-" || sex == "0") return "";

                    string s = sex.Trim();

                    if (string.Equals(s, "m", StringComparison.OrdinalIgnoreCase)) return "Male";

                    if (string.Equals(s, "f", StringComparison.OrdinalIgnoreCase)) return "Female";

                    if (string.Equals(s, "b", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "both", StringComparison.OrdinalIgnoreCase)) return "Both";

                    if (string.Equals(s, "all", StringComparison.OrdinalIgnoreCase)) return "All";

                    return s;

                }



                static string FormatAgeString(LabResultDetailedNormalValuesModel item)

                {

                    double af = item.agefrom ?? 0;

                    double at = item.ageto ?? 0;

                    string unit = !string.IsNullOrWhiteSpace(item.agetotype) && item.agetotype != "-"

                        ? item.agetotype.Trim()

                        : (!string.IsNullOrWhiteSpace(item.agefromtype) && item.agefromtype != "-" ? item.agefromtype.Trim() : "Yrs");



                    if (af == 0 && at == 0) return "";



                    string op = (item.agerangetype ?? "-").Trim();



                    if (string.IsNullOrWhiteSpace(op) || op == "-" || op.Equals("Between", StringComparison.OrdinalIgnoreCase) || op.Equals("Normal", StringComparison.OrdinalIgnoreCase))

                    {

                        if (af == 0 && at > 0) return $"0 - {at} {unit}".Trim();

                        if (af > 0 && at == 0) return $"{af} {unit}".Trim();

                        if (af == at) return $"{af} {unit}".Trim();

                        return $"{af} - {at} {unit}".Trim();

                    }

                    else

                    {

                        if (af > 0 && at > 0 && af != at) return $"{af} - {at} {unit}".Trim();

                        double ageVal = af > 0 ? af : at;

                        return $"{op} {ageVal} {unit}".Trim();

                    }

                }



                string GetSpecialName(LabResultDetailedNormalValuesModel item)

                {

                    string specialName = "";

                    if (item.specialconditioncode.HasValue && item.specialconditioncode.Value != Guid.Empty && fxd != null)

                    {

                        foreach (var fxdRow in fxd)

                        {

                            var row = (IDictionary<string, object>)fxdRow;

                            if (row.TryGetValue("fxtcode", out var fc) && fc is Guid fGuid && fGuid == item.specialconditioncode.Value)

                            {

                                row.TryGetValue("fixedvalues", out var fv);

                                specialName = fv?.ToString() ?? "";

                                break;

                            }

                        }

                    }



                    if (string.IsNullOrWhiteSpace(specialName) && !string.IsNullOrWhiteSpace(item.agerangetype))

                    {

                        string ag = item.agerangetype.Trim();

                        string agClean = ag.Replace(" ", "");

                        if (ag != "-" && ag != "<" && ag != ">" && ag != "<=" && ag != ">=" && agClean != "0--" && agClean != "0-0" && !ag.Equals("Between", StringComparison.OrdinalIgnoreCase))

                        {

                            specialName = ag;

                        }

                    }



                    return specialName.Trim();

                }



                if (isAgeBased)

                {

                    foreach (var item in data)

                    {

                        string specialName = GetSpecialName(item);

                        string rangeValue = FormatDetailedRangeValue(item.rangetype, item.rangefrom, item.rangeto);



                        if (!string.IsNullOrWhiteSpace(specialName))

                        {

                            sb.AppendLine($"{rangeValue} : {specialName}");

                        }

                        else

                        {

                            sb.AppendLine(rangeValue);

                        }

                    }



                    return sb.ToString().Trim();

                }



                // Group strictly by Sex / Gender as stored in DB (when showagedbased is false),

                // matching LIMS_Backend's grouped-with-header rendering.

                var sexGroups = data

                    .OrderBy(x => x.sno)

                    .ThenBy(x => x.agefrom)

                    .ThenBy(x => x.ageto)

                    .GroupBy(x => string.IsNullOrWhiteSpace(x.sex) ? "-" : x.sex.Trim());



                foreach (var sexGroup in sexGroups)

                {

                    string rawGender = sexGroup.Key;

                    string genderName = FormatGenderName(rawGender);

                    bool showGenderHeader = !string.IsNullOrWhiteSpace(genderName) && genderName != "-";



                    var groupItems = sexGroup.ToList();



                    // Build the formatted text for each row in this gender group first

                    var lines = new List<string>();

                    foreach (var item in groupItems)

                    {

                        string specialName = GetSpecialName(item);

                        string rangeValue = FormatDetailedRangeValue(item.rangetype, item.rangefrom, item.rangeto);

                        string ageStr = FormatAgeString(item);



                        string line;

                        if (!string.IsNullOrWhiteSpace(ageStr) && !string.IsNullOrWhiteSpace(specialName))

                            line = $"{ageStr} : {rangeValue} : {specialName}";

                        else if (!string.IsNullOrWhiteSpace(ageStr))

                            line = $"{ageStr} : {rangeValue}";

                        else if (!string.IsNullOrWhiteSpace(specialName))

                            line = $"{rangeValue} : {specialName}";

                        else

                            line = rangeValue;



                        lines.Add(line);

                    }



                    // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Single value for this gender ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ inline it: "Male : 13 - 14"

                    // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Multiple values ÃƒÂ¢Ã¢â‚¬Â Ã¢â‚¬â„¢ keep header-then-stacked-lines format

                    if (showGenderHeader && lines.Count == 1)

                    {

                        sb.AppendLine($"{genderName} : {lines[0]}");

                    }

                    else

                    {

                        if (showGenderHeader)

                        {

                            sb.AppendLine(genderName);

                        }

                        foreach (var line in lines)

                        {

                            sb.AppendLine(line);

                        }

                    }

                }



                return sb.ToString().Trim();

            }

            catch

            {

                return string.Empty;

            }

        }





        // =====================================================================

        // UNCHANGED: RefRange and FormatDetailedRangeValue

        // Already byte-for-byte equivalent to LIMS_Backend ÃƒÂ¢Ã¢â€šÂ¬Ã¢â‚¬Â kept as-is, listed

        // here only for completeness so the whole pipeline is in one place.

        // =====================================================================



        public async Task<string> RefRange(string type, Double fr, Double tr, string fixedvalue)

        {

            if (fr == 0 && tr == 0 && string.IsNullOrWhiteSpace(fixedvalue)) return string.Empty;

            string refrange = "";

            string t = (type ?? "").Trim();

            if (string.IsNullOrWhiteSpace(t) || t == "-" || t.Equals("Between", StringComparison.OrdinalIgnoreCase))

            {

                refrange = (fr == tr || tr == 0) ? $"{fr}" : $"{fr} - {tr}";

            }

            else

            {

                double val = fr > 0 ? fr : tr;

                refrange = $"{t} {val}";

            }

            if (!string.IsNullOrEmpty(fixedvalue)) refrange += (fixedvalue.Length > 0 ? (": " + fixedvalue) : "");

            return refrange;

        }



        private static string FormatDetailedRangeValue(string? rangetype, double? rangefromVal, double? rangetoVal)

        {

            double rangefrom = rangefromVal ?? 0;

            double rangeto = rangetoVal ?? 0;

            string op = (rangetype ?? "").Trim();

            if (string.IsNullOrWhiteSpace(op) || op == "-" || op.Equals("Between", StringComparison.OrdinalIgnoreCase) || op.Equals("Normal", StringComparison.OrdinalIgnoreCase))

            {

                if (rangefrom > 0 && rangeto > 0) return rangefrom == rangeto ? $"{rangefrom}" : $"{rangefrom} - {rangeto}";

                if (rangefrom > 0 && rangeto == 0) return $"{rangefrom}";

                if (rangefrom == 0 && rangeto > 0) return $"0 - {rangeto}";

                return "";

            }

            double val = rangefrom > 0 ? rangefrom : rangeto;

            return $"{op} {val}";

        }



        public async Task<string?> PayModeStatementPDF(DateTime fromdate, DateTime todate, string tenant_code)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string paymodeSql = @"

                    SELECT pmcode, name 

                    FROM paymode_master 

                    WHERE tenant_code = @tenant_code 

                      AND COALESCE(deleted, false) = false 

                    ORDER BY orderno, pmcode";



                var paymodes = (await db.QueryAsync<PayModeHeader>(

                    paymodeSql,

                    new { tenant_code })).ToList();



                string sql = @"

                    WITH period_requests AS (

                        SELECT 

                            requestguid,

                            true AS is_created_in_period

                        FROM lab_request_master

                        WHERE tenant_code = @tenant_code

                          AND COALESCE(deleted, false) = false

                          AND requestdatetime >= @fromdate

                          AND requestdatetime < @todate + INTERVAL '1 day'

                        

                        UNION

                        

                        SELECT DISTINCT 

                            bcb.request_guid AS requestguid,

                            false AS is_created_in_period

                        FROM balancecollectionby bcb

                        JOIN lab_request_master lrm ON lrm.requestguid = bcb.request_guid

                        WHERE bcb.tenant_code = @tenant_code

                          AND COALESCE(bcb.deleted, false) = false

                          AND COALESCE(lrm.deleted, false) = false

                          AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromdate

                          AND COALESCE(bcb.collected_date, bcb.entereddate) < @todate + INTERVAL '1 day'

                          AND NOT (lrm.requestdatetime >= @fromdate AND lrm.requestdatetime < @todate + INTERVAL '1 day')

                    )

                    SELECT

                        lrm.requestsno                              AS sampleid,

                        DATE(CASE WHEN pr.is_created_in_period THEN lrm.requestdatetime ELSE pay.latest_collected_date END)::timestamp AS date,

                        COALESCE(cm.custcode, '')                    AS custcode,

                        lrm.name                                     AS patientname,

                        lrm.mobileno                                 AS mobile,

                        COALESCE(dm.name, '')                        AS referral,

                        

                        CASE WHEN pr.is_created_in_period THEN COALESCE(lrm.requestamount, 0) ELSE 0 END AS billedamount,

                        CASE WHEN pr.is_created_in_period THEN COALESCE(

                            COALESCE(lrm.discountamount, 0)

                            + COALESCE(lrm.ourdiscount, 0)

                            + COALESCE(lrm.specialdiscount, 0),

                        0) ELSE 0 END                               AS discountamount,

                        CASE WHEN pr.is_created_in_period THEN COALESCE(lrm.totalamount, 0) ELSE 0 END AS netamount,

                        

                        COALESCE(pay.period_paid, 0)                 AS paidamount,

                        COALESCE(

                            lrm.totalamount

                            - COALESCE(lrm.paidamount, 0)

                            - 0

                            - 0,

                        0)                                           AS balanceamount,

                        

                        COALESCE(pay.pmc1, 0)::int                   AS pmc1,

                        COALESCE(pay.pmc1_amount, 0)                 AS pmc1_amount,

                        COALESCE(pay.pmc2, 0)::int                   AS pmc2,

                        COALESCE(pay.pmc2_amount, 0)                 AS pmc2_amount,

                        COALESCE(pay.pmc3, 0)::int                   AS pmc3,

                        COALESCE(pay.pmc3_amount, 0)                 AS pmc3_amount

                    FROM period_requests pr

                    JOIN lab_request_master lrm ON lrm.requestguid = pr.requestguid

                    LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid

                    LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode

                    LEFT JOIN LATERAL (

                        SELECT

                            MAX(t.collected_date) AS latest_collected_date,

                            MAX(CASE WHEN t.rn = 1 THEN t.pmcode END) AS pmc1,

                            COALESCE(MAX(CASE WHEN t.rn = 1 THEN t.collected_amount END), 0) AS pmc1_amount,

                            MAX(CASE WHEN t.rn = 2 THEN t.pmcode END) AS pmc2,

                            COALESCE(MAX(CASE WHEN t.rn = 2 THEN t.collected_amount END), 0) AS pmc2_amount,

                            MAX(CASE WHEN t.rn = 3 THEN t.pmcode END) AS pmc3,

                            COALESCE(MAX(CASE WHEN t.rn = 3 THEN t.collected_amount END), 0) AS pmc3_amount,

                            COALESCE(SUM(t.collected_amount), 0) AS period_paid

                        FROM (

                            SELECT 

                                bcb_in.pmcode, 

                                SUM(bcb_in.collectedamount) AS collected_amount,

                                MAX(COALESCE(bcb_in.collected_date, bcb_in.entereddate)) AS collected_date,

                                ROW_NUMBER() OVER (ORDER BY SUM(bcb_in.collectedamount) DESC, bcb_in.pmcode) AS rn

                            FROM balancecollectionby bcb_in

                            WHERE bcb_in.request_guid = pr.requestguid

                              AND bcb_in.tenant_code = @tenant_code

                              AND COALESCE(bcb_in.deleted, false) = false

                              AND COALESCE(bcb_in.collected_date, bcb_in.entereddate) >= @fromdate

                              AND COALESCE(bcb_in.collected_date, bcb_in.entereddate) < @todate + INTERVAL '1 day'

                            GROUP BY bcb_in.pmcode

                        ) t

                    ) pay ON true

                    ORDER BY date ASC";



                var statements = (await db.QueryAsync<PayModeStatementModel>(

                    sql,

                    new { fromdate, todate, tenant_code })).ToList();



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name, address_line1, contact_number, contact_email

                      FROM mastertenant.tenants

                      WHERE tenant_code = @tenant_code",

                    new { tenant_code });



                var payload = new PayModeStatementRequest

                {

                    statements = statements,

                    paymodes = paymodes,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email

                };



                var client = _httpClientFactory.CreateClient("ReportServer");



                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/paymodereport/GetPayModeStatement", content);



                response.EnsureSuccessStatusCode();



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.PayModeStatementPDF: {ex.Message}");

                throw;

            }

        }



        private class RawSummaryRow

        {

            public DateTime date { get; set; }

            public int billed { get; set; }

            public decimal billedamount { get; set; }

            public decimal discountamount { get; set; }

            public decimal netamount { get; set; }

            public decimal paidamount { get; set; }

            public decimal balanceamount { get; set; }

            public int pmc1 { get; set; }

            public decimal pmc1_amount { get; set; }

            public int pmc2 { get; set; }

            public decimal pmc2_amount { get; set; }

            public int pmc3 { get; set; }

            public decimal pmc3_amount { get; set; }

        }



        public async Task<string?> PayModeSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string periodtype)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string paymodeSql = @"

                    SELECT pmcode, name 

                    FROM paymode_master 

                    WHERE tenant_code = @tenant_code 

                      AND COALESCE(deleted, false) = false 

                    ORDER BY orderno, pmcode";



                var paymodes = (await db.QueryAsync<PayModeHeader>(

                    paymodeSql,

                    new { tenant_code })).ToList();



                string sql = @"

                    WITH period_requests AS (

                        SELECT 

                            requestguid,

                            true AS is_created_in_period

                        FROM lab_request_master

                        WHERE tenant_code = @tenant_code

                          AND COALESCE(deleted, false) = false

                          AND requestdatetime >= @fromdate

                          AND requestdatetime < @todate + INTERVAL '1 day'

                        

                        UNION

                        

                        SELECT DISTINCT 

                            bcb.request_guid AS requestguid,

                            false AS is_created_in_period

                        FROM balancecollectionby bcb

                        JOIN lab_request_master lrm ON lrm.requestguid = bcb.request_guid

                        WHERE bcb.tenant_code = @tenant_code

                          AND COALESCE(bcb.deleted, false) = false

                          AND COALESCE(lrm.deleted, false) = false

                          AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromdate

                          AND COALESCE(bcb.collected_date, bcb.entereddate) < @todate + INTERVAL '1 day'

                          AND NOT (lrm.requestdatetime >= @fromdate AND lrm.requestdatetime < @todate + INTERVAL '1 day')

                    )

                    SELECT

                        DATE(CASE WHEN pr.is_created_in_period THEN lrm.requestdatetime ELSE pay.latest_collected_date END)::timestamp AS date,

                        CASE WHEN pr.is_created_in_period THEN 1 ELSE 0 END AS billed,

                        CASE WHEN pr.is_created_in_period THEN COALESCE(lrm.requestamount, 0) ELSE 0 END AS billedamount,

                        CASE WHEN pr.is_created_in_period THEN COALESCE(

                            COALESCE(lrm.discountamount, 0)

                            + COALESCE(lrm.ourdiscount, 0)

                            + COALESCE(lrm.specialdiscount, 0),

                        0) ELSE 0 END                               AS discountamount,

                        CASE WHEN pr.is_created_in_period THEN COALESCE(lrm.totalamount, 0) ELSE 0 END AS netamount,

                        

                        COALESCE(pay.period_paid, 0)                 AS paidamount,

                        COALESCE(

                            lrm.totalamount

                            - COALESCE(lrm.paidamount, 0)

                            - 0

                            - 0,

                        0)                                           AS balanceamount,

                        

                        COALESCE(pay.pmc1, 0)::int                   AS pmc1,

                        COALESCE(pay.pmc1_amount, 0)                 AS pmc1_amount,

                        COALESCE(pay.pmc2, 0)::int                   AS pmc2,

                        COALESCE(pay.pmc2_amount, 0)                 AS pmc2_amount,

                        COALESCE(pay.pmc3, 0)::int                   AS pmc3,

                        COALESCE(pay.pmc3_amount, 0)                 AS pmc3_amount

                    FROM period_requests pr

                    JOIN lab_request_master lrm ON lrm.requestguid = pr.requestguid

                    LEFT JOIN LATERAL (

                        SELECT

                            MAX(t.collected_date) AS latest_collected_date,

                            MAX(CASE WHEN t.rn = 1 THEN t.pmcode END) AS pmc1,

                            COALESCE(MAX(CASE WHEN t.rn = 1 THEN t.collected_amount END), 0) AS pmc1_amount,

                            MAX(CASE WHEN t.rn = 2 THEN t.pmcode END) AS pmc2,

                            COALESCE(MAX(CASE WHEN t.rn = 2 THEN t.collected_amount END), 0) AS pmc2_amount,

                            MAX(CASE WHEN t.rn = 3 THEN t.pmcode END) AS pmc3,

                            COALESCE(MAX(CASE WHEN t.rn = 3 THEN t.collected_amount END), 0) AS pmc3_amount,

                            COALESCE(SUM(t.collected_amount), 0) AS period_paid

                        FROM (

                            SELECT 

                                bcb_in.pmcode, 

                                SUM(bcb_in.collectedamount) AS collected_amount,

                                MAX(COALESCE(bcb_in.collected_date, bcb_in.entereddate)) AS collected_date,

                                ROW_NUMBER() OVER (ORDER BY SUM(bcb_in.collectedamount) DESC, bcb_in.pmcode) AS rn

                            FROM balancecollectionby bcb_in

                            WHERE bcb_in.request_guid = pr.requestguid

                              AND bcb_in.tenant_code = @tenant_code

                              AND COALESCE(bcb_in.deleted, false) = false

                              AND COALESCE(bcb_in.collected_date, bcb_in.entereddate) >= @fromdate

                              AND COALESCE(bcb_in.collected_date, bcb_in.entereddate) < @todate + INTERVAL '1 day'

                            GROUP BY bcb_in.pmcode

                        ) t

                    ) pay ON true";



                var rawRows = (await db.QueryAsync<RawSummaryRow>(

                    sql,

                    new { fromdate, todate, tenant_code })).ToList();



                Func<DateTime, DateTime> groupKeySelector = d => d.Date;

                if (string.Equals(periodtype, "month-wise", StringComparison.OrdinalIgnoreCase))

                {

                    groupKeySelector = d => new DateTime(d.Year, d.Month, 1);

                }

                else if (string.Equals(periodtype, "year-wise", StringComparison.OrdinalIgnoreCase))

                {

                    groupKeySelector = d => new DateTime(d.Year, 1, 1);

                }



                var grouped = rawRows

                    .GroupBy(r => groupKeySelector(r.date))

                    .OrderBy(g => g.Key)

                    .Select(g =>

                    {

                        var summaryModel = new PayModeSummaryModel

                        {

                            date = g.Key,

                            billed = g.Sum(x => x.billed),

                            billedamount = g.Sum(x => x.billedamount),

                            discountamount = g.Sum(x => x.discountamount),

                            netamount = g.Sum(x => x.netamount),

                            paidamount = g.Sum(x => x.paidamount),

                            balanceamount = g.Sum(x => x.balanceamount),

                            paymode_amounts = new List<PayModeAmountModel>()

                        };



                        foreach (var pm in paymodes)

                        {

                            decimal totalPm = g.Sum(x =>

                                (x.pmc1 == pm.pmcode ? x.pmc1_amount : 0) +

                                (x.pmc2 == pm.pmcode ? x.pmc2_amount : 0) +

                                (x.pmc3 == pm.pmcode ? x.pmc3_amount : 0)

                            );

                            summaryModel.paymode_amounts.Add(new PayModeAmountModel

                            {

                                pmcode = pm.pmcode,

                                amount = totalPm

                            });

                        }



                        return summaryModel;

                    })

                    .ToList();



                var companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>(

                    @"SELECT legal_name, address_line1, contact_number, contact_email

                      FROM mastertenant.tenants

                      WHERE tenant_code = @tenant_code",

                    new { tenant_code });



                var payload = new PayModeSummaryRequest

                {

                    summary = grouped,

                    paymodes = paymodes,

                    fromdate = fromdate,

                    todate = todate,

                    CompanyName = companyInfo?.legal_name,

                    CompanyAddress = companyInfo?.address_line1,

                    CompanyContactNo = companyInfo?.contact_number,

                    CompanyEmail = companyInfo?.contact_email,

                    periodtype = periodtype

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/paymodereport/GetPayModeSummary", content);

                response.EnsureSuccessStatusCode();



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.PayModeSummaryPDF: {ex.Message}");

                throw;

            }

        }



        public async Task<string> OPCasesheetPDF(Guid sheet_id, string tenant_code, bool? isletterhead = false)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string mainSql = @"

                    SELECT 

                        cs.sheet_id, cs.op_id, cs.ip_id, cs.custid, cs.dcode, cs.visit_date::timestamp AS CaseSheetVisitDate,

                        cs.chief_complaint AS ChiefComplaint, cs.symptoms AS Symptoms, cs.examination AS Examination, 

                        cs.advise AS Advise, cs.notes AS Notes, cs.followup_date::timestamp AS FollowupDate, cs.followup_notes AS FollowupNotes,

                        c.name AS PatientName, c.gender, c.mobile AS MobileNo,

                        CONCAT_WS(', ', NULLIF(c.street, ''), NULLIF(c.area, ''), NULLIF(c.city, ''), NULLIF(c.state, ''), NULLIF(c.zipcode, '')) AS Address,
                        c.area AS AreaName,
                        c.area AS Area,
                        c.street AS Street,
                        c.city AS City,
                        c.zipcode AS Pincode,

                        c.ageyears, c.agemonths, c.agedays,

                        COALESCE(NULLIF(c.custcode::text, ''), NULLIF(c.bhcustcode::text, ''), NULLIF(c.customermanualcode::text, ''), c.custid::text, '') AS PatientId,

                        opr.op_no AS VisitNo,

                        opr.visit_date::timestamp AS VisitDate,

                        COALESCE(NULLIF(dm.name, ''), NULLIF(dm.doctorfullname, ''), NULLIF(dm.shortname, ''), '') AS DoctorName,
                        COALESCE(NULLIF(dm.name, ''), NULLIF(dm.doctorfullname, ''), NULLIF(dm.shortname, ''), '') AS Doctor,
                        COALESCE(NULLIF(dm.name, ''), NULLIF(dm.doctorfullname, ''), NULLIF(dm.shortname, ''), '') AS Consultant,

                        bm.name AS BranchName,

                        t.legal_name AS CompanyName,

                        CONCAT_WS(', ', NULLIF(t.address_line1, ''), NULLIF(t.address_line2, ''), NULLIF(t.city, ''), NULLIF(t.state, ''), NULLIF(t.pincode, '')) AS CompanyAddress,

                        t.contact_number AS CompanyContactNo,

                        t.contact_email AS CompanyEmail

                    FROM op_case_sheet cs

                    LEFT JOIN customerdb.customer_master c ON c.custid = cs.custid

                    LEFT JOIN op_registration opr ON opr.op_id = cs.op_id

                    LEFT JOIN doctor_master dm ON dm.dcode = COALESCE(NULLIF(cs.dcode, 0), NULLIF(opr.dcode, 0), NULLIF(c.dcode, 0)) AND (dm.tenant_code = cs.tenant_code OR dm.tenant_code IS NULL OR dm.tenant_code = '0' OR dm.tenant_code = '')

                    LEFT JOIN mastertenant.tenants t ON t.tenant_code = cs.tenant_code

                    LEFT JOIN mastertenant.branch_master bm ON bm.bh_code = c.bhcode

                    WHERE cs.sheet_id = CAST(@sheet_id AS uuid)

                      AND cs.tenant_code = @tenant_code

                      AND cs.isdeleted = false

                    LIMIT 1";



                var casesheet = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(

                    mainSql, new { sheet_id = sheet_id.ToString(), tenant_code });
                if (casesheet != null)
                {
                    casesheet.FollowupDate = AppTimeZoneHelper.ToLocalTimeSafe(casesheet.FollowupDate);
                    casesheet.VisitDate = AppTimeZoneHelper.ToLocalTimeSafe(casesheet.VisitDate);

                    casesheet.Doctor = casesheet.DoctorName;
                    casesheet.Consultant = casesheet.DoctorName;
                }



                if (casesheet == null)

                    throw new Exception("Casesheet not found");



                if (string.IsNullOrWhiteSpace(casesheet.PatientId) && casesheet.custid > 0)

                {

                    casesheet.PatientId = casesheet.custid.ToString();

                }



                casesheet.ReportHeader = "OUT PATIENT CASE SHEET";

                casesheet.Age = $"{casesheet.ageyears} Y / {casesheet.agemonths} M / {casesheet.agedays} D";



                // Child Lists

                string symptomsSql = @"

                    SELECT sno, symptom_text AS SymptomText, duration, severity, notes

                    FROM op_case_sheet_symptoms

                    WHERE sheet_id = CAST(@sheet_id AS uuid) AND tenant_code = @tenant_code

                    ORDER BY sno";

                casesheet.SymptomsList = (await db.QueryAsync<CasesheetSymptomItemDto>(

                    symptomsSql, new { sheet_id = sheet_id.ToString(), tenant_code })).ToList();



                string diagSql = @"

                    SELECT sno, icd_code AS IcdCode, icd_description AS IcdDescription, diagnosis_text AS DiagnosisText,

                           diagnosis_type AS DiagnosisType, condition_type AS ConditionType, severity, status

                    FROM op_case_sheet_diagnosis

                    WHERE sheet_id = CAST(@sheet_id AS uuid) AND tenant_code = @tenant_code

                    ORDER BY sno";

                casesheet.DiagnosisList = (await db.QueryAsync<CasesheetDiagnosisItemDto>(

                    diagSql, new { sheet_id = sheet_id.ToString(), tenant_code })).ToList();



                var queryParams = new
                {
                    sheet_id = sheet_id.ToString(),
                    op_id = casesheet.op_id?.ToString(),
                    custid = casesheet.custid,
                    visit_date = casesheet.CaseSheetVisitDate ?? casesheet.VisitDate,
                    tenant_code
                };

                string presSql = @"
                    SELECT sno, drug_name AS DrugName, 
                           COALESCE(NULLIF(generic_name, ''), drug_name) AS GenericName,
                           generic_name AS Composition,
                           drug_name AS MedicineName,
                           morning, afternoon, evening, night,
                           frequency AS Frequency, dose_unit AS DoseUnit,
                           before_food AS BeforeFood, after_food AS AfterFood, days, qty, route, notes
                    FROM op_prescription_detail
                    WHERE pr_id IN (
                        SELECT pr_id FROM op_prescription_master 
                        WHERE (
                            (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                            OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                            OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                        )
                        AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                        AND COALESCE(isdeleted, false) = false
                    )
                    AND COALESCE(isdeleted, false) = false
                    ORDER BY pr_id, sno";

                casesheet.PrescriptionList = (await db.QueryAsync<CasesheetPrescriptionItemDto>(
                    presSql, queryParams)).ToList();

                if (casesheet.PrescriptionList.Count == 0 && casesheet.custid > 0)
                {
                    casesheet.PrescriptionList = (await db.QueryAsync<CasesheetPrescriptionItemDto>(@"
                        SELECT sno, drug_name AS DrugName, 
                               COALESCE(NULLIF(generic_name, ''), drug_name) AS GenericName,
                               generic_name AS Composition,
                               drug_name AS MedicineName,
                               morning, afternoon, evening, night,
                               frequency AS Frequency, dose_unit AS DoseUnit,
                               before_food AS BeforeFood, after_food AS AfterFood, days, qty, route, notes
                        FROM op_prescription_detail
                        WHERE pr_id IN (
                            SELECT pr_id FROM op_prescription_master 
                            WHERE custid = @custid
                              AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                              AND COALESCE(isdeleted, false) = false
                            ORDER BY created_at DESC LIMIT 1
                        )
                        AND COALESCE(isdeleted, false) = false
                        ORDER BY sno", queryParams)).ToList();
                }

                int presSeq = 1;
                foreach (var p in casesheet.PrescriptionList)
                {
                    p.Sno = presSeq++;
                }

                string invSql = @"
                    SELECT sno, test_name AS TestName, test_category AS TestCategory, quantity
                    FROM op_investigation_detail
                    WHERE inv_id IN (
                        SELECT inv_id FROM op_investigation_master 
                        WHERE (
                            (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                            OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                            OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                        )
                        AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                        AND COALESCE(isdeleted, false) = false
                    )
                    AND COALESCE(isdeleted, false) = false
                    ORDER BY inv_id, sno";

                casesheet.InvestigationList = (await db.QueryAsync<CasesheetInvestigationItemDto>(
                    invSql, queryParams)).ToList();

                if (casesheet.InvestigationList.Count == 0 && casesheet.custid > 0)
                {
                    casesheet.InvestigationList = (await db.QueryAsync<CasesheetInvestigationItemDto>(@"
                        SELECT sno, test_name AS TestName, test_category AS TestCategory, quantity
                        FROM op_investigation_detail
                        WHERE inv_id IN (
                            SELECT inv_id FROM op_investigation_master 
                            WHERE custid = @custid
                              AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                              AND COALESCE(isdeleted, false) = false
                            ORDER BY created_at DESC LIMIT 1
                        )
                        AND COALESCE(isdeleted, false) = false
                        ORDER BY sno", queryParams)).ToList();
                }



                // Fetch patient vitals

                CasesheetReportPdfModel? vitals = null;

                if (casesheet.op_id.HasValue && casesheet.op_id != Guid.Empty)

                {

                    string vitalsSql = @"

                        SELECT 

                            height_cm, weight_kg, bmi, temperature_f, pulse_rate, respiratory_rate, bp_systolic, bp_diastolic, spo2,

                            sugar_level, pain_scale, waist_cm, hip_cm, pedal_oedema, jvp, cvs, rs, cns, abdomen,

                            cardiac_monitor, cd_echo, blood_chemistry, allergy_notes, hba1c, ecg_notes, head_circumference_cm

                        FROM patient_vitals

                        WHERE op_id = CAST(@op_id AS uuid) AND tenant_code = @tenant_code AND isdeleted = false

                        LIMIT 1";

                    vitals = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(

                        vitalsSql, new { op_id = casesheet.op_id, tenant_code });

                }



                // Fallback to fetch by custid if not found by op_id

                if (vitals == null && casesheet.custid > 0)

                {

                    string fallbackVitalsSql = @"

                        SELECT 

                            height_cm, weight_kg, bmi, temperature_f, pulse_rate, respiratory_rate, bp_systolic, bp_diastolic, spo2,

                            sugar_level, pain_scale, waist_cm, hip_cm, pedal_oedema, jvp, cvs, rs, cns, abdomen,

                            cardiac_monitor, cd_echo, blood_chemistry, allergy_notes, hba1c, ecg_notes, head_circumference_cm

                        FROM patient_vitals

                        WHERE custid = @custid AND tenant_code = @tenant_code AND isdeleted = false

                        ORDER BY created_at DESC

                        LIMIT 1";

                    vitals = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(

                        fallbackVitalsSql, new { custid = casesheet.custid, tenant_code });

                }



                if (vitals != null)

                {

                    casesheet.height_cm = vitals.height_cm;

                    casesheet.weight_kg = vitals.weight_kg;

                    casesheet.bmi = vitals.bmi;

                    casesheet.temperature_f = vitals.temperature_f;

                    casesheet.pulse_rate = vitals.pulse_rate;

                    casesheet.respiratory_rate = vitals.respiratory_rate;

                    casesheet.bp_systolic = vitals.bp_systolic;

                    casesheet.bp_diastolic = vitals.bp_diastolic;

                    casesheet.spo2 = vitals.spo2;

                    casesheet.sugar_level = vitals.sugar_level;

                    casesheet.pain_scale = vitals.pain_scale;

                    casesheet.waist_cm = vitals.waist_cm;

                    casesheet.hip_cm = vitals.hip_cm;

                    casesheet.pedal_oedema = vitals.pedal_oedema;

                    casesheet.jvp = vitals.jvp;

                    casesheet.cvs = vitals.cvs;

                    casesheet.rs = vitals.rs;

                    casesheet.cns = vitals.cns;

                    casesheet.abdomen = vitals.abdomen;

                    casesheet.cardiac_monitor = vitals.cardiac_monitor;

                    casesheet.cd_echo = vitals.cd_echo;

                    casesheet.blood_chemistry = vitals.blood_chemistry;

                    casesheet.allergy_notes = vitals.allergy_notes;

                    casesheet.hba1c = vitals.hba1c;

                    casesheet.ecg_notes = vitals.ecg_notes;

                    casesheet.head_circumference_cm = vitals.head_circumference_cm;

                    if (vitals.bp_systolic.HasValue && vitals.bp_diastolic.HasValue)
                        casesheet.bp = $"{vitals.bp_systolic}/{vitals.bp_diastolic}";
                    else if (vitals.bp_systolic.HasValue)
                        casesheet.bp = vitals.bp_systolic.ToString();

                    if (vitals.pulse_rate.HasValue)
                        casesheet.pulse = vitals.pulse_rate.ToString();

                    if (vitals.temperature_f.HasValue)
                        casesheet.temp = vitals.temperature_f.Value.ToString("0.#");

                    if (vitals.height_cm.HasValue)
                        casesheet.height = vitals.height_cm.Value.ToString("0.#");

                    if (vitals.weight_kg.HasValue)
                        casesheet.weight = vitals.weight_kg.Value.ToString("0.#");

                }



                // Fetch Prescription Remarks
                var presMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                    @"SELECT pr_code AS PrNo, pr_code AS PrescriptionNo, topremarks, bottonremarks FROM op_prescription_master 
                      WHERE (
                          (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                          OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                          OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                      )
                      AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                      AND COALESCE(isdeleted, false) = false 
                      ORDER BY created_at DESC LIMIT 1", queryParams);

                if (presMst == null && casesheet.custid > 0)
                {
                    presMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        @"SELECT pr_code AS PrNo, pr_code AS PrescriptionNo, topremarks, bottonremarks FROM op_prescription_master 
                          WHERE custid = @custid
                            AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                            AND COALESCE(isdeleted, false) = false 
                          ORDER BY created_at DESC LIMIT 1", queryParams);
                }

                if (presMst != null)
                {
                    casesheet.PrNo = presMst.PrNo;
                    casesheet.PrescriptionNo = presMst.PrescriptionNo;
                    casesheet.topremarks = presMst.topremarks;
                    casesheet.bottonremarks = presMst.bottonremarks;
                }

                // Fetch Investigation Remarks/Urgency
                var invMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                    @"SELECT notes AS InvestigationNotes, is_urgent AS IsInvestigationUrgent FROM op_investigation_master 
                      WHERE (
                          (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                          OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                          OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                      )
                      AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                      AND COALESCE(isdeleted, false) = false 
                      LIMIT 1", queryParams);

                if (invMst == null && casesheet.custid > 0)
                {
                    invMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        @"SELECT notes AS InvestigationNotes, is_urgent AS IsInvestigationUrgent FROM op_investigation_master 
                          WHERE custid = @custid
                            AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                            AND COALESCE(isdeleted, false) = false 
                          LIMIT 1", queryParams);
                }

                if (invMst != null)
                {
                    casesheet.InvestigationNotes = invMst.InvestigationNotes;
                    casesheet.IsInvestigationUrgent = invMst.IsInvestigationUrgent;
                }


                byte[]? logoImage = null;

                var lsConfig = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(
                    @"SELECT * FROM lab_settings WHERE tenant_code = @tenant_code AND COALESCE(deleted, false) = false ORDER BY bh_code LIMIT 1",
                    new { tenant_code });

                // ÃƒÂ¢Ã…â€œÃ¢â‚¬Â¦ Logo now comes from lab_settings.logo_path (fallback: tenants.logo_url)
                logoImage = await LoadLogoImageAsync(tenant_code, existingConfig: lsConfig, existingDb: db);



                if (lsConfig == null || (string.IsNullOrWhiteSpace(lsConfig.header_path) && string.IsNullOrWhiteSpace(lsConfig.header_image_path) && string.IsNullOrWhiteSpace(lsConfig.footer_path) && string.IsNullOrWhiteSpace(lsConfig.footer_image_path)))

                {

                    var fallbackLs = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(

                        @"SELECT * FROM lab_settings 

                          WHERE tenant_code = @tenant_code AND COALESCE(deleted, false) = false 

                            AND (header_path IS NOT NULL OR header_image_path IS NOT NULL OR footer_path IS NOT NULL OR footer_image_path IS NOT NULL) 

                          LIMIT 1",

                        new { tenant_code });

                    if (fallbackLs != null) lsConfig = fallbackLs;

                }



                string? hKey = !string.IsNullOrWhiteSpace(lsConfig?.hospital_header_path) ? lsConfig.hospital_header_path : (!string.IsNullOrWhiteSpace(lsConfig?.header_path) ? lsConfig.header_path : lsConfig?.header_image_path);

                string? fKey = !string.IsNullOrWhiteSpace(lsConfig?.hospital_footer_path) ? lsConfig.hospital_footer_path : (!string.IsNullOrWhiteSpace(lsConfig?.footer_path) ? lsConfig.footer_path : lsConfig?.footer_image_path);



                bool showHeaderFooter = lsConfig?.show_op_casesheet_header_footer_image ?? lsConfig?.show_casesheet_header_footer_image ?? lsConfig?.show_report_header_footer_image ?? true;

                if (!string.IsNullOrWhiteSpace(hKey) || !string.IsNullOrWhiteSpace(fKey))

                {

                    if (!lsConfig.show_op_casesheet_header_footer_image.HasValue) showHeaderFooter = true;

                }



                byte[]? headerImage = null;

                byte[]? footerImage = null;



                if (showHeaderFooter && lsConfig != null)

                {

                    if (!string.IsNullOrWhiteSpace(hKey))

                    {

                        try { var hRes = await _s3Service.DownloadAsync(hKey); if (hRes.HasValue) headerImage = hRes.Value.Data; } catch { }

                    }

                    if (!string.IsNullOrWhiteSpace(fKey))

                    {

                        try { var fRes = await _s3Service.DownloadAsync(fKey); if (fRes.HasValue) footerImage = fRes.Value.Data; } catch { }

                    }

                }



                var payload = new CasesheetReportRequest

                {

                    CasesheetData = casesheet,

                    LogoImage = logoImage,

                    IsLetterhead = isletterhead ?? false,

                    HeaderImage = headerImage,

                    FooterImage = footerImage,

                    show_header_footer_image = showHeaderFooter,

                    TenantId = tenant_code

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/casesheet/getopcasesheet", content);

                response.EnsureSuccessStatusCode();



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.OPCasesheetPDF: {ex.Message}");

                throw;

            }

        }



        public async Task<string> IPCasesheetPDF(Guid sheet_id, string tenant_code, bool? isletterhead = false)

        {

            try

            {

                using IDbConnection db = new NpgsqlConnection(_conn);



                string mainSql = @"

                    SELECT 

                        cs.sheet_id, cs.op_id, cs.ip_id, cs.custid, cs.dcode, cs.visit_date::timestamp AS CaseSheetVisitDate,

                        cs.chief_complaint AS ChiefComplaint, cs.symptoms AS Symptoms, cs.examination AS Examination, 

                        cs.advise AS Advise, cs.notes AS Notes, cs.followup_date::timestamp AS FollowupDate, cs.followup_notes AS FollowupNotes,

                        c.name AS PatientName, c.gender, c.mobile AS MobileNo,

                        CONCAT_WS(', ', NULLIF(c.street, ''), NULLIF(c.area, ''), NULLIF(c.city, ''), NULLIF(c.state, ''), NULLIF(c.zipcode, '')) AS Address,
                        c.area AS AreaName,
                        c.area AS Area,
                        c.street AS Street,
                        c.city AS City,
                        c.zipcode AS Pincode,

                        c.ageyears, c.agemonths, c.agedays,

                        COALESCE(NULLIF(c.custcode::text, ''), NULLIF(c.bhcustcode::text, ''), NULLIF(c.customermanualcode::text, ''), c.custid::text, '') AS PatientId,

                        COALESCE(NULLIF(ipr.ip_no, ''), NULLIF(ipm.patcode, ''), NULLIF(opr.op_no, ''), c.custcode::text, c.custid::text) AS VisitNo,

                        COALESCE(ipr.admitdate, ipm.regdate, opr.visit_date, cs.visit_date)::timestamp AS VisitDate,

                        COALESCE(NULLIF(ipr.bedcode::text, ''), ipm.bedcode::text) AS BedNo,

                        COALESCE(NULLIF(dm.name, ''), NULLIF(dm.doctorfullname, ''), NULLIF(dm.shortname, ''), '') AS DoctorName,
                        COALESCE(NULLIF(dm.name, ''), NULLIF(dm.doctorfullname, ''), NULLIF(dm.shortname, ''), '') AS Doctor,
                        COALESCE(NULLIF(dm.name, ''), NULLIF(dm.doctorfullname, ''), NULLIF(dm.shortname, ''), '') AS Consultant,

                        bm.name AS BranchName,

                        t.legal_name AS CompanyName,

                        CONCAT_WS(', ', NULLIF(t.address_line1, ''), NULLIF(t.address_line2, ''), NULLIF(t.city, ''), NULLIF(t.state, ''), NULLIF(t.pincode, '')) AS CompanyAddress,

                        t.contact_number AS CompanyContactNo,

                        t.contact_email AS CompanyEmail

                    FROM op_case_sheet cs

                    LEFT JOIN customerdb.customer_master c ON c.custid = cs.custid

                    LEFT JOIN ip_registration ipr ON ipr.ip_id = cs.ip_id

                    LEFT JOIN op_registration opr ON opr.op_id = cs.op_id

                    LEFT JOIN inpatient_master ipm ON ipm.patcode = c.custcode

                    LEFT JOIN doctor_master dm ON dm.dcode = COALESCE(NULLIF(cs.dcode, 0), NULLIF(ipr.dcode, 0), NULLIF(opr.dcode, 0), NULLIF(c.dcode, 0)) AND (dm.tenant_code = cs.tenant_code OR dm.tenant_code IS NULL OR dm.tenant_code = '0' OR dm.tenant_code = '')

                    LEFT JOIN mastertenant.tenants t ON t.tenant_code = cs.tenant_code

                    LEFT JOIN mastertenant.branch_master bm ON bm.bh_code = c.bhcode

                    WHERE cs.sheet_id = CAST(@sheet_id AS uuid)

                      AND cs.tenant_code = @tenant_code

                      AND cs.isdeleted = false

                    LIMIT 1";



                var casesheet = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(

                    mainSql, new { sheet_id = sheet_id.ToString(), tenant_code });
                if (casesheet != null)
                {
                    casesheet.FollowupDate = AppTimeZoneHelper.ToLocalTimeSafe(casesheet.FollowupDate);
                    casesheet.VisitDate = AppTimeZoneHelper.ToLocalTimeSafe(casesheet.VisitDate);

                    casesheet.Doctor = casesheet.DoctorName;
                    casesheet.Consultant = casesheet.DoctorName;
                }



                if (casesheet == null)

                    throw new Exception("Casesheet not found");



                if (string.IsNullOrWhiteSpace(casesheet.PatientId) && casesheet.custid > 0)

                {

                    casesheet.PatientId = casesheet.custid.ToString();

                }



                casesheet.ReportHeader = "IN PATIENT CASE SHEET";

                casesheet.Age = $"{casesheet.ageyears} Y / {casesheet.agemonths} M / {casesheet.agedays} D";



                // Child Lists

                string symptomsSql = @"

                    SELECT sno, symptom_text AS SymptomText, duration, severity, notes

                    FROM op_case_sheet_symptoms

                    WHERE sheet_id = CAST(@sheet_id AS uuid) AND tenant_code = @tenant_code

                    ORDER BY sno";

                casesheet.SymptomsList = (await db.QueryAsync<CasesheetSymptomItemDto>(

                    symptomsSql, new { sheet_id = sheet_id.ToString(), tenant_code })).ToList();



                string diagSql = @"

                    SELECT sno, icd_code AS IcdCode, icd_description AS IcdDescription, diagnosis_text AS DiagnosisText,

                           diagnosis_type AS DiagnosisType, condition_type AS ConditionType, severity, status

                    FROM op_case_sheet_diagnosis

                    WHERE sheet_id = CAST(@sheet_id AS uuid) AND tenant_code = @tenant_code

                    ORDER BY sno";

                casesheet.DiagnosisList = (await db.QueryAsync<CasesheetDiagnosisItemDto>(

                    diagSql, new { sheet_id = sheet_id.ToString(), tenant_code })).ToList();



                var ipQueryParams = new
                {
                    sheet_id = sheet_id.ToString(),
                    op_id = casesheet.op_id?.ToString(),
                    ip_id = casesheet.ip_id?.ToString(),
                    custid = casesheet.custid,
                    visit_date = casesheet.CaseSheetVisitDate ?? casesheet.VisitDate,
                    tenant_code
                };

                string presSql = @"
                    SELECT sno, drug_name AS DrugName, 
                           COALESCE(NULLIF(generic_name, ''), drug_name) AS GenericName,
                           generic_name AS Composition,
                           drug_name AS MedicineName,
                           morning, afternoon, evening, night,
                           frequency AS Frequency, dose_unit AS DoseUnit,
                           before_food AS BeforeFood, after_food AS AfterFood, days, qty, route, notes
                    FROM op_prescription_detail
                    WHERE pr_id IN (
                        SELECT pr_id FROM op_prescription_master 
                        WHERE (
                            (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                            OR (@ip_id IS NOT NULL AND ip_id = CAST(@ip_id AS uuid))
                            OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                            OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                        )
                        AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                        AND COALESCE(isdeleted, false) = false
                    )
                    AND COALESCE(isdeleted, false) = false
                    ORDER BY pr_id, sno";

                casesheet.PrescriptionList = (await db.QueryAsync<CasesheetPrescriptionItemDto>(
                    presSql, ipQueryParams)).ToList();

                if (casesheet.PrescriptionList.Count == 0 && casesheet.custid > 0)
                {
                    casesheet.PrescriptionList = (await db.QueryAsync<CasesheetPrescriptionItemDto>(@"
                        SELECT sno, drug_name AS DrugName, 
                               COALESCE(NULLIF(generic_name, ''), drug_name) AS GenericName,
                               generic_name AS Composition,
                               drug_name AS MedicineName,
                               morning, afternoon, evening, night,
                               frequency AS Frequency, dose_unit AS DoseUnit,
                               before_food AS BeforeFood, after_food AS AfterFood, days, qty, route, notes
                        FROM op_prescription_detail
                        WHERE pr_id IN (
                            SELECT pr_id FROM op_prescription_master 
                            WHERE custid = @custid
                              AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                              AND COALESCE(isdeleted, false) = false
                            ORDER BY created_at DESC LIMIT 1
                        )
                        AND COALESCE(isdeleted, false) = false
                        ORDER BY sno", ipQueryParams)).ToList();
                }

                int ipPresSeq = 1;
                foreach (var p in casesheet.PrescriptionList)
                {
                    p.Sno = ipPresSeq++;
                }

                string invSql = @"
                    SELECT sno, test_name AS TestName, test_category AS TestCategory, quantity
                    FROM op_investigation_detail
                    WHERE inv_id IN (
                        SELECT inv_id FROM op_investigation_master 
                        WHERE (
                            (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                            OR (@ip_id IS NOT NULL AND ip_id = CAST(@ip_id AS uuid))
                            OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                            OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                        )
                        AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                        AND COALESCE(isdeleted, false) = false
                    )
                    AND COALESCE(isdeleted, false) = false
                    ORDER BY inv_id, sno";

                casesheet.InvestigationList = (await db.QueryAsync<CasesheetInvestigationItemDto>(
                    invSql, ipQueryParams)).ToList();

                if (casesheet.InvestigationList.Count == 0 && casesheet.custid > 0)
                {
                    casesheet.InvestigationList = (await db.QueryAsync<CasesheetInvestigationItemDto>(@"
                        SELECT sno, test_name AS TestName, test_category AS TestCategory, quantity
                        FROM op_investigation_detail
                        WHERE inv_id IN (
                            SELECT inv_id FROM op_investigation_master 
                            WHERE custid = @custid
                              AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                              AND COALESCE(isdeleted, false) = false
                            ORDER BY created_at DESC LIMIT 1
                        )
                        AND COALESCE(isdeleted, false) = false
                        ORDER BY sno", ipQueryParams)).ToList();
                }



                // Fetch patient vitals

                CasesheetReportPdfModel? vitals = null;

                if (casesheet.op_id.HasValue && casesheet.op_id != Guid.Empty)

                {

                    string vitalsSql = @"

                        SELECT 

                            height_cm, weight_kg, bmi, temperature_f, pulse_rate, respiratory_rate, bp_systolic, bp_diastolic, spo2,

                            sugar_level, pain_scale, waist_cm, hip_cm, pedal_oedema, jvp, cvs, rs, cns, abdomen,

                            cardiac_monitor, cd_echo, blood_chemistry, allergy_notes, hba1c, ecg_notes, head_circumference_cm

                        FROM patient_vitals

                        WHERE op_id = CAST(@op_id AS uuid) AND tenant_code = @tenant_code AND isdeleted = false

                        LIMIT 1";

                    vitals = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(

                        vitalsSql, new { op_id = casesheet.op_id, tenant_code });

                }



                // Fallback to fetch by custid if not found by op_id

                if (vitals == null && casesheet.custid > 0)

                {

                    string fallbackVitalsSql = @"

                        SELECT 

                            height_cm, weight_kg, bmi, temperature_f, pulse_rate, respiratory_rate, bp_systolic, bp_diastolic, spo2,

                            sugar_level, pain_scale, waist_cm, hip_cm, pedal_oedema, jvp, cvs, rs, cns, abdomen,

                            cardiac_monitor, cd_echo, blood_chemistry, allergy_notes, hba1c, ecg_notes, head_circumference_cm

                        FROM patient_vitals

                        WHERE custid = @custid AND tenant_code = @tenant_code AND isdeleted = false

                        ORDER BY created_at DESC

                        LIMIT 1";

                    vitals = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(

                        fallbackVitalsSql, new { custid = casesheet.custid, tenant_code });

                }



                if (vitals != null)

                {

                    casesheet.height_cm = vitals.height_cm;

                    casesheet.weight_kg = vitals.weight_kg;

                    casesheet.bmi = vitals.bmi;

                    casesheet.temperature_f = vitals.temperature_f;

                    casesheet.pulse_rate = vitals.pulse_rate;

                    casesheet.respiratory_rate = vitals.respiratory_rate;

                    casesheet.bp_systolic = vitals.bp_systolic;

                    casesheet.bp_diastolic = vitals.bp_diastolic;

                    casesheet.spo2 = vitals.spo2;

                    casesheet.sugar_level = vitals.sugar_level;

                    casesheet.pain_scale = vitals.pain_scale;

                    casesheet.waist_cm = vitals.waist_cm;

                    casesheet.hip_cm = vitals.hip_cm;

                    casesheet.pedal_oedema = vitals.pedal_oedema;

                    casesheet.jvp = vitals.jvp;

                    casesheet.cvs = vitals.cvs;

                    casesheet.rs = vitals.rs;

                    casesheet.cns = vitals.cns;

                    casesheet.abdomen = vitals.abdomen;

                    casesheet.cardiac_monitor = vitals.cardiac_monitor;

                    casesheet.cd_echo = vitals.cd_echo;

                    casesheet.blood_chemistry = vitals.blood_chemistry;

                    casesheet.allergy_notes = vitals.allergy_notes;

                    casesheet.hba1c = vitals.hba1c;

                    casesheet.ecg_notes = vitals.ecg_notes;

                    casesheet.head_circumference_cm = vitals.head_circumference_cm;

                    if (vitals.bp_systolic.HasValue && vitals.bp_diastolic.HasValue)
                        casesheet.bp = $"{vitals.bp_systolic}/{vitals.bp_diastolic}";
                    else if (vitals.bp_systolic.HasValue)
                        casesheet.bp = vitals.bp_systolic.ToString();

                    if (vitals.pulse_rate.HasValue)
                        casesheet.pulse = vitals.pulse_rate.ToString();

                    if (vitals.temperature_f.HasValue)
                        casesheet.temp = vitals.temperature_f.Value.ToString("0.#");

                    if (vitals.height_cm.HasValue)
                        casesheet.height = vitals.height_cm.Value.ToString("0.#");

                    if (vitals.weight_kg.HasValue)
                        casesheet.weight = vitals.weight_kg.Value.ToString("0.#");

                }



                // Fetch Prescription Remarks
                var presMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                    @"SELECT pr_code AS PrNo, pr_code AS PrescriptionNo, topremarks, bottonremarks FROM op_prescription_master 
                      WHERE (
                          (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                          OR (@ip_id IS NOT NULL AND ip_id = CAST(@ip_id AS uuid))
                          OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                          OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                      )
                      AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                      AND COALESCE(isdeleted, false) = false 
                      ORDER BY created_at DESC LIMIT 1", ipQueryParams);

                if (presMst == null && casesheet.custid > 0)
                {
                    presMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        @"SELECT pr_code AS PrNo, pr_code AS PrescriptionNo, topremarks, bottonremarks FROM op_prescription_master 
                          WHERE custid = @custid
                            AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                            AND COALESCE(isdeleted, false) = false 
                          ORDER BY created_at DESC LIMIT 1", ipQueryParams);
                }

                if (presMst != null)
                {
                    casesheet.PrNo = presMst.PrNo;
                    casesheet.PrescriptionNo = presMst.PrescriptionNo;
                    casesheet.topremarks = presMst.topremarks;
                    casesheet.bottonremarks = presMst.bottonremarks;
                }

                // Fetch Investigation Remarks/Urgency
                var invMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                    @"SELECT notes AS InvestigationNotes, is_urgent AS IsInvestigationUrgent FROM op_investigation_master 
                      WHERE (
                          (@sheet_id IS NOT NULL AND sheet_id = CAST(@sheet_id AS uuid))
                          OR (@ip_id IS NOT NULL AND ip_id = CAST(@ip_id AS uuid))
                          OR (@op_id IS NOT NULL AND op_id = CAST(@op_id AS uuid))
                          OR (@custid > 0 AND custid = @custid AND @visit_date IS NOT NULL AND visit_date::date = CAST(@visit_date AS date))
                      )
                      AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                      AND COALESCE(isdeleted, false) = false 
                      LIMIT 1", ipQueryParams);

                if (invMst == null && casesheet.custid > 0)
                {
                    invMst = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        @"SELECT notes AS InvestigationNotes, is_urgent AS IsInvestigationUrgent FROM op_investigation_master 
                          WHERE custid = @custid
                            AND (tenant_code = @tenant_code OR @tenant_code IS NULL)
                            AND COALESCE(isdeleted, false) = false 
                          LIMIT 1", ipQueryParams);
                }

                if (invMst != null)
                {
                    casesheet.InvestigationNotes = invMst.InvestigationNotes;
                    casesheet.IsInvestigationUrgent = invMst.IsInvestigationUrgent;
                }

                byte[]? logoImage = null;

                var lsConfig = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(
                    @"SELECT * FROM lab_settings WHERE tenant_code = @tenant_code AND COALESCE(deleted, false) = false ORDER BY bh_code LIMIT 1",
                    new { tenant_code });

                logoImage = await LoadLogoImageAsync(tenant_code, existingConfig: lsConfig, existingDb: db);



                if (lsConfig == null || (string.IsNullOrWhiteSpace(lsConfig.header_path) && string.IsNullOrWhiteSpace(lsConfig.header_image_path) && string.IsNullOrWhiteSpace(lsConfig.footer_path) && string.IsNullOrWhiteSpace(lsConfig.footer_image_path)))

                {

                    var fallbackLs = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(

                        @"SELECT * FROM lab_settings 

                          WHERE tenant_code = @tenant_code AND COALESCE(deleted, false) = false 

                            AND (header_path IS NOT NULL OR header_image_path IS NOT NULL OR footer_path IS NOT NULL OR footer_image_path IS NOT NULL) 

                          LIMIT 1",

                        new { tenant_code });

                    if (fallbackLs != null) lsConfig = fallbackLs;

                }



                string? hKey = !string.IsNullOrWhiteSpace(lsConfig?.hospital_header_path) ? lsConfig.hospital_header_path : (!string.IsNullOrWhiteSpace(lsConfig?.header_path) ? lsConfig.header_path : lsConfig?.header_image_path);

                string? fKey = !string.IsNullOrWhiteSpace(lsConfig?.hospital_footer_path) ? lsConfig.hospital_footer_path : (!string.IsNullOrWhiteSpace(lsConfig?.footer_path) ? lsConfig.footer_path : lsConfig?.footer_image_path);



                bool showHeaderFooter = lsConfig?.show_ip_casesheet_header_footer_image ?? lsConfig?.show_casesheet_header_footer_image ?? lsConfig?.show_report_header_footer_image ?? true;

                if (!string.IsNullOrWhiteSpace(hKey) || !string.IsNullOrWhiteSpace(fKey))

                {

                    if (!lsConfig.show_ip_casesheet_header_footer_image.HasValue) showHeaderFooter = true;

                }



                byte[]? headerImage = null;

                byte[]? footerImage = null;



                if (showHeaderFooter && lsConfig != null)

                {

                    if (!string.IsNullOrWhiteSpace(hKey))

                    {

                        try { var hRes = await _s3Service.DownloadAsync(hKey); if (hRes.HasValue) headerImage = hRes.Value.Data; } catch { }

                    }

                    if (!string.IsNullOrWhiteSpace(fKey))

                    {

                        try { var fRes = await _s3Service.DownloadAsync(fKey); if (fRes.HasValue) footerImage = fRes.Value.Data; } catch { }

                    }

                }



                var payload = new CasesheetReportRequest

                {

                    CasesheetData = casesheet,

                    LogoImage = logoImage,

                    IsLetterhead = isletterhead ?? false,

                    HeaderImage = headerImage,

                    FooterImage = footerImage,

                    show_header_footer_image = showHeaderFooter,

                    TenantId = tenant_code

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/casesheet/getipcasesheet", content);

                response.EnsureSuccessStatusCode();



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.IPCasesheetPDF: {ex.Message}");

                throw;

            }

        }

        public async Task<string> DoctorPrescriptionDirectPDF(CasesheetReportRequest req)
        {
            var client = _httpClientFactory.CreateClient("ReportServer");
            var json = System.Text.Json.JsonSerializer.Serialize(req);
            var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            var response = await client.PostAsync("/api/doctorprescription/getprescription", content);
            if (!response.IsSuccessStatusCode)
            {
                response = await client.PostAsync("/api/casesheet/getprescription", content);
            }
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }

        public async Task<string> DoctorPrescriptionPDF(
            Guid? pr_id,
            string? pr_code,
            Guid? sheet_id,
            Guid? op_id,
            Guid? ip_id,
            decimal? custid,
            string tenant_code,
            bool? isletterhead = false)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_conn);

                // 1. Locate the exact prescription master record
                OpPrescriptionMasterModel? presMst = null;

                // Priority A: Search by exact pr_id first
                if (pr_id.HasValue && pr_id.Value != Guid.Empty)
                {
                    presMst = await db.QueryFirstOrDefaultAsync<OpPrescriptionMasterModel>(
                        @"SELECT 
                            pr_id, pr_code, sheet_id, op_id, ip_id, custid, dcode,
                            visit_date::timestamp AS visit_date,
                            pr_date::timestamp AS pr_date,
                            topremarks, bottonremarks, is_dispensed, tenant_code, isdeleted, created_at, updated_at
                          FROM op_prescription_master 
                          WHERE pr_id = @pr_id
                            AND COALESCE(isdeleted, false) = false 
                          ORDER BY (CASE WHEN tenant_code = @tenant_code THEN 0 ELSE 1 END), created_at DESC 
                          LIMIT 1", new { pr_id = pr_id.Value, tenant_code });
                }

                // Priority B: Search by pr_code
                if (presMst == null && !string.IsNullOrWhiteSpace(pr_code))
                {
                    presMst = await db.QueryFirstOrDefaultAsync<OpPrescriptionMasterModel>(
                        @"SELECT 
                            pr_id, pr_code, sheet_id, op_id, ip_id, custid, dcode,
                            visit_date::timestamp AS visit_date,
                            pr_date::timestamp AS pr_date,
                            topremarks, bottonremarks, is_dispensed, tenant_code, isdeleted, created_at, updated_at
                          FROM op_prescription_master 
                          WHERE pr_code = @pr_code AND COALESCE(isdeleted, false) = false 
                          ORDER BY (CASE WHEN tenant_code = @tenant_code THEN 0 ELSE 1 END), created_at DESC 
                          LIMIT 1", new { pr_code = pr_code.Trim(), tenant_code });
                }

                // Priority C: If pr_id was provided but not found directly in op_prescription_master (caller may have passed sheet_id or op_id in pr_id)
                if (presMst == null && pr_id.HasValue && pr_id.Value != Guid.Empty)
                {
                    presMst = await db.QueryFirstOrDefaultAsync<OpPrescriptionMasterModel>(
                        @"SELECT 
                            pr_id, pr_code, sheet_id, op_id, ip_id, custid, dcode,
                            visit_date::timestamp AS visit_date,
                            pr_date::timestamp AS pr_date,
                            topremarks, bottonremarks, is_dispensed, tenant_code, isdeleted, created_at, updated_at
                          FROM op_prescription_master 
                          WHERE (sheet_id = @g OR op_id = @g OR ip_id = @g)
                            AND COALESCE(isdeleted, false) = false 
                          ORDER BY (CASE WHEN tenant_code = @tenant_code THEN 0 ELSE 1 END), created_at DESC 
                          LIMIT 1", new { g = pr_id.Value, tenant_code });
                }

                // Priority D: If explicit sheet_id / op_id / ip_id were provided
                if (presMst == null && sheet_id.HasValue && sheet_id.Value != Guid.Empty)
                {
                    presMst = await db.QueryFirstOrDefaultAsync<OpPrescriptionMasterModel>(
                        @"SELECT 
                            pr_id, pr_code, sheet_id, op_id, ip_id, custid, dcode,
                            visit_date::timestamp AS visit_date,
                            pr_date::timestamp AS pr_date,
                            topremarks, bottonremarks, is_dispensed, tenant_code, isdeleted, created_at, updated_at
                          FROM op_prescription_master 
                          WHERE sheet_id = @sheet_id AND COALESCE(isdeleted, false) = false 
                          ORDER BY (CASE WHEN tenant_code = @tenant_code THEN 0 ELSE 1 END), created_at DESC 
                          LIMIT 1", new { sheet_id = sheet_id.Value, tenant_code });
                }

                if (presMst == null && op_id.HasValue && op_id.Value != Guid.Empty)
                {
                    presMst = await db.QueryFirstOrDefaultAsync<OpPrescriptionMasterModel>(
                        @"SELECT 
                            pr_id, pr_code, sheet_id, op_id, ip_id, custid, dcode,
                            visit_date::timestamp AS visit_date,
                            pr_date::timestamp AS pr_date,
                            topremarks, bottonremarks, is_dispensed, tenant_code, isdeleted, created_at, updated_at
                          FROM op_prescription_master 
                          WHERE op_id = @op_id AND COALESCE(isdeleted, false) = false 
                          ORDER BY (CASE WHEN tenant_code = @tenant_code THEN 0 ELSE 1 END), created_at DESC 
                          LIMIT 1", new { op_id = op_id.Value, tenant_code });
                }

                if (presMst == null && ip_id.HasValue && ip_id.Value != Guid.Empty)
                {
                    presMst = await db.QueryFirstOrDefaultAsync<OpPrescriptionMasterModel>(
                        @"SELECT 
                            pr_id, pr_code, sheet_id, op_id, ip_id, custid, dcode,
                            visit_date::timestamp AS visit_date,
                            pr_date::timestamp AS pr_date,
                            topremarks, bottonremarks, is_dispensed, tenant_code, isdeleted, created_at, updated_at
                          FROM op_prescription_master 
                          WHERE ip_id = @ip_id AND COALESCE(isdeleted, false) = false 
                          ORDER BY (CASE WHEN tenant_code = @tenant_code THEN 0 ELSE 1 END), created_at DESC 
                          LIMIT 1", new { ip_id = ip_id.Value, tenant_code });
                }

                // Determine target prescription GUID - strictly for this prescription
                Guid? targetPrId = presMst?.pr_id ?? (pr_id.HasValue && pr_id.Value != Guid.Empty ? pr_id.Value : null);
                if (targetPrId == null && presMst == null)
                {
                    throw new Exception("Prescription record not found.");
                }

                if (presMst != null && !string.IsNullOrWhiteSpace(presMst.tenant_code))
                {
                    tenant_code = presMst.tenant_code;
                }

                // 2. Resolve Effective IDs
                Guid effectiveSheetId = (presMst != null && presMst.sheet_id.HasValue && presMst.sheet_id.Value != Guid.Empty)
                    ? presMst.sheet_id.Value
                    : (sheet_id ?? Guid.Empty);
                Guid effectiveOpId = (presMst != null && presMst.op_id.HasValue && presMst.op_id.Value != Guid.Empty)
                    ? presMst.op_id.Value
                    : (op_id ?? Guid.Empty);
                Guid effectiveIpId = (presMst != null && presMst.ip_id.HasValue && presMst.ip_id.Value != Guid.Empty)
                    ? presMst.ip_id.Value
                    : (ip_id ?? Guid.Empty);
                decimal effectiveCustId = (presMst != null && presMst.custid > 0)
                    ? presMst.custid
                    : (custid.HasValue && custid.Value > 0 ? custid.Value : 0);
                int effectiveDcode = presMst?.dcode ?? 0;

                // 3. Fetch Casesheet / Patient details
                CasesheetReportPdfModel? casesheet = null;
                if (effectiveSheetId != Guid.Empty)
                {
                    string mainSql = @"
                        SELECT 
                            cs.sheet_id, cs.op_id, cs.ip_id, cs.custid, cs.dcode, cs.visit_date::timestamp AS CaseSheetVisitDate,
                            cs.chief_complaint AS ChiefComplaint, cs.symptoms AS Symptoms, cs.examination AS Examination, 
                            cs.advise AS Advise, cs.notes AS Notes, cs.followup_date::timestamp AS FollowupDate, cs.followup_notes AS FollowupNotes,
                            c.name AS PatientName, c.gender, c.mobile AS MobileNo,
                            CONCAT_WS(', ', NULLIF(c.street, ''), NULLIF(c.city, ''), NULLIF(c.state, ''), NULLIF(c.zipcode, '')) AS Address,
                            c.ageyears, c.agemonths, c.agedays,
                            COALESCE(NULLIF(c.custcode::text, ''), NULLIF(c.bhcustcode::text, ''), NULLIF(c.customermanualcode::text, ''), c.custid::text, '') AS PatientId,
                            opr.op_no AS VisitNo,
                            opr.visit_date::timestamp AS VisitDate,
                            dm.doctorfullname AS DoctorName,
                            bm.name AS BranchName
                        FROM op_case_sheet cs
                        LEFT JOIN customerdb.customer_master c ON c.custid = cs.custid
                        LEFT JOIN op_registration opr ON opr.op_id = cs.op_id
                        LEFT JOIN doctor_master dm ON dm.dcode = cs.dcode
                        LEFT JOIN mastertenant.branch_master bm ON bm.bh_code = c.bhcode
                        WHERE cs.sheet_id = CAST(@sheet_id AS uuid)
                          AND COALESCE(cs.isdeleted, false) = false
                        LIMIT 1";

                    casesheet = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        mainSql, new { sheet_id = effectiveSheetId.ToString(), tenant_code });
                }

                // If not found from op_case_sheet, resolve directly from prescription master or OP registration
                if (casesheet == null && presMst != null)
                {
                    string presMstSql = @"
                        SELECT 
                            c.custid,
                            COALESCE(c.name, '') AS PatientName, COALESCE(c.gender, '') AS Gender, COALESCE(c.mobile, '') AS MobileNo,
                            CONCAT_WS(', ', NULLIF(c.street, ''), NULLIF(c.city, ''), NULLIF(c.state, ''), NULLIF(c.zipcode, '')) AS Address,
                            c.ageyears, c.agemonths, c.agedays,
                            COALESCE(NULLIF(c.custcode::text, ''), NULLIF(c.bhcustcode::text, ''), NULLIF(c.customermanualcode::text, ''), c.custid::text, '') AS PatientId,
                            opr.op_no AS VisitNo,
                            COALESCE(opr.visit_date::timestamp, pres.visit_date::timestamp, pres.pr_date::timestamp, CURRENT_TIMESTAMP)::timestamp AS VisitDate,
                            dm.doctorfullname AS DoctorName,
                            bm.name AS BranchName
                        FROM op_prescription_master pres
                        LEFT JOIN op_registration opr ON opr.op_id = pres.op_id
                        LEFT JOIN customerdb.customer_master c ON c.custid = COALESCE(pres.custid, opr.custid)
                        LEFT JOIN doctor_master dm ON dm.dcode = COALESCE(pres.dcode, opr.dcode)
                        LEFT JOIN mastertenant.branch_master bm ON bm.bh_code = c.bhcode
                        WHERE pres.pr_id = @pr_id
                        LIMIT 1";

                    casesheet = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        presMstSql, new { pr_id = presMst.pr_id, tenant_code });
                }

                if (casesheet == null && effectiveOpId != Guid.Empty)
                {
                    string opSql = @"
                        SELECT 
                            c.custid,
                            COALESCE(c.name, '') AS PatientName, COALESCE(c.gender, '') AS Gender, COALESCE(c.mobile, '') AS MobileNo,
                            CONCAT_WS(', ', NULLIF(c.street, ''), NULLIF(c.city, ''), NULLIF(c.state, ''), NULLIF(c.zipcode, '')) AS Address,
                            c.ageyears, c.agemonths, c.agedays,
                            COALESCE(NULLIF(c.custcode::text, ''), NULLIF(c.bhcustcode::text, ''), NULLIF(c.customermanualcode::text, ''), c.custid::text, '') AS PatientId,
                            opr.op_no AS VisitNo,
                            COALESCE(opr.visit_date::timestamp, CURRENT_TIMESTAMP)::timestamp AS VisitDate,
                            dm.doctorfullname AS DoctorName,
                            bm.name AS BranchName
                        FROM op_registration opr
                        LEFT JOIN customerdb.customer_master c ON c.custid = opr.custid
                        LEFT JOIN doctor_master dm ON dm.dcode = opr.dcode
                        LEFT JOIN mastertenant.branch_master bm ON bm.bh_code = c.bhcode
                        WHERE opr.op_id = CAST(@op_id AS uuid)
                        LIMIT 1";

                    casesheet = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        opSql, new { op_id = effectiveOpId.ToString(), tenant_code });
                }

                if (casesheet == null && effectiveCustId > 0)
                {
                    string custSql = @"
                        SELECT 
                            c.custid,
                            COALESCE(c.name, '') AS PatientName, COALESCE(c.gender, '') AS Gender, COALESCE(c.mobile, '') AS MobileNo,
                            CONCAT_WS(', ', NULLIF(c.street, ''), NULLIF(c.city, ''), NULLIF(c.state, ''), NULLIF(c.zipcode, '')) AS Address,
                            c.ageyears, c.agemonths, c.agedays,
                            COALESCE(NULLIF(c.custcode::text, ''), NULLIF(c.bhcustcode::text, ''), NULLIF(c.customermanualcode::text, ''), c.custid::text, '') AS PatientId,
                            NULL AS VisitNo,
                            CURRENT_TIMESTAMP::timestamp AS VisitDate,
                            dm.doctorfullname AS DoctorName,
                            bm.name AS BranchName
                        FROM customerdb.customer_master c
                        LEFT JOIN doctor_master dm ON dm.dcode = @dcode
                        LEFT JOIN mastertenant.branch_master bm ON bm.bh_code = c.bhcode
                        WHERE c.custid = @custid
                        LIMIT 1";

                    casesheet = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        custSql, new { custid = effectiveCustId, dcode = effectiveDcode, tenant_code });
                }

                if (casesheet == null)
                    throw new Exception("Prescription or patient record not found.");

                try
                {
                    var tenantRow = await db.QueryFirstOrDefaultAsync<dynamic>(
                        "SELECT * FROM mastertenant.tenants WHERE tenant_code = @tenant_code LIMIT 1",
                        new { tenant_code });
                    if (tenantRow is IDictionary<string, object> tDict)
                    {
                        string GetTenantVal(params string[] keys)
                        {
                            foreach (var k in keys)
                            {
                                if (tDict.TryGetValue(k, out var v) && v != null)
                                {
                                    var s = v.ToString()?.Trim();
                                    if (!string.IsNullOrEmpty(s)) return s;
                                }
                            }
                            return string.Empty;
                        }

                        casesheet.CompanyName = GetTenantVal("legal_name", "tenant_name", "company_name");
                        var addrParts = new[]
                        {
                            GetTenantVal("address_line1"),
                            GetTenantVal("address_line2"),
                            GetTenantVal("city"),
                            GetTenantVal("state"),
                            GetTenantVal("pincode")
                        }.Where(x => !string.IsNullOrEmpty(x));
                        casesheet.CompanyAddress = string.Join(", ", addrParts);
                        casesheet.CompanyContactNo = GetTenantVal("contact_number", "phone", "mobile");
                        casesheet.CompanyEmail = GetTenantVal("contact_email", "email");
                    }
                }
                catch { }

                casesheet.FollowupDate = AppTimeZoneHelper.ToLocalTimeSafe(casesheet.FollowupDate);
                casesheet.VisitDate = AppTimeZoneHelper.ToLocalTimeSafe(casesheet.VisitDate);

                if (string.IsNullOrWhiteSpace(casesheet.PatientId) && casesheet.custid > 0)
                {
                    casesheet.PatientId = casesheet.custid.ToString();
                }

                // PR No & Prescription specifics
                string prNoVal = presMst?.pr_code ?? (!string.IsNullOrWhiteSpace(pr_code) ? pr_code : "");
                if (string.IsNullOrWhiteSpace(prNoVal) && presMst != null)
                {
                    prNoVal = presMst.pr_id.ToString().Substring(0, 8).ToUpper();
                }
                if (string.IsNullOrWhiteSpace(prNoVal) && targetPrId.HasValue)
                {
                    prNoVal = targetPrId.Value.ToString().Substring(0, 8).ToUpper();
                }
                if (string.IsNullOrWhiteSpace(prNoVal) && !string.IsNullOrWhiteSpace(casesheet.VisitNo))
                {
                    prNoVal = casesheet.VisitNo;
                }
                casesheet.PrNo = prNoVal;
                casesheet.PrescriptionNo = prNoVal;
                casesheet.ReportHeader = "DOCTOR PRESCRIPTION";

                // Ensure DoctorName and VisitNo are populated
                if (string.IsNullOrWhiteSpace(casesheet.DoctorName))
                {
                    int dcodeToUse = effectiveDcode > 0 ? effectiveDcode : (presMst?.dcode ?? 0);
                    if (dcodeToUse > 0)
                    {
                        casesheet.DoctorName = await db.QueryFirstOrDefaultAsync<string>(
                            "SELECT doctorfullname FROM doctor_master WHERE dcode = @dcode LIMIT 1",
                            new { dcode = dcodeToUse });
                    }
                }

                if (string.IsNullOrWhiteSpace(casesheet.VisitNo) && effectiveOpId != Guid.Empty)
                {
                    var opRec = await db.QueryFirstOrDefaultAsync<dynamic>(
                        "SELECT op_no, visit_date::timestamp AS visit_date, dcode FROM op_registration WHERE op_id = CAST(@op_id AS uuid) LIMIT 1",
                        new { op_id = effectiveOpId.ToString() });
                    if (opRec != null)
                    {
                        casesheet.VisitNo = opRec.op_no;
                        if (!casesheet.VisitDate.HasValue) casesheet.VisitDate = opRec.visit_date;
                        if (string.IsNullOrWhiteSpace(casesheet.DoctorName) && opRec.dcode != null)
                        {
                            casesheet.DoctorName = await db.QueryFirstOrDefaultAsync<string>(
                                "SELECT doctorfullname FROM doctor_master WHERE dcode = @dcode LIMIT 1",
                                new { dcode = (int)opRec.dcode });
                        }
                    }
                }

                // Age format
                if (casesheet.ageyears > 0)
                {
                    casesheet.Age = $"{casesheet.ageyears} Y";
                }
                else if (casesheet.agemonths > 0)
                {
                    casesheet.Age = $"{casesheet.agemonths} M";
                }
                else if (casesheet.agedays > 0)
                {
                    casesheet.Age = $"{casesheet.agedays} D";
                }

                // Prescription remarks
                if (presMst != null)
                {
                    casesheet.topremarks = presMst.topremarks;
                    casesheet.bottonremarks = presMst.bottonremarks;
                    if (!string.IsNullOrWhiteSpace(presMst.bottonremarks))
                    {
                        casesheet.Advise = presMst.bottonremarks;
                    }
                    else if (!string.IsNullOrWhiteSpace(presMst.topremarks))
                    {
                        casesheet.Advise = presMst.topremarks;
                    }
                }

                // 4. Prescription items list: strictly for targetPrId! Never mix past/other prescriptions.
                string presSql = @"
                    SELECT 
                        sno, 
                        drug_name AS DrugName, 
                        NULLIF(generic_name, '') AS GenericName,
                        NULLIF(generic_name, '') AS Composition,
                        drug_name AS MedicineName,
                        morning AS Morning, 
                        afternoon AS Afternoon, 
                        evening AS Evening, 
                        night AS Night,
                        frequency AS Frequency,
                        dose_unit AS DoseUnit,
                        before_food AS BeforeFood, 
                        after_food AS AfterFood, 
                        days AS Days, 
                        qty AS Qty, 
                        route AS Route, 
                        notes AS Notes
                    FROM op_prescription_detail
                    WHERE pr_id = CAST(@pr_id AS uuid)
                      AND COALESCE(isdeleted, false) = false
                    ORDER BY sno";

                casesheet.PrescriptionList = (await db.QueryAsync<CasesheetPrescriptionItemDto>(
                    presSql, new
                    {
                        pr_id = targetPrId.Value.ToString()
                    })).ToList();

                // 5. Vitals strictly for this visit - DO NOT fallback to past client visits
                CasesheetReportPdfModel? vitals = null;
                if (effectiveOpId != Guid.Empty)
                {
                    string vitalsSql = @"
                        SELECT 
                            height_cm, weight_kg, bmi, temperature_f, pulse_rate, respiratory_rate, bp_systolic, bp_diastolic, spo2
                        FROM patient_vitals
                        WHERE op_id = CAST(@op_id AS uuid) AND COALESCE(isdeleted, false) = false
                        LIMIT 1";
                    vitals = await db.QueryFirstOrDefaultAsync<CasesheetReportPdfModel>(
                        vitalsSql, new { op_id = effectiveOpId.ToString() });
                }

                if (vitals != null)
                {
                    casesheet.height_cm = vitals.height_cm;
                    casesheet.weight_kg = vitals.weight_kg;
                    casesheet.bmi = vitals.bmi;
                    casesheet.temperature_f = vitals.temperature_f;
                    casesheet.pulse_rate = vitals.pulse_rate;
                    casesheet.respiratory_rate = vitals.respiratory_rate;
                    casesheet.bp_systolic = vitals.bp_systolic;
                    casesheet.bp_diastolic = vitals.bp_diastolic;
                    casesheet.spo2 = vitals.spo2;

                    // String aliases matching prescription layout
                    if (vitals.bp_systolic.HasValue && vitals.bp_diastolic.HasValue)
                        casesheet.bp = $"{vitals.bp_systolic}/{vitals.bp_diastolic}";
                    else if (vitals.bp_systolic.HasValue)
                        casesheet.bp = vitals.bp_systolic.ToString();

                    if (vitals.pulse_rate.HasValue)
                        casesheet.pulse = vitals.pulse_rate.ToString();

                    if (vitals.temperature_f.HasValue)
                        casesheet.temp = vitals.temperature_f.Value.ToString("0.#");

                    if (vitals.height_cm.HasValue)
                        casesheet.height = vitals.height_cm.Value.ToString("0.#");

                    if (vitals.weight_kg.HasValue)
                        casesheet.weight = vitals.weight_kg.Value.ToString("0.#");
                }

                // 6. Letterhead config from lab_settings
                byte[]? logoImage = null;
                var lsConfig = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(
                    @"SELECT * FROM lab_settings WHERE tenant_code = @tenant_code AND COALESCE(deleted, false) = false ORDER BY bh_code LIMIT 1",
                    new { tenant_code });

                if (lsConfig == null || (string.IsNullOrWhiteSpace(lsConfig.header_path) && string.IsNullOrWhiteSpace(lsConfig.header_image_path) && string.IsNullOrWhiteSpace(lsConfig.footer_path) && string.IsNullOrWhiteSpace(lsConfig.footer_image_path)))
                {
                    var fallbackLs = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(
                        @"SELECT * FROM lab_settings 
                          WHERE tenant_code = @tenant_code AND COALESCE(deleted, false) = false 
                            AND (header_path IS NOT NULL OR header_image_path IS NOT NULL OR footer_path IS NOT NULL OR footer_image_path IS NOT NULL) 
                          LIMIT 1",
                        new { tenant_code });
                    if (fallbackLs != null) lsConfig = fallbackLs;
                }

                string? hKey = !string.IsNullOrWhiteSpace(lsConfig?.header_path) ? lsConfig.header_path : lsConfig?.header_image_path;
                string? fKey = !string.IsNullOrWhiteSpace(lsConfig?.footer_path) ? lsConfig.footer_path : lsConfig?.footer_image_path;

                bool showHeaderFooter = lsConfig?.show_op_casesheet_header_footer_image ?? lsConfig?.show_casesheet_header_footer_image ?? lsConfig?.show_report_header_footer_image ?? true;
                if (!string.IsNullOrWhiteSpace(hKey) || !string.IsNullOrWhiteSpace(fKey))
                {
                    if (!lsConfig.show_op_casesheet_header_footer_image.HasValue) showHeaderFooter = true;
                }

                byte[]? headerImage = null;
                byte[]? footerImage = null;

                if (showHeaderFooter && lsConfig != null)
                {
                    if (!string.IsNullOrWhiteSpace(hKey))
                    {
                        try { var hRes = await _s3Service.DownloadAsync(hKey); if (hRes.HasValue) headerImage = hRes.Value.Data; } catch { }
                    }
                    if (!string.IsNullOrWhiteSpace(fKey))
                    {
                        try { var fRes = await _s3Service.DownloadAsync(fKey); if (fRes.HasValue) footerImage = fRes.Value.Data; } catch { }
                    }
                }

                // 7. Build request payload
                var payload = new CasesheetReportRequest
                {
                    CasesheetData = casesheet,
                    LogoImage = logoImage,
                    IsLetterhead = isletterhead ?? false,
                    HeaderImage = headerImage,
                    FooterImage = footerImage,
                    show_header_footer_image = showHeaderFooter,
                    TenantId = tenant_code
                };

                var client = _httpClientFactory.CreateClient("ReportServer");
                var json = System.Text.Json.JsonSerializer.Serialize(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                // Post to ReportingServer
                var response = await client.PostAsync("/api/doctorprescription/getprescription", content);
                if (!response.IsSuccessStatusCode)
                {
                    response = await client.PostAsync("/api/casesheet/getprescription", content);
                }

                //response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ReportClass.DoctorPrescriptionPDF: {ex.Message}");
                throw;
            }
        }


        // ========================================================================

        // CONSOLIDATED BILL IMPLEMENTATION

        // ========================================================================



        private class RawCandidateBillItem

        {

            public string? Code { get; set; }

            public string? ItemName { get; set; }

            public string? Description { get; set; }

            public decimal Quantity { get; set; } = 1m;

            public decimal UnitPrice { get; set; } = 0m;

            public decimal Amount { get; set; } = 0m;

            public DateTime? ServiceDate { get; set; }

            public DateTime? DateTime { get; set; }

            public int TtId { get; set; } = 0;

            public string? ChargeType { get; set; } = "";

        }



        /// <summary>

        /// Fetches consolidated bill data from database for a given RequestGuid

        /// </summary>



        private static string CleanReportAgeString(string? ageStr)

        {

            if (string.IsNullOrWhiteSpace(ageStr)) return "";

            var s = ageStr.Trim();

            s = System.Text.RegularExpressions.Regex.Replace(s, @"\b0\s*M\b", "").Trim();

            s = System.Text.RegularExpressions.Regex.Replace(s, @"\bY\s+M\b", "Y").Trim();

            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+M$", "").Trim();

            s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();

            if (int.TryParse(s, out int y) && y > 0) return $"{y} Y";

            if (s == "0 Y" || s == "0" || s == "-" || s == "Y") return "";

            return s;

        }



        public async Task<ConsolidatedBillData?> GetConsolidatedBillDataAsync(
            string requestGuid,
            bool includeMedicines,
            string tenant_code,
            bool? isIpMode = null,
            string? opIdParam = null,
            string? ipIdParam = null)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_conn);

                // Deterministically resolve IP vs OP mode, identifiers, and active bill GUID
                bool isIp = isIpMode ?? false;
                string ipIdStr = ipIdParam ?? "";
                string opIdStr = opIdParam ?? "";
                string ipNoStr = "";
                string opNoStr = "";
                string activeBillGuid = "";

                // 1. Check if requestGuid directly matches a bill in lab_request_master
                var lrmDirect = await db.QueryFirstOrDefaultAsync<dynamic>(
                    @"SELECT requestguid::text AS requestguid, requestsnoprint, ip_id::text AS ip_id, opvisitid, sheet_id::text AS sheet_id, custid, requestdatetime, totalamount, paidamount
                      FROM lab_request_master 
                      WHERE (requestguid::text = @requestGuid OR LOWER(requestguid::text) = LOWER(@requestGuid))
                        AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                        AND COALESCE(deleted, false) = false
                      LIMIT 1",
                    new { requestGuid, tenant_code });

                if (lrmDirect != null)
                {
                    activeBillGuid = (string)lrmDirect.requestguid;
                    if (lrmDirect.ip_id != null && !string.IsNullOrEmpty((string)lrmDirect.ip_id))
                    {
                        isIp = true;
                        ipIdStr = (string)lrmDirect.ip_id;
                    }
                    else
                    {
                        isIp = false;
                        opIdStr = (string?)lrmDirect.opvisitid ?? (string?)lrmDirect.sheet_id ?? "";
                    }
                }

                if (isIpMode == true)
                {
                    isIp = true;
                    if (string.IsNullOrEmpty(ipIdStr)) ipIdStr = requestGuid;
                }
                else if (isIpMode == false)
                {
                    isIp = false;
                    if (string.IsNullOrEmpty(opIdStr)) opIdStr = requestGuid;
                }
                else if (string.IsNullOrEmpty(activeBillGuid))
                {
                    // Auto-detect when mode was not passed explicitly
                    var ipRegCheck = await db.QueryFirstOrDefaultAsync<dynamic>(
                        @"SELECT ip_id, ip_no FROM ip_registration 
                          WHERE (ip_id::text = @requestGuid OR LOWER(ip_id::text) = LOWER(@requestGuid) OR ip_no = @requestGuid)
                            AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                          LIMIT 1",
                        new { requestGuid, tenant_code });
                    if (ipRegCheck != null)
                    {
                        isIp = true;
                        ipIdStr = ipRegCheck.ip_id.ToString();
                        ipNoStr = ipRegCheck.ip_no?.ToString() ?? "";
                    }
                    else
                    {
                        var opRegCheck = await db.QueryFirstOrDefaultAsync<dynamic>(
                            @"SELECT op_id, op_no FROM op_registration 
                              WHERE (op_id::text = @requestGuid OR LOWER(op_id::text) = LOWER(@requestGuid) OR op_no = @requestGuid)
                                AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                              LIMIT 1",
                            new { requestGuid, tenant_code });
                        if (opRegCheck != null)
                        {
                            isIp = false;
                            opIdStr = opRegCheck.op_id.ToString();
                            opNoStr = opRegCheck.op_no?.ToString() ?? "";
                        }
                    }
                }

                // Strict visit scoping and resolving active hospital bill:
                if (isIp)
                {
                    opIdStr = "";
                    opNoStr = "";
                    if (!string.IsNullOrEmpty(ipIdStr))
                    {
                        var ipDetails = await db.QueryFirstOrDefaultAsync<dynamic>(
                            @"SELECT ip_id, ip_no FROM ip_registration 
                              WHERE (ip_id::text = @ipIdStr OR LOWER(ip_id::text) = LOWER(@ipIdStr) OR ip_no = @ipIdStr)
                                AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                              LIMIT 1",
                            new { ipIdStr, tenant_code });
                        if (ipDetails != null)
                        {
                            ipIdStr = ipDetails.ip_id.ToString();
                            ipNoStr = ipDetails.ip_no?.ToString() ?? "";
                        }
                    }

                    // Look for main IP hospital bill in lab_request_master first
                    if (string.IsNullOrEmpty(activeBillGuid) && !string.IsNullOrEmpty(ipIdStr))
                    {
                        activeBillGuid = await db.ExecuteScalarAsync<string>(
                            @"SELECT lrm.requestguid::text
                              FROM lab_request_master lrm
                              WHERE (lrm.ip_id::text = @ipIdStr OR lrm.ip_id::text = @ipNoStr)
                                AND COALESCE(lrm.deleted, false) = false
                                AND (COALESCE(@tenant_code, '') = '' OR lrm.tenant_code = @tenant_code)
                              ORDER BY 
                                CASE 
                                  WHEN EXISTS (
                                    SELECT 1 FROM lab_request_details lrd 
                                    WHERE lrd.requestguid = lrm.requestguid 
                                      AND (lrd.chargetype IN ('ROOMRENT', 'REGISTRATION') 
                                           OR lrd.item_name ILIKE '%ROOM%' 
                                           OR lrd.item_name ILIKE '%NURSING%' 
                                           OR lrd.item_name ILIKE '%DOCTOR%')
                                  ) THEN 0 
                                  ELSE 1 
                                END,
                                lrm.requestdatetime DESC
                              LIMIT 1",
                            new { ipIdStr, ipNoStr, tenant_code }) ?? "";

                        // If not in lab_request_master directly, look for billed bill in unbilledcharges
                        // strictly ensuring the bill in lab_request_master belongs to this IP admission
                        if (string.IsNullOrEmpty(activeBillGuid))
                        {
                            activeBillGuid = await db.ExecuteScalarAsync<string>(
                                @"SELECT uc.billid::text 
                                  FROM unbilledcharges uc 
                                  INNER JOIN lab_request_master lrm ON lrm.requestguid = uc.billid
                                  WHERE (uc.ip_id::text = @ipIdStr OR uc.ip_id::text = @ipNoStr)
                                    AND (lrm.ip_id::text = @ipIdStr OR lrm.ip_id::text = @ipNoStr)
                                    AND uc.billid IS NOT NULL 
                                    AND COALESCE(uc.billedstatus, false) = true
                                    AND COALESCE(lrm.deleted, false) = false
                                    AND (COALESCE(@tenant_code, '') = '' OR uc.tenant_code = @tenant_code)
                                  ORDER BY uc.billeddate DESC 
                                  LIMIT 1",
                                new { ipIdStr, ipNoStr, tenant_code }) ?? "";
                        }
                    }
                }
                else
                {
                    ipIdStr = "";
                    ipNoStr = "";
                    if (!string.IsNullOrEmpty(opIdStr))
                    {
                        var opDetails = await db.QueryFirstOrDefaultAsync<dynamic>(
                            @"SELECT op_id, op_no FROM op_registration 
                              WHERE (op_id::text = @opIdStr OR LOWER(op_id::text) = LOWER(@opIdStr) OR op_no = @opIdStr)
                                AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                              LIMIT 1",
                            new { opIdStr, tenant_code });
                        if (opDetails != null)
                        {
                            opIdStr = opDetails.op_id.ToString();
                            opNoStr = opDetails.op_no?.ToString() ?? "";
                        }
                    }

                    if (string.IsNullOrEmpty(activeBillGuid) && !string.IsNullOrEmpty(opIdStr))
                    {
                        activeBillGuid = await db.ExecuteScalarAsync<string>(
                            @"SELECT lrm.requestguid::text
                              FROM lab_request_master lrm
                              WHERE lrm.ip_id IS NULL 
                                AND (lrm.opvisitid = @opIdStr OR lrm.opvisitid = @opNoStr OR lrm.sheet_id = @opIdStr OR lrm.sheet_id = @opNoStr)
                                AND COALESCE(lrm.deleted, false) = false
                                AND (COALESCE(@tenant_code, '') = '' OR lrm.tenant_code = @tenant_code)
                              ORDER BY lrm.requestdatetime DESC
                              LIMIT 1",
                            new { opIdStr, opNoStr, tenant_code }) ?? "";
                    }
                }

                // Now fetch header with 100% strict IP/OP separation
                RawReportHeader? header = null;

                if (isIp)
                {
                    if (!string.IsNullOrEmpty(activeBillGuid))
                    {
                        string ipBillHeaderSql = @"
                            SELECT 
                                COALESCE(NULLIF(lrm.requestsnoprint, ''), NULLIF(lrm.requestsno::text, ''), NULLIF(ip.ip_no, ''), 'BILL-IP') AS BillNo,
                                COALESCE(lrm.requestguid::text, ip.ip_id::text) AS RequestGuid,
                                COALESCE(lrm.requestdatetime, lrm.entereddate, ip.admitdate, NOW()) AS BillDate,
                                COALESCE(NULLIF(cm.name, ''), NULLIF(lrm.name, ''), 'Patient') AS PatientName,
                                COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(ip.custid::text, ''), NULLIF(lrm.custid::text, ''), '') AS PatientId,
                                CASE 
                                    WHEN COALESCE(cm.ageyears, 0) > 0 AND COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y ', cm.agemonths, ' M')
                                    WHEN COALESCE(cm.ageyears, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 AND COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M ', cm.agedays, ' D')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M')
                                    WHEN COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agedays, ' D')
                                    ELSE ''
                                END AS Age,
                                COALESCE(NULLIF(cm.gender, ''), NULLIF(lrm.gender, ''), '') AS Gender,
                                CONCAT_WS(', ', NULLIF(cm.street, ''), NULLIF(cm.area, ''), NULLIF(cm.city, ''), NULLIF(cm.state, ''), NULLIF(cm.zipcode, '')) AS PatientAddress,
                                COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), NULLIF(lrm.mobileno, ''), '') AS CusMobileNo,
                                COALESCE(NULLIF(cm.careof, ''), '') AS CareOf,
                                COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,
                                COALESCE(NULLIF(ip.ip_no, ''), ip.ip_id::text, '') AS AdmissionNo,
                                ip.admitdate AS AdmissionDate,
                                ip.dischargedate AS DischargeDate,
                                COALESCE(bm.bedname, ip.bedcode::text, '-') AS BedNo,
                                COALESCE(lrm.requestamount, lrm.totalamount, 0) AS TotalAmount,
                                COALESCE(lrm.discountamount, 0) AS DiscountAmount,
                                COALESCE(lrm.totalamount, 0) AS NetAmount,
                                COALESCE(lrm.paidamount, 0) AS ReceivedAmount,
                                COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0) AS BalanceAmount,
                                COALESCE(um.name, '') AS CreatedBy,
                                COALESCE(lrm.entereddate, lrm.requestdatetime, NOW()) AS CreatedTime,
                                COALESCE(ip.tenant_code, lrm.tenant_code) AS TenantCode,
                                COALESCE(lrm.alteredbhcode::int, lrm.enteredbhcode, 0) AS BhCode,
                                COALESCE(ip.custid, lrm.custid) AS CustId,
                                ip.ip_id::text AS IpId,
                                '' AS OutpatientId
                            FROM ip_registration ip
                            LEFT JOIN customerdb.customer_master cm ON cm.custid = ip.custid
                            LEFT JOIN lab_request_master lrm ON (lrm.requestguid::text = @activeBillGuid AND (lrm.ip_id = ip.ip_id OR lrm.ip_id::text = @ipIdStr OR lrm.ip_id::text = @ipNoStr))
                            LEFT JOIN doctor_master dm ON (dm.dcode = ip.dcode OR dm.dcode = lrm.dcode)
                            LEFT JOIN mastertenant.user_master um ON um.user_code = lrm.usercode
                            LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND (bm.tenant_code = ip.tenant_code OR bm.tenant_code = lrm.tenant_code)
                            WHERE (ip.ip_id::text = @ipIdStr OR LOWER(ip.ip_id::text) = LOWER(@ipIdStr) OR ip.ip_no = @ipIdStr OR ip.ip_no = @ipNoStr)
                              AND (COALESCE(@tenant_code, '') = '' OR ip.tenant_code IS NULL OR ip.tenant_code = '' OR ip.tenant_code = @tenant_code)
                            LIMIT 1";

                        header = await db.QueryFirstOrDefaultAsync<RawReportHeader>(
                            ipBillHeaderSql,
                            new { activeBillGuid, ipIdStr, ipNoStr, tenant_code = tenant_code ?? "" },
                            commandTimeout: 120);

                        if (header == null)
                        {
                            string fallbackLrmSql = @"
                                SELECT 
                                    COALESCE(NULLIF(lrm.requestsnoprint, ''), NULLIF(lrm.requestsno::text, ''), 'BILL-IP') AS BillNo,
                                    lrm.requestguid::text AS RequestGuid,
                                    COALESCE(lrm.requestdatetime, lrm.entereddate, NOW()) AS BillDate,
                                    COALESCE(NULLIF(lrm.name, ''), NULLIF(cm.name, ''), 'Patient') AS PatientName,
                                    COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(lrm.custid::text, ''), '') AS PatientId,
                                    CASE 
                                        WHEN COALESCE(cm.ageyears, 0) > 0 AND COALESCE(cm.agemonths, 0) > 0 
                                            THEN CONCAT(cm.ageyears, ' Y ', cm.agemonths, ' M')
                                        WHEN COALESCE(cm.ageyears, 0) > 0 
                                            THEN CONCAT(cm.ageyears, ' Y')
                                        WHEN COALESCE(cm.agemonths, 0) > 0 AND COALESCE(cm.agedays, 0) > 0 
                                            THEN CONCAT(cm.agemonths, ' M ', cm.agedays, ' D')
                                        WHEN COALESCE(cm.agemonths, 0) > 0 
                                            THEN CONCAT(cm.agemonths, ' M')
                                        WHEN COALESCE(cm.agedays, 0) > 0 
                                            THEN CONCAT(cm.agedays, ' D')
                                        ELSE ''
                                    END AS Age,
                                    COALESCE(NULLIF(cm.gender, ''), NULLIF(lrm.gender, ''), '') AS Gender,
                                    CONCAT_WS(', ', NULLIF(cm.street, ''), NULLIF(cm.area, ''), NULLIF(cm.city, ''), NULLIF(cm.state, ''), NULLIF(cm.zipcode, '')) AS PatientAddress,
                                    COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), NULLIF(lrm.mobileno, ''), '') AS CusMobileNo,
                                    COALESCE(NULLIF(cm.careof, ''), '') AS CareOf,
                                    COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,
                                    COALESCE(lrm.ip_id::text, '') AS AdmissionNo,
                                    NULL::timestamp AS AdmissionDate,
                                    NULL::timestamp AS DischargeDate,
                                    '-' AS BedNo,
                                    COALESCE(lrm.requestamount, lrm.totalamount, 0) AS TotalAmount,
                                    COALESCE(lrm.discountamount, 0) AS DiscountAmount,
                                    COALESCE(lrm.totalamount, 0) AS NetAmount,
                                    COALESCE(lrm.paidamount, 0) AS ReceivedAmount,
                                    COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0) AS BalanceAmount,
                                    COALESCE(um.name, '') AS CreatedBy,
                                    COALESCE(lrm.entereddate, lrm.requestdatetime, NOW()) AS CreatedTime,
                                    lrm.tenant_code AS TenantCode,
                                    COALESCE(lrm.alteredbhcode::int, lrm.enteredbhcode, 0) AS BhCode,
                                    lrm.custid AS CustId,
                                    COALESCE(lrm.ip_id::text, '') AS IpId,
                                    '' AS OutpatientId
                                FROM lab_request_master lrm
                                LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid
                                LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode
                                LEFT JOIN mastertenant.user_master um ON um.user_code = lrm.usercode
                                WHERE lrm.requestguid::text = @activeBillGuid
                                LIMIT 1";

                            header = await db.QueryFirstOrDefaultAsync<RawReportHeader>(
                                fallbackLrmSql,
                                new { activeBillGuid },
                                commandTimeout: 120);
                        }
                    }

                    if (header == null)
                    {
                        // IP Header directly from ip_registration
                        string ipHeaderSql = @"
                            SELECT 
                                COALESCE(NULLIF(ip.ip_no, ''), 'BILL-IP') AS BillNo,
                                ip.ip_id::text AS RequestGuid,
                                COALESCE(ip.admitdate, NOW()) AS BillDate,
                                COALESCE(NULLIF(cm.name, ''), 'Patient') AS PatientName,
                                COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(ip.custid::text, ''), '') AS PatientId,
                                CASE 
                                    WHEN COALESCE(cm.ageyears, 0) > 0 AND COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y ', cm.agemonths, ' M')
                                    WHEN COALESCE(cm.ageyears, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 AND COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M ', cm.agedays, ' D')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M')
                                    WHEN COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agedays, ' D')
                                    ELSE ''
                                END AS Age,
                                COALESCE(NULLIF(cm.gender, ''), '') AS Gender,
                                CONCAT_WS(', ', NULLIF(cm.street, ''), NULLIF(cm.area, ''), NULLIF(cm.city, ''), NULLIF(cm.state, ''), NULLIF(cm.zipcode, '')) AS PatientAddress,
                                COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS CusMobileNo,
                                COALESCE(NULLIF(cm.careof, ''), '') AS CareOf,
                                COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,
                                COALESCE(NULLIF(ip.ip_no, ''), ip.ip_id::text) AS AdmissionNo,
                                ip.admitdate AS AdmissionDate,
                                ip.dischargedate AS DischargeDate,
                                COALESCE(bm.bedname, ip.bedcode::text, '-') AS BedNo,
                                0 AS TotalAmount,
                                0 AS DiscountAmount,
                                0 AS NetAmount,
                                0 AS ReceivedAmount,
                                0 AS BalanceAmount,
                                '' AS CreatedBy,
                                COALESCE(ip.admitdate, NOW()) AS CreatedTime,
                                ip.tenant_code AS TenantCode,
                                0 AS BhCode,
                                ip.custid AS CustId,
                                ip.ip_id::text AS IpId,
                                '' AS OutpatientId
                            FROM ip_registration ip
                            LEFT JOIN customerdb.customer_master cm ON cm.custid = ip.custid
                            LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode
                            LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND bm.tenant_code = ip.tenant_code
                            WHERE (ip.ip_id::text = @ipIdStr OR LOWER(ip.ip_id::text) = LOWER(@ipIdStr) OR ip.ip_no = @ipIdStr OR ip.ip_no = @ipNoStr)
                              AND (COALESCE(@tenant_code, '') = '' OR ip.tenant_code IS NULL OR ip.tenant_code = '' OR ip.tenant_code = @tenant_code)
                            LIMIT 1";

                        header = await db.QueryFirstOrDefaultAsync<RawReportHeader>(
                            ipHeaderSql,
                            new { ipIdStr, ipNoStr, tenant_code = tenant_code ?? "" },
                            commandTimeout: 120);
                    }
                }
                else
                {
                    if (!string.IsNullOrEmpty(activeBillGuid))
                    {
                        string opBillHeaderSql = @"
                            SELECT 
                                COALESCE(NULLIF(lrm.requestsnoprint, ''), NULLIF(lrm.requestsno::text, ''), NULLIF(op.op_no, ''), 'BILL-OP') AS BillNo,
                                lrm.requestguid::text AS RequestGuid,
                                COALESCE(lrm.requestdatetime, lrm.entereddate, op.visit_date, NOW()) AS BillDate,
                                COALESCE(NULLIF(lrm.name, ''), NULLIF(cm.name, ''), 'Patient') AS PatientName,
                                COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(lrm.custid::text, ''), '') AS PatientId,
                                CASE 
                                    WHEN COALESCE(cm.ageyears, 0) > 0 AND COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y ', cm.agemonths, ' M')
                                    WHEN COALESCE(cm.ageyears, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 AND COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M ', cm.agedays, ' D')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M')
                                    WHEN COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agedays, ' D')
                                    ELSE ''
                                END AS Age,
                                COALESCE(NULLIF(cm.gender, ''), NULLIF(lrm.gender, ''), '') AS Gender,
                                CONCAT_WS(', ', NULLIF(cm.street, ''), NULLIF(cm.area, ''), NULLIF(cm.city, ''), NULLIF(cm.state, ''), NULLIF(cm.zipcode, '')) AS PatientAddress,
                                COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), NULLIF(lrm.mobileno, ''), '') AS CusMobileNo,
                                COALESCE(NULLIF(cm.careof, ''), '') AS CareOf,
                                COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,
                                COALESCE(NULLIF(op.op_no, ''), op.op_id::text) AS AdmissionNo,
                                NULL::timestamp AS AdmissionDate,
                                NULL::timestamp AS DischargeDate,
                                '-' AS BedNo,
                                COALESCE(lrm.requestamount, lrm.totalamount, 0) AS TotalAmount,
                                COALESCE(lrm.discountamount, 0) AS DiscountAmount,
                                COALESCE(lrm.totalamount, 0) AS NetAmount,
                                COALESCE(lrm.paidamount, 0) AS ReceivedAmount,
                                COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0) AS BalanceAmount,
                                COALESCE(um.name, '') AS CreatedBy,
                                COALESCE(lrm.entereddate, lrm.requestdatetime, NOW()) AS CreatedTime,
                                COALESCE(lrm.tenant_code, op.tenant_code) AS TenantCode,
                                COALESCE(lrm.alteredbhcode::int, lrm.enteredbhcode, 0) AS BhCode,
                                COALESCE(lrm.custid, op.custid) AS CustId,
                                '' AS IpId,
                                op.op_id::text AS OutpatientId
                            FROM lab_request_master lrm
                            LEFT JOIN op_registration op ON (op.op_id::text = lrm.opvisitid OR op.op_no = lrm.opvisitid OR op.op_id::text = lrm.sheet_id OR op.op_id::text = @opIdStr OR op.op_no = @opNoStr)
                            LEFT JOIN customerdb.customer_master cm ON (cm.custid = lrm.custid OR cm.custid = op.custid)
                            LEFT JOIN doctor_master dm ON (dm.dcode = lrm.dcode OR dm.dcode = op.dcode)
                            LEFT JOIN mastertenant.user_master um ON um.user_code = lrm.usercode
                            WHERE lrm.requestguid::text = @activeBillGuid
                            LIMIT 1";

                        header = await db.QueryFirstOrDefaultAsync<RawReportHeader>(
                            opBillHeaderSql,
                            new { activeBillGuid, opIdStr, opNoStr, tenant_code = tenant_code ?? "" },
                            commandTimeout: 120);
                    }

                    if (header == null)
                    {
                        // OP Header directly from op_registration
                        string opHeaderSql = @"
                            SELECT 
                                COALESCE(NULLIF(op.op_no, ''), 'BILL-OP') AS BillNo,
                                op.op_id::text AS RequestGuid,
                                COALESCE(op.visit_date, NOW()) AS BillDate,
                                COALESCE(NULLIF(cm.name, ''), 'Patient') AS PatientName,
                                COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(op.custid::text, ''), '') AS PatientId,
                                CASE 
                                    WHEN COALESCE(cm.ageyears, 0) > 0 AND COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y ', cm.agemonths, ' M')
                                    WHEN COALESCE(cm.ageyears, 0) > 0 
                                        THEN CONCAT(cm.ageyears, ' Y')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 AND COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M ', cm.agedays, ' D')
                                    WHEN COALESCE(cm.agemonths, 0) > 0 
                                        THEN CONCAT(cm.agemonths, ' M')
                                    WHEN COALESCE(cm.agedays, 0) > 0 
                                        THEN CONCAT(cm.agedays, ' D')
                                    ELSE ''
                                END AS Age,
                                COALESCE(NULLIF(cm.gender, ''), '') AS Gender,
                                CONCAT_WS(', ', NULLIF(cm.street, ''), NULLIF(cm.area, ''), NULLIF(cm.city, ''), NULLIF(cm.state, ''), NULLIF(cm.zipcode, '')) AS PatientAddress,
                                COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS CusMobileNo,
                                COALESCE(NULLIF(cm.careof, ''), '') AS CareOf,
                                COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,
                                COALESCE(NULLIF(op.op_no, ''), op.op_id::text) AS AdmissionNo,
                                NULL::timestamp AS AdmissionDate,
                                NULL::timestamp AS DischargeDate,
                                '-' AS BedNo,
                                0 AS TotalAmount,
                                0 AS DiscountAmount,
                                0 AS NetAmount,
                                0 AS ReceivedAmount,
                                0 AS BalanceAmount,
                                '' AS CreatedBy,
                                COALESCE(op.visit_date, NOW()) AS CreatedTime,
                                op.tenant_code AS TenantCode,
                                0 AS BhCode,
                                op.custid AS CustId,
                                '' AS IpId,
                                op.op_id::text AS OutpatientId
                            FROM op_registration op
                            LEFT JOIN customerdb.customer_master cm ON cm.custid = op.custid
                            LEFT JOIN doctor_master dm ON dm.dcode = op.dcode
                            WHERE (op.op_id::text = @opIdStr OR LOWER(op.op_id::text) = LOWER(@opIdStr) OR op.op_no = @opIdStr OR op.op_no = @opNoStr)
                              AND (COALESCE(@tenant_code, '') = '' OR op.tenant_code IS NULL OR op.tenant_code = '' OR op.tenant_code = @tenant_code)
                            LIMIT 1";

                        header = await db.QueryFirstOrDefaultAsync<RawReportHeader>(
                            opHeaderSql,
                            new { opIdStr, opNoStr, tenant_code = tenant_code ?? "" },
                            commandTimeout: 120);
                    }
                }

                // Fallback direct check on customer_master if header is still null
                if (header == null)
                {
                    string cmHeaderSql = @"
                        SELECT 
                            (CASE WHEN @isIp = true THEN 'BILL-IP' ELSE 'BILL-OP' END) AS BillNo,
                            @requestGuid AS RequestGuid,
                            NOW() AS BillDate,
                            COALESCE(NULLIF(cm.name, ''), 'Patient') AS PatientName,
                            COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(cm.custid::text, ''), '') AS PatientId,
                            CASE 
                                WHEN COALESCE(cm.ageyears, 0) > 0 AND COALESCE(cm.agemonths, 0) > 0 
                                    THEN CONCAT(cm.ageyears, ' Y ', cm.agemonths, ' M')
                                WHEN COALESCE(cm.ageyears, 0) > 0 
                                    THEN CONCAT(cm.ageyears, ' Y')
                                WHEN COALESCE(cm.agemonths, 0) > 0 AND COALESCE(cm.agedays, 0) > 0 
                                    THEN CONCAT(cm.agemonths, ' M ', cm.agedays, ' D')
                                WHEN COALESCE(cm.agemonths, 0) > 0 
                                    THEN CONCAT(cm.agemonths, ' M')
                                WHEN COALESCE(cm.agedays, 0) > 0 
                                    THEN CONCAT(cm.agedays, ' D')
                                ELSE ''
                            END AS Age,
                            COALESCE(NULLIF(cm.gender, ''), '') AS Gender,
                            CONCAT_WS(', ', NULLIF(cm.street, ''), NULLIF(cm.area, ''), NULLIF(cm.city, ''), NULLIF(cm.state, ''), NULLIF(cm.zipcode, '')) AS PatientAddress,
                            COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS CusMobileNo,
                            COALESCE(NULLIF(cm.careof, ''), '') AS CareOf,
                            'SELF' AS DoctorName,
                            (CASE WHEN @isIp = true THEN COALESCE(NULLIF(@ipNoStr, ''), @ipIdStr) ELSE COALESCE(NULLIF(@opNoStr, ''), @opIdStr) END) AS AdmissionNo,
                            NULL::timestamp AS AdmissionDate,
                            NULL::timestamp AS DischargeDate,
                            '-' AS BedNo,
                            0 AS TotalAmount,
                            0 AS DiscountAmount,
                            0 AS NetAmount,
                            0 AS ReceivedAmount,
                            0 AS BalanceAmount,
                            '' AS CreatedBy,
                            NOW() AS CreatedTime,
                            @tenant_code AS TenantCode,
                            0 AS BhCode,
                            cm.custid AS CustId,
                            (CASE WHEN @isIp = true THEN @ipIdStr ELSE '' END) AS IpId,
                            (CASE WHEN @isIp = false THEN @opIdStr ELSE '' END) AS OutpatientId
                        FROM customerdb.customer_master cm
                        WHERE (cm.custcode::text = @requestGuid OR cm.custid::text = @requestGuid)
                        LIMIT 1";

                    header = await db.QueryFirstOrDefaultAsync<RawReportHeader>(
                        cmHeaderSql,
                        new { isIp, requestGuid, ipIdStr, ipNoStr, opIdStr, opNoStr, tenant_code = tenant_code ?? "" },
                        commandTimeout: 120);
                }

                if (header == null)
                {
                    header = new RawReportHeader
                    {
                        BillNo = isIp ? "BILL-IP" : "BILL-OP",
                        RequestGuid = requestGuid,
                        BillDate = DateTime.Now,
                        PatientName = "Patient",
                        PatientId = "",
                        Age = "",
                        Gender = "",
                        PatientAddress = "",
                        CusMobileNo = "",
                        CareOf = "",
                        DoctorName = "SELF",
                        AdmissionNo = isIp ? (!string.IsNullOrEmpty(ipNoStr) ? ipNoStr : ipIdStr) : (!string.IsNullOrEmpty(opNoStr) ? opNoStr : opIdStr),
                        AdmissionDate = null,
                        DischargeDate = null,
                        BedNo = "-",
                        TotalAmount = 0m,
                        DiscountAmount = 0m,
                        NetAmount = 0m,
                        ReceivedAmount = 0m,
                        BalanceAmount = 0m,
                        CreatedBy = "",
                        CreatedTime = DateTime.Now,
                        TenantCode = tenant_code ?? "",
                        BhCode = 0,
                        CustId = null,
                        IpId = isIp ? ipIdStr : "",
                        OutpatientId = isIp ? "" : opIdStr
                    };
                }

                if (string.IsNullOrWhiteSpace(tenant_code))
                {
                    tenant_code = (string)header.TenantCode ?? "";
                }

                // Fetch full name with initial and fallback Age / PatientAddress from customer_master
                if (header.CustId.HasValue && header.CustId.Value > 0)
                {
                    var custExtra = await db.QueryFirstOrDefaultAsync<dynamic>(
                        @"SELECT TRIM(CONCAT_WS(' ', NULLIF(TRIM(name), ''), NULLIF(TRIM(initial), ''))) AS full_name,
                                 ageyears, agemonths, agedays, dateofbirth,
                                 CONCAT_WS(', ', NULLIF(street, ''), NULLIF(area, ''), NULLIF(city, ''), NULLIF(state, ''), NULLIF(zipcode, '')) AS address
                          FROM customerdb.customer_master 
                          WHERE custid = @c LIMIT 1",
                        new { c = (int)header.CustId.Value });

                    if (custExtra != null)
                    {
                        if (!string.IsNullOrWhiteSpace((string?)custExtra.full_name))
                        {
                            header.PatientName = ((string)custExtra.full_name).Trim();
                        }

                        if (string.IsNullOrWhiteSpace(header.PatientAddress) && !string.IsNullOrWhiteSpace((string?)custExtra.address))
                        {
                            header.PatientAddress = (string)custExtra.address;
                        }

                        if (string.IsNullOrWhiteSpace(header.Age))
                        {
                            int y = custExtra.ageyears != null ? Convert.ToInt32(custExtra.ageyears) : 0;
                            int m = custExtra.agemonths != null ? Convert.ToInt32(custExtra.agemonths) : 0;
                            int d = custExtra.agedays != null ? Convert.ToInt32(custExtra.agedays) : 0;
                            if (y == 0 && custExtra.dateofbirth != null)
                            {
                                DateTime dob = Convert.ToDateTime(custExtra.dateofbirth);
                                y = DateTime.Now.Year - dob.Year;
                                if (DateTime.Now.DayOfYear < dob.DayOfYear) y--;
                            }

                            if (y > 0 && m > 0) header.Age = $"{y} Y {m} M";
                            else if (y > 0) header.Age = $"{y} Y";
                            else if (m > 0 && d > 0) header.Age = $"{m} M {d} D";
                            else if (m > 0) header.Age = $"{m} M";
                            else if (d > 0) header.Age = $"{d} D";
                        }
                    }
                }

                // Get company/tenant information
                string companySql = @"
                    SELECT t.legal_name, 
                           bm.name AS branch_name,
                           t.address_line1,
                           t.address_line2,
                           t.city,
                           t.state,
                           t.pincode,
                           bm.address AS branch_address,
                           bm.city AS branch_city,
                           bm.pincode AS branch_pincode,
                           bm.phone AS branch_mobile,
                           t.contact_number AS company_mobile,
                           t.contact_email AS email,
                           bm.email AS branch_email
                    FROM mastertenant.tenants t
                    LEFT JOIN mastertenant.branch_master bm 
                           ON bm.tenant_code = t.tenant_code 
                          AND bm.bh_code = @bhCode
                    WHERE t.tenant_code = @tenant_code 
                    LIMIT 1";

                int headerBhCode = header.BhCode != null ? Convert.ToInt32(header.BhCode) : 0;
                var company = await db.QueryFirstOrDefaultAsync<dynamic>(
                    companySql,
                    new { tenant_code, bhCode = headerBhCode },
                    commandTimeout: 120);

                string hospitalAddress = "";
                if (company != null)
                {
                    string rawStreet = (string)(company.branch_address ?? company.address_line1 ?? "");
                    string line2 = (string)(company.address_line2 ?? "");
                    if (!string.IsNullOrWhiteSpace(line2))
                    {
                        rawStreet = !string.IsNullOrWhiteSpace(rawStreet) ? $"{rawStreet}, {line2}" : line2;
                    }

                    string city = (string)(company.branch_city ?? company.city ?? "");
                    string state = (string)(company.state ?? "");
                    string pin = (string)(company.branch_pincode ?? company.pincode ?? "");

                    var addrLines = new List<string>();
                    var rawParts = rawStreet.Split(new[] { ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                           .Select(p => p.Trim())
                                           .Where(p => !string.IsNullOrWhiteSpace(p))
                                           .ToList();

                    var cleanStreetParts = new List<string>();
                    foreach (var p in rawParts)
                    {
                        var item = p;
                        if (!string.IsNullOrEmpty(pin))
                        {
                            item = item.Replace(pin, "").Trim().Trim('-', ',');
                        }
                        if (!string.IsNullOrEmpty(city) && string.Equals(item, city, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        if (!string.IsNullOrWhiteSpace(item) && !cleanStreetParts.Contains(item, StringComparer.OrdinalIgnoreCase))
                        {
                            cleanStreetParts.Add(item);
                        }
                    }

                    if (cleanStreetParts.Count > 0)
                    {
                        addrLines.Add(string.Join(", ", cleanStreetParts));
                    }

                    var cityStateList = new List<string>();
                    if (!string.IsNullOrWhiteSpace(city)) cityStateList.Add(city);
                    if (!string.IsNullOrWhiteSpace(state)) cityStateList.Add(state);
                    string cityStateStr = string.Join(", ", cityStateList);

                    if (!string.IsNullOrWhiteSpace(pin))
                    {
                        cityStateStr = !string.IsNullOrWhiteSpace(cityStateStr) ? $"{cityStateStr} - {pin}" : pin;
                    }

                    if (!string.IsNullOrWhiteSpace(cityStateStr))
                    {
                        addrLines.Add(cityStateStr);
                    }

                    hospitalAddress = string.Join(Environment.NewLine, addrLines);
                }

                string rGuid = header.RequestGuid?.ToString() ?? requestGuid;
                decimal custId = header.CustId ?? 0m;
                DateTime? admitDate = header.AdmissionDate;
                DateTime? dischargeDate = header.DischargeDate;

                // Strict visit scoping:
                if (isIp)
                {
                    opIdStr = "";
                    opNoStr = "";
                }
                else
                {
                    ipIdStr = "";
                    ipNoStr = "";
                    admitDate = null;
                    dischargeDate = null;
                    header.AdmissionDate = null;
                    header.DischargeDate = null;
                    header.BedNo = "-";
                }


                var candidateItems = new List<RawCandidateBillItem>();

                // 1. Line items from lab_request_details & lab_request_master
                string lrdSql = @"
                    SELECT 
                        lrd.requestdetailsid::text AS Code,
                        COALESCE(tm.name, lrd.item_name, 'Service Charge') AS ItemName,
                        COALESCE(lrd.item_name, tm.name, '') AS Description,
                        CAST(COALESCE(NULLIF(lrd.qty, 0), 1) AS NUMERIC) AS Quantity,
                        COALESCE(NULLIF(lrd.testrate, 0), lrd.testamount, 0) AS UnitPrice,
                        COALESCE(lrd.testamount, 0) AS Amount,
                        COALESCE(lrm.requestdatetime, lrm.entereddate, NOW()) AS ServiceDate,
                        COALESCE(lrm.requestdatetime, lrm.entereddate, NOW()) AS DateTime,
                        COALESCE(lrd.ttid, 0) AS TtId,
                        COALESCE(lrd.chargetype, '') AS ChargeType
                    FROM lab_request_details lrd
                    INNER JOIN lab_request_master lrm ON lrm.requestguid::text = lrd.requestguid::text
                    LEFT JOIN test_master tm ON tm.tcode = lrd.tcode
                    WHERE (
                        (COALESCE(@activeBillGuid, '') <> '' AND lrm.requestguid::text = @activeBillGuid
                            AND (@isIp = false OR lrm.ip_id IS NULL OR lrm.ip_id::text = @ipIdStr OR lrm.ip_id::text = @ipNoStr))
                        OR (
                            COALESCE(@activeBillGuid, '') = '' AND (
                                (@isIp = true AND lrm.ip_id IS NOT NULL AND (
                                    (COALESCE(@ipIdStr, '') <> '' AND lrm.ip_id::text = @ipIdStr)
                                    OR (COALESCE(@ipNoStr, '') <> '' AND lrm.ip_id::text = @ipNoStr)
                                ))
                                OR (@isIp = false AND lrm.ip_id IS NULL AND (
                                    (COALESCE(@opIdStr, '') <> '' AND (lrm.opvisitid = @opIdStr OR lrm.sheet_id = @opIdStr))
                                    OR (COALESCE(@opNoStr, '') <> '' AND (lrm.opvisitid = @opNoStr OR lrm.sheet_id = @opNoStr))
                                    OR (COALESCE(@rGuid, '') <> '' AND (lrm.requestguid::text = @rGuid OR LOWER(lrm.requestguid::text) = LOWER(@rGuid)))
                                ))
                            )
                        )
                    )
                    AND (COALESCE(@tenant_code, '') = '' OR lrd.tenant_code IS NULL OR lrd.tenant_code = '' OR lrd.tenant_code = @tenant_code)
                    AND COALESCE(lrd.isdeleted, false) = false
                    AND COALESCE(lrm.deleted, false) = false
                    ORDER BY lrd.testsno, COALESCE(lrm.requestdatetime, lrm.entereddate, NOW())";

                var lrdList = (await db.QueryAsync<RawCandidateBillItem>(
                    lrdSql,
                    new { isIp, activeBillGuid, rGuid, requestGuid, ipIdStr, ipNoStr, opIdStr, opNoStr, tenant_code },
                    commandTimeout: 120)).ToList();

                candidateItems.AddRange(lrdList);

                // Unbilled items only when no finalized activeBillGuid exists
                if (string.IsNullOrEmpty(activeBillGuid))
                {
                    // 2. Unbilled items from op_investigation_detail
                    try
                    {
                        string oidSql = @"
                            SELECT 
                                oid.inv_det_id::text AS Code,
                                COALESCE(oid.test_name, 'Lab Test / Investigation') AS ItemName,
                                COALESCE(oid.test_category, '') AS Description,
                                CAST(COALESCE(oid.quantity, 1) AS NUMERIC) AS Quantity,
                                COALESCE(oid.rate, 0) AS UnitPrice,
                                COALESCE(oid.amount, COALESCE(oid.quantity, 1) * COALESCE(oid.rate, 0)) AS Amount,
                                COALESCE(oim.created_at, NOW()) AS ServiceDate,
                                COALESCE(oim.created_at, NOW()) AS DateTime,
                                0 AS TtId,
                                'INVESTIGATION' AS ChargeType
                            FROM op_investigation_detail oid
                            INNER JOIN op_investigation_master oim ON oim.inv_id = oid.inv_id
                            LEFT JOIN op_case_sheet cs ON cs.sheet_id = oim.sheet_id
                            WHERE (
                                (@isIp = true AND (
                                    (COALESCE(@ipIdStr, '') <> '' AND (oim.ip_id::text = @ipIdStr OR cs.ip_id::text = @ipIdStr))
                                    OR (COALESCE(@ipNoStr, '') <> '' AND (oim.ip_id::text = @ipNoStr OR cs.ip_id::text = @ipNoStr))
                                ))
                                OR (@isIp = false AND oim.ip_id IS NULL AND cs.ip_id IS NULL AND (
                                    (COALESCE(@opIdStr, '') <> '' AND (oim.sheet_id::text = @opIdStr OR oim.op_id::text = @opIdStr OR cs.op_id::text = @opIdStr OR cs.sheet_id::text = @opIdStr))
                                    OR (COALESCE(@opNoStr, '') <> '' AND (oim.sheet_id::text = @opNoStr OR oim.op_id::text = @opNoStr OR cs.op_id::text = @opNoStr OR cs.sheet_id::text = @opNoStr))
                                ))
                            )
                            AND (COALESCE(@tenant_code, '') = '' OR oid.tenant_code IS NULL OR oid.tenant_code = '' OR oid.tenant_code = @tenant_code)
                            AND COALESCE(oid.isdeleted, false) = false
                            AND COALESCE(oid.is_billed, false) = false";

                        var oidList = (await db.QueryAsync<RawCandidateBillItem>(
                            oidSql,
                            new { isIp, ipIdStr, ipNoStr, opIdStr, opNoStr, tenant_code },
                            commandTimeout: 120)).ToList();

                        candidateItems.AddRange(oidList);
                    }
                    catch (Exception exOid)
                    {
                        Console.WriteLine($"[ConsolidatedBill] Warning querying op_investigation_detail: {exOid.Message}");
                    }

                    // 3. Unbilled items from unbilledcharges (avoiding duplicate billed items)
                    try
                    {
                        string ucSql = @"
                            SELECT 
                                uc.unbilledid AS Code,
                                COALESCE(NULLIF(uc.particulars, ''), NULLIF(tm.name, ''), NULLIF(bm.bedname, ''), NULLIF(rm.name, ''), uc.entrytype, 'Hospital Service') AS ItemName,
                                COALESCE(uc.particulars, bm.shortname, rm.name, '') AS Description,
                                CAST(COALESCE(uc.quantity, 1) AS NUMERIC) AS Quantity,
                                COALESCE(uc.rate, 0) AS UnitPrice,
                                CASE WHEN COALESCE(uc.amount, 0) = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END AS Amount,
                                COALESCE(uc.chargedate, NOW()) AS ServiceDate,
                                COALESCE(uc.chargedate, NOW()) AS DateTime,
                                0 AS TtId,
                                COALESCE(uc.entrytype, '') AS ChargeType
                            FROM unbilledcharges uc
                            LEFT JOIN test_master tm ON tm.tcode::text = uc.tcode::text
                            LEFT JOIN public.roomtype_master rm ON rm.rmtcode = uc.tcode AND rm.tenant_code = uc.tenant_code
                            LEFT JOIN public.bed_master bm ON bm.bedcode = uc.bedcode AND bm.tenant_code = uc.tenant_code
                            WHERE (
                                (@isIp = true AND (
                                    (COALESCE(@ipIdStr, '') <> '' AND uc.ip_id::text = @ipIdStr)
                                    OR (COALESCE(@ipNoStr, '') <> '' AND uc.ip_id::text = @ipNoStr)
                                ))
                                OR (@isIp = false AND uc.ip_id IS NULL AND (
                                    (COALESCE(@opIdStr, '') <> '' AND (uc.opvisitid = @opIdStr OR uc.entryid::text = @opIdStr))
                                    OR (COALESCE(@opNoStr, '') <> '' AND (uc.opvisitid = @opNoStr OR uc.entryid::text = @opNoStr))
                                ))
                            )
                            AND (COALESCE(@tenant_code, '') = '' OR uc.tenant_code IS NULL OR uc.tenant_code = '' OR uc.tenant_code = @tenant_code)
                            AND COALESCE(uc.billedstatus, false) = false";

                        var ucList = (await db.QueryAsync<RawCandidateBillItem>(
                            ucSql,
                            new { isIp, ipIdStr, ipNoStr, opIdStr, opNoStr, tenant_code },
                            commandTimeout: 120)).ToList();

                        candidateItems.AddRange(ucList);
                    }
                    catch (Exception exUc)
                    {
                        Console.WriteLine($"[ConsolidatedBill] Warning querying unbilledcharges: {exUc.Message}");
                    }
                }



                // Splits for all room types

                string testGroupRatesSql = @"

                    SELECT 

                        tgr.rmtcode,

                        tm.name AS SubtestName,

                        tgr.testrate

                    FROM public.test_group_rates tgr

                    INNER JOIN public.test_master tm ON tm.tcode = tgr.subtestcode

                    WHERE (COALESCE(@tenant_code, '') = '' OR tgr.tenant_code = @tenant_code)";



                var testGroupRates = (await db.QueryAsync<dynamic>(

                    testGroupRatesSql,

                    new { tenant_code },

                    commandTimeout: 120)).ToList();



                var bedChargeItems = new List<ConsolidatedBillItem>();

                var nurseChargeItems = new List<ConsolidatedBillItem>();

                var consultationItems = new List<ConsolidatedBillItem>();

                var labBillItems = new List<ConsolidatedBillItem>();



                foreach (var item in candidateItems)

                {

                    string upperName = (item.ItemName ?? "").Trim().ToUpperInvariant();

                    string upperType = (item.ChargeType ?? "").Trim().ToUpperInvariant();



                    // Check if this is an unbilled ROOMRENT item with test_group_rates splits

                    int rmtcode = 0;

                    if (int.TryParse(item.Code, out rmtcode))

                    {

                        var splits = testGroupRates.Where(x => (int)x.rmtcode == rmtcode).ToList();

                        if (splits.Any())

                        {

                            foreach (var split in splits)

                            {

                                string subtestName = split.subtestname ?? "Room Charge / Service";

                                decimal testrate = (decimal)(split.testrate ?? 0m);



                                var splitItem = new ConsolidatedBillItem

                                {

                                    Code = item.Code,

                                    ItemName = subtestName,

                                    Description = item.Description,

                                    Quantity = item.Quantity > 0 ? item.Quantity : 1m,

                                    Units = item.Quantity > 0 ? item.Quantity : 1m,

                                    Rate = testrate,

                                    UnitPrice = testrate,

                                    Amount = (item.Quantity > 0 ? item.Quantity : 1m) * testrate,

                                    ServiceDate = item.ServiceDate,

                                    DateTime = item.DateTime

                                };



                                string sNameLower = subtestName.ToLowerInvariant();

                                if (sNameLower.Contains("consultation") || sNameLower.Contains("doctor") || sNameLower.Contains("visit"))

                                {

                                    consultationItems.Add(splitItem);

                                }

                                else if (sNameLower.Contains("room") || sNameLower.Contains("bed") || sNameLower.Contains("rent"))

                                {

                                    bedChargeItems.Add(splitItem);

                                }

                                else

                                {

                                    nurseChargeItems.Add(splitItem);

                                }

                            }

                            continue;

                        }

                    }



                    var billItem = new ConsolidatedBillItem

                    {

                        Code = item.Code ?? "NA",

                        ItemName = item.ItemName,

                        Description = item.Description,

                        Quantity = item.Quantity > 0 ? item.Quantity : 1m,

                        Units = item.Quantity > 0 ? item.Quantity : 1m,

                        Rate = item.UnitPrice > 0 ? item.UnitPrice : (item.Quantity > 0 && item.Amount > 0 ? (item.Amount / item.Quantity) : 0m),

                        UnitPrice = item.UnitPrice > 0 ? item.UnitPrice : (item.Quantity > 0 && item.Amount > 0 ? (item.Amount / item.Quantity) : 0m),

                        Amount = item.Amount > 0 ? item.Amount : ((item.Quantity > 0 ? item.Quantity : 1m) * item.UnitPrice),

                        ServiceDate = item.ServiceDate,

                        DateTime = item.DateTime

                    };



                    // 1. Consultations / Doctor Visiting

                    if (upperType == "CONSULTATION" ||

                        upperName.Contains("CONSULTATION") ||

                        upperName.Contains("DOCTOR VISIT") ||

                        upperName.Contains("VISITING FEE") ||

                        upperName.Contains("DOCTOR CHARGE") ||

                        upperName.Contains("PHYSICIAN"))

                    {

                        consultationItems.Add(billItem);

                    }

                    // 2. Nursing & Hospital Services / Procedures

                    else if (upperType == "NURSING" || upperType == "REGISTRATION" || upperType == "SERVICE" || upperType == "PROCEDURE" ||

                             item.TtId == 13 ||

                             upperName.Contains("NURSING") ||

                             upperName.Contains("REGISTRATION") ||

                             upperName.Contains("TREATMENT") ||

                             upperName.Contains("MONITORING") ||

                             upperName.Contains("OXYGEN") ||

                             upperName.Contains("CATHETER") ||

                             upperName.Contains("NEBULIZER") ||

                             upperName.Contains("PHYSIOTHERAPY") ||

                             upperName.Contains("SUGARSTRIP") ||

                             upperName.Contains("INJECTION") ||

                             upperName.Contains("DRESSING") ||

                             upperName.Contains("CANULA") ||

                             upperName.Contains("ECG CHARGE") ||

                             upperName.Contains("SERVICE CHARGE"))

                    {

                        nurseChargeItems.Add(billItem);

                    }

                    // 3. Bed / Room Charges

                    else if (upperType == "ROOMRENT" || upperType == "BEDRENT" ||

                             upperName.Contains("ROOM RENT") ||

                             upperName.Contains("BED RENT") ||

                             upperName.Contains("ROOM CHARGE") ||

                             upperName.Contains("BED CHARGE") ||

                             upperName == "ROOM" ||

                             upperName == "BED")

                    {

                        bedChargeItems.Add(billItem);

                    }

                    // 4. Lab / Diagnostics / Investigations

                    else

                    {

                        labBillItems.Add(billItem);

                    }

                }



                // Re-sequence SNo

                int bedSno = 1;

                foreach (var item in bedChargeItems) item.SNo = bedSno++;



                int nurseSno = 1;

                foreach (var item in nurseChargeItems) item.SNo = nurseSno++;



                int consultSno = 1;

                foreach (var item in consultationItems) item.SNo = consultSno++;



                int labSno = 1;

                foreach (var item in labBillItems) item.SNo = labSno++;



                var bedCharges = bedChargeItems.Any() ? new ConsolidatedBillCategory

                {

                    CategoryName = "Room/Bed Charges",

                    CategoryCode = "100000",

                    Items = bedChargeItems,

                    SubTotal = bedChargeItems.Sum(i => i.Amount ?? 0m)

                } : null;



                var nurseCharges = nurseChargeItems.Any() ? new ConsolidatedBillCategory

                {

                    CategoryName = "Nursing Charges",

                    CategoryCode = "102001",

                    Items = nurseChargeItems,

                    SubTotal = nurseChargeItems.Sum(i => i.Amount ?? 0m)

                } : null;



                var consultation = consultationItems.Any() ? new ConsolidatedBillCategory

                {

                    CategoryName = "Consultations",

                    CategoryCode = "500000",

                    Items = consultationItems,

                    SubTotal = consultationItems.Sum(i => i.Amount ?? 0m)

                } : null;



                var labBills = labBillItems.Any() ? new ConsolidatedBillCategory

                {

                    CategoryName = "Investigation Charges",

                    CategoryCode = "600000",

                    Items = labBillItems,

                    SubTotal = labBillItems.Sum(i => i.Amount ?? 0m)

                } : null;



                // Medicines/Prescriptions - directly from prescription details (only if includeMedicines is true)

                ConsolidatedBillCategory? medicines = null;

                if (includeMedicines)

                {

                    string medicinesSql = @"
                        SELECT 
                            ROW_NUMBER() OVER (ORDER BY opd.sno) AS SNo,
                            COALESCE(opd.drug_name, 'Medicine') AS ItemName,
                            CONCAT(
                                COALESCE(opd.morning, '0'), '-',
                                COALESCE(opd.afternoon, '0'), '-',
                                COALESCE(opd.evening, '0'), '-',
                                COALESCE(opd.night, '0'),
                                ' for ', COALESCE(opd.days::text, '0'), ' days'
                            ) AS Description,
                            CAST(COALESCE(opd.qty, 0) AS NUMERIC) AS Quantity,
                            CAST(COALESCE(opd.qty, 0) AS NUMERIC) AS Units,
                            COALESCE(opd.rate, 0) AS Rate,
                            COALESCE(opd.rate, 0) AS UnitPrice,
                            COALESCE(opd.qty, 0) * COALESCE(opd.rate, 0) AS Amount,
                            COALESCE(opm.created_at, opd.created_at, NOW()) AS ServiceDate,
                            COALESCE(opm.created_at, opd.created_at, NOW()) AS DateTime
                        FROM op_prescription_detail opd
                        INNER JOIN op_prescription_master opm ON opm.pr_id = opd.pr_id
                        LEFT JOIN op_case_sheet cs ON cs.sheet_id = opm.sheet_id
                        WHERE (
                            (@isIp = true AND (
                                (COALESCE(@ipIdStr, '') <> '' AND (opm.ip_id::text = @ipIdStr OR cs.ip_id::text = @ipIdStr))
                                OR (COALESCE(@ipNoStr, '') <> '' AND (opm.ip_id::text = @ipNoStr OR cs.ip_id::text = @ipNoStr))
                            ))
                            OR (@isIp = false AND opm.ip_id IS NULL AND cs.ip_id IS NULL AND (
                                (COALESCE(@opIdStr, '') <> '' AND (opm.sheet_id::text = @opIdStr OR opm.op_id::text = @opIdStr OR cs.op_id::text = @opIdStr OR cs.sheet_id::text = @opIdStr))
                                OR (COALESCE(@opNoStr, '') <> '' AND (opm.sheet_id::text = @opNoStr OR opm.op_id::text = @opNoStr OR cs.op_id::text = @opNoStr OR cs.sheet_id::text = @opNoStr))
                            ))
                        )
                        AND (COALESCE(@tenant_code, '') = '' OR opd.tenant_code IS NULL OR opd.tenant_code = '' OR opd.tenant_code = @tenant_code)
                        AND COALESCE(opd.isdeleted, false) = false
                        AND COALESCE(opd.is_billed, false) = false
                        ORDER BY opd.sno";

                    var medicineItems = (await db.QueryAsync<ConsolidatedBillItem>(
                        medicinesSql,
                        new { isIp, opIdStr, opNoStr, ipIdStr, ipNoStr, tenant_code })).ToList();



                    medicines = medicineItems.Any() ? new ConsolidatedBillCategory

                    {

                        CategoryName = "Medicine & Consumables",

                        CategoryCode = "400000",

                        Items = medicineItems,

                        SubTotal = medicineItems.Sum(i => i.Amount ?? 0m)

                    } : null;

                }



                // Build BillSummary and DetailedBreakup lists for Sample Report UI

                var billSummaryList = new List<ConsolidatedBillSummaryItem>();

                var detailedBreakupList = new List<ConsolidatedBillCategory>();



                decimal roomNurseTotal = (bedCharges?.SubTotal ?? 0m) + (nurseCharges?.SubTotal ?? 0m);

                if (roomNurseTotal > 0 || bedCharges != null || nurseCharges != null)

                {

                    billSummaryList.Add(new ConsolidatedBillSummaryItem

                    {

                        PrimaryCode = "100000",

                        Particulars = "Room & Nursing Charges",

                        Amount = roomNurseTotal

                    });

                }



                if (bedCharges != null && bedCharges.Items.Count > 0)

                {

                    detailedBreakupList.Add(bedCharges);

                }



                if (nurseCharges != null && nurseCharges.Items.Count > 0)

                {

                    detailedBreakupList.Add(nurseCharges);

                }



                if (includeMedicines && medicines != null && medicines.Items.Count > 0)

                {

                    billSummaryList.Add(new ConsolidatedBillSummaryItem

                    {

                        PrimaryCode = "400000",

                        Particulars = "Medicine & Consumables",

                        Amount = medicines.SubTotal ?? 0m

                    });

                    detailedBreakupList.Add(medicines);

                }



                if (consultation != null && consultation.Items.Count > 0)

                {

                    billSummaryList.Add(new ConsolidatedBillSummaryItem

                    {

                        PrimaryCode = "500000",

                        Particulars = "Consultations",

                        Amount = consultation.SubTotal ?? 0m

                    });

                    detailedBreakupList.Add(consultation);

                }



                if (labBills != null && labBills.Items.Count > 0)

                {

                    billSummaryList.Add(new ConsolidatedBillSummaryItem

                    {

                        PrimaryCode = "600000",

                        Particulars = "Investigation Charges",

                        Amount = labBills.SubTotal ?? 0m

                    });

                    detailedBreakupList.Add(labBills);

                }



                // Compute overall financial totals dynamically from summary line items

                decimal calcTotal = billSummaryList.Sum(item => item.Amount ?? 0m);



                decimal rawTotal = header.TotalAmount != null ? Convert.ToDecimal(header.TotalAmount) : 0m;

                decimal finalTotal = calcTotal > 0 ? calcTotal : rawTotal;



                if (billSummaryList.Count == 0 && finalTotal > 0)

                {

                    billSummaryList.Add(new ConsolidatedBillSummaryItem

                    {

                        PrimaryCode = "100000",

                        Particulars = "Hospital Service Charges",

                        Amount = finalTotal

                    });

                }



                decimal rawDiscount = header.DiscountAmount != null ? Convert.ToDecimal(header.DiscountAmount) : 0m;

                decimal finalNet = finalTotal - rawDiscount;



                // Fetch actual paid amount from balancecollectionby strictly scoped to this bill or visit
                string paidAmountSql;
                object paidParams;
                if (!string.IsNullOrEmpty(activeBillGuid))
                {
                    paidAmountSql = @"
                        SELECT COALESCE(SUM(bcb.collectedamount), 0)
                        FROM balancecollectionby bcb
                        WHERE COALESCE(bcb.deleted, false) = false
                          AND (bcb.request_guid = @activeBillGuid OR bcb.requestguid = @activeBillGuid)
                          AND (COALESCE(@tenant_code, '') = '' OR bcb.tenant_code IS NULL OR bcb.tenant_code = '' OR bcb.tenant_code = @tenant_code)";
                    paidParams = new { activeBillGuid, tenant_code };
                }
                else
                {
                    paidAmountSql = @"
                        SELECT COALESCE(SUM(bcb.collectedamount), 0)
                        FROM balancecollectionby bcb
                        WHERE COALESCE(bcb.deleted, false) = false
                          AND (
                              (@isIp = true AND (
                                  (COALESCE(@ipIdStr, '') <> '' AND (
                                      bcb.request_guid = @ipIdStr OR bcb.requestguid = @ipIdStr
                                      OR bcb.request_guid = @ipNoStr OR bcb.requestguid = @ipNoStr
                                  ))
                              ))
                              OR (@isIp = false AND (
                                  (COALESCE(@opIdStr, '') <> '' AND (
                                      bcb.request_guid = @opIdStr OR bcb.requestguid = @opIdStr
                                      OR bcb.request_guid = @opNoStr OR bcb.requestguid = @opNoStr
                                  ))
                              ))
                          )
                          AND (COALESCE(@tenant_code, '') = '' OR bcb.tenant_code IS NULL OR bcb.tenant_code = '' OR bcb.tenant_code = @tenant_code)";
                    paidParams = new { isIp, ipIdStr, ipNoStr, opIdStr, opNoStr, tenant_code };
                }

                var bcbPaidObj = await db.ExecuteScalarAsync<object?>(paidAmountSql, paidParams);
                decimal bcbPaid = bcbPaidObj != null ? Convert.ToDecimal(bcbPaidObj) : 0m;

                decimal rawPaidHeader = header.ReceivedAmount != null ? Convert.ToDecimal(header.ReceivedAmount) : 0m;
                decimal rawPaid = bcbPaid > 0m ? bcbPaid : rawPaidHeader;
                decimal finalBalance = Math.Max(0m, finalNet - rawPaid);



                // Query Advances & Payments strictly scoped to this bill/visit
                var advancesList = new List<ConsolidatedBillAdvanceRow>();
                if (custId > 0)
                {
                    try
                    {
                        string advancesSql;
                        object advParams;

                        if (!string.IsNullOrEmpty(activeBillGuid))
                        {
                            advancesSql = @"
                                SELECT 
                                    rm.receiptsnoprint AS ReceiptNo,
                                    rm.receiptdate AS Date,
                                    COALESCE(
                                        (
                                            SELECT bcb.collection_type 
                                            FROM balancecollectionby bcb 
                                            WHERE bcb.receipt_guid = rm.receiptguid 
                                              AND bcb.collection_type NOT IN ('ADVANCE', 'ADVANCE_ADJUSTED')
                                              AND COALESCE(bcb.deleted, false) = false
                                            LIMIT 1
                                        ),
                                        'Cash'
                                    ) AS PaymentMode,
                                    'Advance Deposit' AS Particulars,
                                    rm.amountpaid AS DepositAmount,
                                    COALESCE(
                                        (
                                            SELECT SUM(ra.receiptamount)
                                            FROM receipt_advances ra
                                            WHERE ra.receiptguid = rm.receiptguid 
                                              AND ra.requestguid::text = @activeBillGuid
                                              AND COALESCE(ra.deleted, false) = false
                                        ),
                                        (
                                            SELECT SUM(bcb.collectedamount)
                                            FROM balancecollectionby bcb
                                            WHERE bcb.receipt_guid = rm.receiptguid
                                              AND bcb.request_guid = @activeBillGuid
                                              AND bcb.collection_type = 'ADVANCE'
                                              AND COALESCE(bcb.deleted, false) = false
                                        ),
                                        0
                                    ) AS AdjustedAmount,
                                    0.0 AS RefundAmount,
                                    'DEPOSIT' AS Type,
                                    rm.amountpaid AS Amount,
                                    COALESCE(rm.receipttype, rm.remarks, '') AS Description
                                FROM receipt_master rm
                                WHERE rm.custid = @custId
                                  AND (COALESCE(@tenant_code, '') = '' OR rm.tenant_code = @tenant_code)
                                  AND rm.receipttype = 'ADVANCE'
                                  AND COALESCE(rm.isdeleted, false) = false
                                  AND (
                                      rm.receiptguid IN (
                                          SELECT ra.receiptguid FROM receipt_advances ra 
                                          WHERE ra.requestguid::text = @activeBillGuid AND COALESCE(ra.deleted, false) = false
                                      )
                                      OR rm.receiptguid IN (
                                          SELECT bcb.receipt_guid FROM balancecollectionby bcb 
                                          WHERE bcb.request_guid = @activeBillGuid AND bcb.collection_type = 'ADVANCE' AND COALESCE(bcb.deleted, false) = false
                                      )
                                  )

                                UNION ALL

                                SELECT 
                                    rm.receiptsnoprint AS ReceiptNo,
                                    rm.receiptdate AS Date,
                                    COALESCE(bcb.collection_type, rm.receipttype, 'Cash') AS PaymentMode,
                                    'Bill Payment' AS Particulars,
                                    0.0 AS DepositAmount,
                                    CAST(COALESCE(bcb.collectedamount, 0) AS DECIMAL) AS AdjustedAmount,
                                    0.0 AS RefundAmount,
                                    'PAYMENT' AS Type,
                                    CAST(COALESCE(bcb.collectedamount, 0) AS DECIMAL) AS Amount,
                                    COALESCE(bcb.collection_type, rm.receipttype, '') AS Description
                                FROM balancecollectionby bcb
                                INNER JOIN receipt_master rm
                                        ON rm.receiptguid  = bcb.receipt_guid
                                WHERE (COALESCE(@tenant_code, '') = '' OR bcb.tenant_code = @tenant_code)
                                  AND COALESCE(bcb.deleted, false) = false
                                  AND COALESCE(rm.isdeleted, false) = false
                                  AND bcb.collection_type NOT IN ('ADVANCE', 'ADVANCE_ADJUSTED')
                                  AND (bcb.request_guid = @activeBillGuid OR bcb.requestguid = @activeBillGuid)

                                ORDER BY Date ASC";

                            advParams = new { activeBillGuid, custId = (int)custId, tenant_code };
                        }
                        else
                        {
                            advancesSql = @"
                                SELECT 
                                    rm.receiptsnoprint AS ReceiptNo,
                                    rm.receiptdate AS Date,
                                    COALESCE(
                                        (
                                            SELECT bcb.collection_type 
                                            FROM balancecollectionby bcb 
                                            WHERE bcb.receipt_guid = rm.receiptguid 
                                              AND bcb.collection_type NOT IN ('ADVANCE', 'ADVANCE_ADJUSTED')
                                              AND COALESCE(bcb.deleted, false) = false
                                            LIMIT 1
                                        ),
                                        'Cash'
                                    ) AS PaymentMode,
                                    'Advance Deposit' AS Particulars,
                                    COALESCE((
                                        SELECT SUM(ra.receiptamount)
                                        FROM receipt_advances ra
                                        WHERE ra.receiptguid = rm.receiptguid 
                                          AND ra.requestguid IS NULL
                                          AND COALESCE(ra.deleted, false) = false
                                    ), rm.amountpaid) AS DepositAmount,
                                    0.0 AS AdjustedAmount,
                                    COALESCE((
                                        SELECT SUM(ra.receiptamount)
                                        FROM receipt_advances ra
                                        LEFT JOIN receipt_master rref ON rref.receiptguid = ra.requestguid
                                        WHERE ra.receiptguid = rm.receiptguid 
                                          AND (rref.receipttype = 'ADVANCE_REFUND' OR COALESCE(rref.isrefund, false) = true)
                                          AND COALESCE(ra.deleted, false) = false
                                    ), 0) AS RefundAmount,
                                    'DEPOSIT' AS Type,
                                    rm.amountpaid AS Amount,
                                    COALESCE(rm.receipttype, rm.remarks, '') AS Description
                                FROM receipt_master rm
                                WHERE rm.custid      = @custId
                                  AND (COALESCE(@tenant_code, '') = '' OR rm.tenant_code = @tenant_code)
                                  AND rm.receipttype = 'ADVANCE'
                                  AND COALESCE(rm.isdeleted, false) = false
                                  AND (
                                      (@isIp = true AND (
                                          (COALESCE(@ipIdStr, '') <> '' AND (rm.opvisitid = @ipIdStr OR rm.opvisitid = @ipNoStr))
                                          OR
                                          (COALESCE(@ipIdStr, '') <> '' AND @admitDate IS NOT NULL 
                                           AND rm.receiptdate >= @admitDate 
                                           AND (@dischargeDate IS NULL OR rm.receiptdate <= @dischargeDate)
                                           AND (rm.opvisitid IS NULL OR rm.opvisitid = '' OR rm.opvisitid = @ipIdStr OR rm.opvisitid = @ipNoStr))
                                      ))
                                      OR (@isIp = false AND (
                                          COALESCE(@opIdStr, '') <> '' AND (rm.opvisitid = @opIdStr OR rm.opvisitid = @opNoStr)
                                      ))
                                  )

                                UNION ALL

                                SELECT 
                                    rm.receiptsnoprint AS ReceiptNo,
                                    rm.receiptdate AS Date,
                                    COALESCE(bcb.collection_type, rm.receipttype, 'Cash') AS PaymentMode,
                                    'Bill Payment' AS Particulars,
                                    0.0 AS DepositAmount,
                                    CAST(COALESCE(bcb.collectedamount, 0) AS DECIMAL) AS AdjustedAmount,
                                    0.0 AS RefundAmount,
                                    'PAYMENT' AS Type,
                                    CAST(COALESCE(bcb.collectedamount, 0) AS DECIMAL) AS Amount,
                                    COALESCE(bcb.collection_type, rm.receipttype, '') AS Description
                                FROM balancecollectionby bcb
                                INNER JOIN receipt_master rm
                                        ON rm.receiptguid  = bcb.receipt_guid
                                WHERE (COALESCE(@tenant_code, '') = '' OR bcb.tenant_code = @tenant_code)
                                  AND COALESCE(bcb.deleted, false) = false
                                  AND COALESCE(rm.isdeleted, false) = false
                                  AND bcb.collection_type NOT IN ('ADVANCE', 'ADVANCE_ADJUSTED')
                                  AND (
                                      (@isIp = true AND (
                                          (COALESCE(@ipIdStr, '') <> '' AND (
                                              bcb.request_guid = @ipIdStr
                                              OR bcb.requestguid = @ipIdStr
                                              OR bcb.request_guid = @ipNoStr
                                              OR bcb.requestguid = @ipNoStr
                                          ))
                                      ))
                                      OR (@isIp = false AND (
                                          (COALESCE(@opIdStr, '') <> '' AND (
                                              bcb.request_guid = @opIdStr
                                              OR bcb.requestguid = @opIdStr
                                              OR bcb.request_guid = @opNoStr
                                              OR bcb.requestguid = @opNoStr
                                          ))
                                      ))
                                  )
                                ORDER BY Date ASC";

                            advParams = new { isIp, custId = (int)custId, tenant_code, ipIdStr, ipNoStr, opIdStr, opNoStr, admitDate, dischargeDate };
                        }

                        var advRows = await db.QueryAsync<ConsolidatedBillAdvanceRow>(
                            advancesSql,
                            advParams);



                        if (advRows != null)

                        {

                            advancesList = advRows.ToList();

                            foreach (var advItem in advancesList)

                            {
                                advItem.Date = AppTimeZoneHelper.ToLocalTimeSafe(advItem.Date);

                                advItem.BalanceAmount = Math.Max(0m, advItem.DepositAmount - advItem.AdjustedAmount - advItem.RefundAmount);

                            }

                        }

                    }

                    catch (Exception ex)

                    {

                        Console.WriteLine($"Error querying advances for consolidated bill: {ex.Message}");

                    }

                }



                // Build the consolidated bill data object

                var billData = new ConsolidatedBillData

                {

                    Advances = advancesList,

                    // Company Info

                    LabName = (string)(company?.legal_name ?? ""),

                    BranchName = (string)(company?.branch_name ?? ""),

                    Address = hospitalAddress,

                    MobileNo = (string)(company?.contact_number ?? ""),

                    ContactNo = (string)(company?.contact_number ?? ""),

                    Email = (string)(company?.contact_email ?? ""),

                    Website = (string)(company?.host_url ?? ""),

                    HelplineNo = (string)(company?.contact_number ?? ""),

                    RegNo = "",

                    Timings = "",

                    ClosedDay = "",



                    // Bill Info

                    BillNo = header.BillNo?.ToString() ?? "",

                    RequestGuid = header.RequestGuid ?? "",

                    BillDate = header.BillDate != null ? (DateTime?)Convert.ToDateTime(header.BillDate) : DateTime.Now,



                    // Patient & Admission Info

                    PatientUid = header.PatientId ?? "",

                    PatientName = header.PatientName ?? "",

                    PatientId = header.PatientId ?? "",

                    Age = CleanReportAgeString(header.Age),

                    Gender = header.Gender ?? "",

                    PatientAddress = header.PatientAddress ?? "",

                    CusMobileNo = header.CusMobileNo ?? "",

                    CareOf = header.CareOf ?? "",

                    AdmissionNo = isIp ? (!string.IsNullOrWhiteSpace(header.AdmissionNo) ? header.AdmissionNo : ipIdStr) : (!string.IsNullOrWhiteSpace(header.AdmissionNo) ? header.AdmissionNo : opIdStr),

                    AdmissionDate = isIp ? header.AdmissionDate : null,

                    DischargeDate = isIp ? header.DischargeDate : null,

                    BedNo = isIp ? (!string.IsNullOrWhiteSpace(header.BedNo) ? header.BedNo : "-") : "-",



                    // Summary & Breakup

                    BillSummary = billSummaryList,

                    DetailedBreakup = detailedBreakupList,



                    // Categories

                    LabBills = labBills,

                    Consultation = consultation,

                    NurseCharges = nurseCharges,

                    BedCharges = bedCharges,

                    Medicines = medicines,



                    // Totals

                    TotalAmount = finalTotal,

                    TotalBillAmount = finalTotal,

                    AmountPayable = finalNet,

                    AmountPaid = rawPaid,

                    ReceivedAmount = rawPaid,

                    DiscountAmount = rawDiscount,

                    NetAmount = finalNet,

                    BalanceAmount = finalBalance,

                    AmountInWords = null,



                    // Footer

                    CreatedBy = header.CreatedBy ?? "",

                    CreatedTime = AppTimeZoneHelper.ToLocalTimeSafe(header.CreatedTime != null ? (DateTime?)Convert.ToDateTime(header.CreatedTime) : DateTime.UtcNow),

                    billauthorizedby = null,

                };



                return billData;

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.GetConsolidatedBillDataAsync: {ex.Message}");

                throw;

            }

        }



        /// <summary>

        /// Generates a consolidated bill PDF by calling the ReportingServer

        /// </summary>

        public async Task<string> ConsolidatedBillPDF(
            Guid requestguid,
            bool includeMedicines,
            string tenant_code,
            bool? isletterhead = false,
            Guid? op_id = null,
            string? viewType = null,
            Guid? ip_id = null,
            bool? is_ip = null)
        {
            try
            {
                using IDbConnection db = new NpgsqlConnection(_conn);

                string requestguidStr = (requestguid != Guid.Empty ? requestguid : (ip_id ?? op_id ?? Guid.Empty)).ToString();
                bool? explicitIsIp = is_ip;
                string? explicitOpId = (op_id.HasValue && op_id.Value != Guid.Empty) ? op_id.Value.ToString() : null;
                string? explicitIpId = (ip_id.HasValue && ip_id.Value != Guid.Empty) ? ip_id.Value.ToString() : null;

                if (explicitOpId != null)
                {
                    explicitIsIp = false;
                }
                else if (explicitIpId != null)
                {
                    explicitIsIp = true;
                }

                // If mode is not explicitly given, accurately determine if requestguid belongs to IP or OP
                if (!explicitIsIp.HasValue)
                {
                    // 1. Try to match as IP registration directly
                    string resolveIpSql = @"
                        SELECT ip_id::text 
                        FROM ip_registration 
                        WHERE (LOWER(ip_id::text) = LOWER(@requestguidStr) OR ip_no = @requestguidStr)
                          AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                        LIMIT 1";
                    string? ipIdFromReg = await db.QueryFirstOrDefaultAsync<string>(resolveIpSql, new { requestguidStr, tenant_code });
                    if (!string.IsNullOrEmpty(ipIdFromReg))
                    {
                        explicitIsIp = true;
                        explicitIpId = ipIdFromReg;
                    }
                }

                if (!explicitIsIp.HasValue)
                {
                    // 2. Try to match as OP registration directly
                    string resolveOpSql = @"
                        SELECT op_id::text 
                        FROM op_registration 
                        WHERE (LOWER(op_id::text) = LOWER(@requestguidStr) OR op_no = @requestguidStr)
                          AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                        LIMIT 1";
                    string? opIdFromReg = await db.QueryFirstOrDefaultAsync<string>(resolveOpSql, new { requestguidStr, tenant_code });
                    if (!string.IsNullOrEmpty(opIdFromReg))
                    {
                        explicitIsIp = false;
                        explicitOpId = opIdFromReg;
                    }
                }

                if (!explicitIsIp.HasValue)
                {
                    // 3. Try to check lab_request_master
                    string resolveLrmSql = @"
                        SELECT ip_id::text AS ipId, COALESCE(NULLIF(opvisitid, ''), NULLIF(sheet_id, '')) AS opId
                        FROM lab_request_master 
                        WHERE (requestguid::text = @requestguidStr OR LOWER(requestguid::text) = LOWER(@requestguidStr)) 
                          AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                        LIMIT 1";
                    var lrmRow = await db.QueryFirstOrDefaultAsync<dynamic>(resolveLrmSql, new { requestguidStr, tenant_code });
                    if (lrmRow != null)
                    {
                        string? ipFromLrm = (string?)lrmRow.ipid;
                        string? opFromLrm = (string?)lrmRow.opid;
                        if (!string.IsNullOrEmpty(ipFromLrm))
                        {
                            explicitIsIp = true;
                            explicitIpId = ipFromLrm;
                        }
                        else
                        {
                            explicitIsIp = false;
                            if (!string.IsNullOrEmpty(opFromLrm)) explicitOpId = opFromLrm;
                        }
                    }
                }

                if (!explicitIsIp.HasValue)
                {
                    // 4. Try to check op_case_sheet (OP path)
                    string resolveSheetSql = @"
                        SELECT COALESCE(NULLIF(op_id::text, ''), sheet_id::text) AS opId
                        FROM op_case_sheet 
                        WHERE (sheet_id::text = @requestguidStr)
                          AND (COALESCE(@tenant_code, '') = '' OR tenant_code = @tenant_code)
                        LIMIT 1";
                    string? sheetOpId = await db.QueryFirstOrDefaultAsync<string>(resolveSheetSql, new { requestguidStr, tenant_code });
                    if (!string.IsNullOrEmpty(sheetOpId))
                    {
                        explicitIsIp = false;
                        explicitOpId = sheetOpId;
                    }
                }

                string resolvedTargetId = requestguidStr;

                // Verify bill data exists
                var billData = await GetConsolidatedBillDataAsync(
                    resolvedTargetId,
                    includeMedicines,
                    tenant_code,
                    explicitIsIp,
                    explicitOpId,
                    explicitIpId);

                if (billData == null)
                    throw new Exception("Consolidated bill data not found");

                // Fetch lab settings for header/footer images
                var lsConfig = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(
                    @"SELECT * FROM lab_settings 
                      WHERE tenant_code = @tenant_code 
                        AND COALESCE(deleted, false) = false 
                      ORDER BY bh_code 
                      LIMIT 1",
                    new { tenant_code });

                // Set BillFormat: explicit query parameter directly controls format (OVERVIEW, DETAILED, or BOTH)
                string billFormat = "BOTH";
                if (!string.IsNullOrWhiteSpace(viewType))
                {
                    string v = viewType.Trim().ToUpperInvariant();
                    if (v == "OVERVIEW" || v == "SUMMARY" || v.Contains("OVERVIEW") || v.Contains("SUMMAR"))
                        billFormat = "OVERVIEW";
                    else if (v == "DETAILED" || v == "DETAIL" || v.Contains("DETAIL") || v.Contains("BREAK"))
                        billFormat = "DETAILED";
                    else
                        billFormat = "BOTH";
                }
                else if (!string.IsNullOrWhiteSpace(lsConfig?.ip_consolidated_bill_format))
                {
                    billFormat = lsConfig.ip_consolidated_bill_format.Trim().ToUpperInvariant();
                }
                billData.BillFormat = billFormat;

                // Determine whether bill is IP or OP
                bool isIp = explicitIsIp ?? (billData.AdmissionDate.HasValue || (!string.IsNullOrWhiteSpace(billData.BedNo) && billData.BedNo != "-"));



                // Config check for IP vs OP header/footer image

                bool showHeaderFooter = isIp

                    ? (lsConfig?.show_ip_bill_header_footer_image ?? lsConfig?.show_bill_header_footer_image ?? true)

                    : (lsConfig?.show_op_bill_header_footer_image ?? lsConfig?.show_bill_header_footer_image ?? true);



                byte[]? headerImage = null;

                byte[]? footerImage = null;

                byte[]? logoImage = null;



                if (showHeaderFooter && lsConfig != null)

                {

                    string? hKey = !string.IsNullOrWhiteSpace(lsConfig.hospital_header_path)

                        ? lsConfig.hospital_header_path

                        : (!string.IsNullOrWhiteSpace(lsConfig.header_path) ? lsConfig.header_path : lsConfig.header_image_path);



                    string? fKey = !string.IsNullOrWhiteSpace(lsConfig.hospital_footer_path)

                        ? lsConfig.hospital_footer_path

                        : (!string.IsNullOrWhiteSpace(lsConfig.footer_path) ? lsConfig.footer_path : lsConfig.footer_image_path);



                    string? lKey = lsConfig.logo_path;



                    if (!string.IsNullOrWhiteSpace(hKey))

                    {

                        try

                        {

                            var hRes = await _s3Service.DownloadAsync(hKey);

                            if (hRes.HasValue) headerImage = hRes.Value.Data;

                        }

                        catch { }

                    }



                    if (!string.IsNullOrWhiteSpace(fKey))

                    {

                        try

                        {

                            var fRes = await _s3Service.DownloadAsync(fKey);

                            if (fRes.HasValue) footerImage = fRes.Value.Data;

                        }

                        catch { }

                    }



                    if (!string.IsNullOrWhiteSpace(lKey))

                    {

                        try

                        {

                            var lRes = await _s3Service.DownloadAsync(lKey);

                            if (lRes.HasValue) logoImage = lRes.Value.Data;

                        }

                        catch { }

                    }

                }



                // When no graphical header image was downloaded, pass isletterhead = false

                // so ReportingServer renders the full hospital name/address text header instead of blank space!

                bool effectiveIsLetterhead = (isletterhead ?? false) && headerImage != null && headerImage.Length > 0;



                // Build the request payload for ReportingServer

                var payload = new ConsolidatedBillRequest

                {

                    RequestGuid = resolvedTargetId,

                    TenantId = tenant_code,

                    IncludeMedicines = includeMedicines,

                    isletterhead = effectiveIsLetterhead,

                    headerimage = headerImage,

                    footerimage = footerImage,

                    logo = logoImage,

                    show_header_footer_image = showHeaderFooter,

                    BillData = billData,

                    ip_consolidated_bill_format = billFormat,

                    ViewType = billFormat,

                    billformat = billFormat

                };



                // Call the ReportingServer

                var client = _httpClientFactory.CreateClient("ReportServer");

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/consolidatedbill/getconsolidatedbill", content);



                if (!response.IsSuccessStatusCode)

                {

                    var error = await response.Content.ReadAsStringAsync();

                    throw new Exception($"Report server error {response.StatusCode}: {error}");

                }



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.ConsolidatedBillPDF: {ex.Message}");

                throw;

            }

        }



        public async Task<string?> StockReportPDF(
            string tenant_code,
            string? warehousecode = null,
            DateTime? date = null,
            DateTime? fromdate = null,
            DateTime? todate = null,
            long? itemcode = null,
            string? search = null,
            long? categorycode = null,
            bool? categorywise = null)
        {
            try
            {
                string inventoryConn = _config.GetConnectionString("inventory_conn");
                List<StockReportModel> stockList;

                bool isCategoryWise = categorywise
                    ?? (string.Equals(tenant_code?.Trim(), "0033", StringComparison.OrdinalIgnoreCase) || categorycode.HasValue);

                bool hasDateFilter = fromdate.HasValue || todate.HasValue || date.HasValue;
                DateTime effectiveFrom = fromdate?.Date ?? date?.Date ?? DateTime.Today;
                DateTime effectiveTo = (todate ?? date ?? DateTime.Today).Date.AddDays(1).AddSeconds(-1);

                string orderByClause = isCategoryWise
                    ? "COALESCE(NULLIF(cm.categoryname, ''), 'General'), im.itemname, sm.batchno"
                    : "im.itemname, sm.batchno";

                using (IDbConnection dbInv = new NpgsqlConnection(inventoryConn))
                {
                    string sqlStock;
                    if (hasDateFilter)
                    {
                        sqlStock = $@"
                        WITH stock_rows AS (
                            SELECT
                                sm.stockcode,
                                sm.itemcode,
                                sm.warehousecode,
                                TRIM(COALESCE(sm.batchno, '')) AS norm_batchno,
                                COALESCE(sm.batchno, '') AS batchno,
                                sm.expirydate::timestamp AS expirydate,
                                COALESCE(sm.closingstock, 0) AS live_closingstock,
                                COALESCE(
                                    NULLIF(sm.unitcost, 0),
                                    CASE
                                        WHEN COALESCE(im.packsize, 0) > 1 THEN COALESCE(im.purchaserate, 0) / im.packsize
                                        ELSE COALESCE(im.purchaserate, 0)
                                    END,
                                    0
                                ) AS calc_unitcost,
                                im.itemname,
                                im.categorycode,
                                COALESCE(NULLIF(cm.categoryname, ''), 'General') AS categoryname,
                                COALESCE(wm.warehousename, 'Main Store') AS warehousename,
                                ROW_NUMBER() OVER (
                                    PARTITION BY sm.itemcode, sm.warehousecode, TRIM(COALESCE(sm.batchno, ''))
                                    ORDER BY sm.stockcode
                                ) AS rn
                            FROM public.stock_master sm
                            JOIN public.item_master im
                              ON im.itemcode = sm.itemcode
                             AND im.tenantcode = sm.tenantcode
                             AND COALESCE(im.deleted, false) = false
                            LEFT JOIN public.category_master cm
                                   ON cm.categorycode = im.categorycode
                                  AND (cm.tenantcode = im.tenantcode OR cm.tenantcode IS NULL)
                            LEFT JOIN public.warehouse_master wm
                                   ON wm.warehousecode::text = sm.warehousecode::text
                                  AND wm.tenantcode = sm.tenantcode
                                  AND COALESCE(wm.isdeleted, false) = false
                            WHERE COALESCE(sm.deleted, false) = false
                              AND sm.tenantcode = @tenant_code
                              AND (COALESCE(@warehousecode, '') = '' OR sm.warehousecode::text = @warehousecode)
                              AND (@itemcode IS NULL OR sm.itemcode = @itemcode)
                              AND (@categorycode IS NULL OR im.categorycode = @categorycode)
                              AND (@search IS NULL OR LOWER(im.itemname) LIKE @search)
                        ),
                        purch_agg AS (
                            SELECT
                                pd.itemcode,
                                pd.warehousecode,
                                TRIM(COALESCE(pd.batchno, '')) AS norm_batchno,
                                SUM(CASE
                                    WHEN COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @effectiveFrom
                                     AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) <= @effectiveTo
                                    THEN COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1))
                                    ELSE 0
                                END) AS period_purch,
                                SUM(CASE
                                    WHEN COALESCE(pm.billdate, pm.invoicedate, pm.createddate) > @effectiveTo
                                    THEN COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1))
                                    ELSE 0
                                END) AS post_purch
                            FROM public.purchase_detail pd
                            JOIN public.purchase_master pm
                              ON pm.purchasecode = pd.purchasecode
                             AND pm.tenantcode = pd.tenantcode
                            WHERE pd.tenantcode = @tenant_code
                              AND COALESCE(pm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR pd.warehousecode::text = @warehousecode)
                              AND (@itemcode IS NULL OR pd.itemcode = @itemcode)
                              AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @effectiveFrom
                            GROUP BY pd.itemcode, pd.warehousecode, TRIM(COALESCE(pd.batchno, ''))
                        ),
                        purch_ret_agg AS (
                            SELECT
                                prm.itemcode,
                                prm.warehousecode,
                                TRIM(COALESCE(prm.batchno, '')) AS norm_batchno,
                                SUM(CASE
                                    WHEN prm.createddate >= @effectiveFrom AND prm.createddate <= @effectiveTo
                                    THEN COALESCE(prm.totalqty, prm.returnqty, 0)
                                    ELSE 0
                                END) AS period_purch_ret,
                                SUM(CASE
                                    WHEN prm.createddate > @effectiveTo
                                    THEN COALESCE(prm.totalqty, prm.returnqty, 0)
                                    ELSE 0
                                END) AS post_purch_ret
                            FROM public.purchase_return_master prm
                            WHERE prm.tenantcode = @tenant_code
                              AND COALESCE(prm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR prm.warehousecode::text = @warehousecode)
                              AND (@itemcode IS NULL OR prm.itemcode = @itemcode)
                              AND prm.createddate >= @effectiveFrom
                            GROUP BY prm.itemcode, prm.warehousecode, TRIM(COALESCE(prm.batchno, ''))
                        ),
                        sales_agg AS (
                            SELECT
                                sd.itemcode,
                                COALESCE(sd.warehousecode::text, sm_sal.warehousecode::text) AS warehousecode,
                                TRIM(COALESCE(sd.batchno, '')) AS norm_batchno,
                                SUM(CASE
                                    WHEN COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) >= @effectiveFrom
                                     AND COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) <= @effectiveTo
                                    THEN COALESCE(sd.quantity, 0)
                                    ELSE 0
                                END) AS period_sold,
                                SUM(CASE
                                    WHEN COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) > @effectiveTo
                                    THEN COALESCE(sd.quantity, 0)
                                    ELSE 0
                                END) AS post_sold
                            FROM public.sales_detail sd
                            JOIN public.sales_master sm_sal
                              ON sm_sal.salescode = sd.salescode
                             AND sm_sal.tenantcode = sd.tenantcode
                            WHERE sd.tenantcode = @tenant_code
                              AND COALESCE(sm_sal.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR COALESCE(sd.warehousecode::text, sm_sal.warehousecode::text) = @warehousecode)
                              AND (@itemcode IS NULL OR sd.itemcode = @itemcode)
                              AND COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) >= @effectiveFrom
                            GROUP BY sd.itemcode, COALESCE(sd.warehousecode::text, sm_sal.warehousecode::text), TRIM(COALESCE(sd.batchno, ''))
                        ),
                        sales_ret_agg AS (
                            SELECT
                                srm.itemcode,
                                COALESCE(srm.warehousecode::text, sm_sal.warehousecode::text) AS warehousecode,
                                TRIM(COALESCE(srm.batchno, '')) AS norm_batchno,
                                SUM(CASE
                                    WHEN COALESCE(srm.createddate, sm_sal.billdate) >= @effectiveFrom
                                     AND COALESCE(srm.createddate, sm_sal.billdate) <= @effectiveTo
                                    THEN COALESCE(srm.totalqty, srm.returnqty, 0)
                                    ELSE 0
                                END) AS period_sales_ret,
                                SUM(CASE
                                    WHEN COALESCE(srm.createddate, sm_sal.billdate) > @effectiveTo
                                    THEN COALESCE(srm.totalqty, srm.returnqty, 0)
                                    ELSE 0
                                END) AS post_sales_ret
                            FROM public.sales_return_master srm
                            LEFT JOIN public.sales_master sm_sal
                                   ON sm_sal.salescode = srm.salescode
                                  AND sm_sal.tenantcode = srm.tenantcode
                            WHERE srm.tenantcode = @tenant_code
                              AND COALESCE(srm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR COALESCE(srm.warehousecode::text, sm_sal.warehousecode::text) = @warehousecode)
                              AND (@itemcode IS NULL OR srm.itemcode = @itemcode)
                              AND COALESCE(srm.createddate, sm_sal.billdate) >= @effectiveFrom
                            GROUP BY srm.itemcode, COALESCE(srm.warehousecode::text, sm_sal.warehousecode::text), TRIM(COALESCE(srm.batchno, ''))
                        )
                        SELECT
                            sr.stockcode,
                            sr.itemcode,
                            sr.itemname,
                            sr.categorycode,
                            sr.categoryname,
                            sr.batchno,
                            sr.expirydate,
                            sr.warehousename,
                            (
                                (
                                    sr.live_closingstock
                                    - CASE WHEN sr.rn = 1 THEN COALESCE(pa.post_purch, 0) ELSE 0 END
                                    + CASE WHEN sr.rn = 1 THEN COALESCE(pra.post_purch_ret, 0) ELSE 0 END
                                    + CASE WHEN sr.rn = 1 THEN COALESCE(sa.post_sold, 0) ELSE 0 END
                                    - CASE WHEN sr.rn = 1 THEN COALESCE(sra.post_sales_ret, 0) ELSE 0 END
                                )
                                - CASE WHEN sr.rn = 1 THEN (COALESCE(pa.period_purch, 0) - COALESCE(pra.period_purch_ret, 0)) ELSE 0 END
                                + CASE WHEN sr.rn = 1 THEN (COALESCE(sa.period_sold, 0) - COALESCE(sra.period_sales_ret, 0)) ELSE 0 END
                            ) AS openingstock,
                            CASE WHEN sr.rn = 1 THEN (COALESCE(pa.period_purch, 0) - COALESCE(pra.period_purch_ret, 0)) ELSE 0 END AS purchasedqty,
                            CASE WHEN sr.rn = 1 THEN (COALESCE(sa.period_sold, 0) - COALESCE(sra.period_sales_ret, 0)) ELSE 0 END AS soldqty,
                            (
                                sr.live_closingstock
                                - CASE WHEN sr.rn = 1 THEN COALESCE(pa.post_purch, 0) ELSE 0 END
                                + CASE WHEN sr.rn = 1 THEN COALESCE(pra.post_purch_ret, 0) ELSE 0 END
                                + CASE WHEN sr.rn = 1 THEN COALESCE(sa.post_sold, 0) ELSE 0 END
                                - CASE WHEN sr.rn = 1 THEN COALESCE(sra.post_sales_ret, 0) ELSE 0 END
                            ) AS closingstock,
                            sr.calc_unitcost AS unitcost,
                            (
                                sr.live_closingstock
                                - CASE WHEN sr.rn = 1 THEN COALESCE(pa.post_purch, 0) ELSE 0 END
                                + CASE WHEN sr.rn = 1 THEN COALESCE(pra.post_purch_ret, 0) ELSE 0 END
                                + CASE WHEN sr.rn = 1 THEN COALESCE(sa.post_sold, 0) ELSE 0 END
                                - CASE WHEN sr.rn = 1 THEN COALESCE(sra.post_sales_ret, 0) ELSE 0 END
                            ) * sr.calc_unitcost AS stockvalue
                        FROM stock_rows sr
                        LEFT JOIN purch_agg pa
                               ON pa.itemcode = sr.itemcode
                              AND pa.warehousecode::text = sr.warehousecode::text
                              AND pa.norm_batchno = sr.norm_batchno
                        LEFT JOIN purch_ret_agg pra
                               ON pra.itemcode = sr.itemcode
                              AND pra.warehousecode::text = sr.warehousecode::text
                              AND pra.norm_batchno = sr.norm_batchno
                        LEFT JOIN sales_agg sa
                               ON sa.itemcode = sr.itemcode
                              AND sa.warehousecode::text = sr.warehousecode::text
                              AND sa.norm_batchno = sr.norm_batchno
                        LEFT JOIN sales_ret_agg sra
                               ON sra.itemcode = sr.itemcode
                              AND sra.warehousecode::text = sr.warehousecode::text
                              AND sra.norm_batchno = sr.norm_batchno
                        ORDER BY {(isCategoryWise ? "sr.categoryname, sr.itemname, sr.batchno" : "sr.itemname, sr.batchno")};";
                    }
                    else
                    {
                        sqlStock = $@"
                        SELECT 
                            sm.stockcode,
                            sm.itemcode,
                            im.itemname,
                            im.categorycode,
                            COALESCE(NULLIF(cm.categoryname, ''), 'General') AS categoryname,
                            COALESCE(sm.batchno, '') AS batchno,
                            sm.expirydate::timestamp AS expirydate,
                            COALESCE(wm.warehousename, 'Main Store') AS warehousename,
                            COALESCE(sm.openingstock, 0) AS openingstock,
                            COALESCE(sm.purchasedqty, 0) AS purchasedqty,
                            COALESCE(sm.soldqty, 0) AS soldqty,
                            COALESCE(sm.closingstock, 0) AS closingstock,
                            COALESCE(
                                NULLIF(sm.unitcost, 0),
                                CASE
                                    WHEN COALESCE(im.packsize, 0) > 1 THEN COALESCE(im.purchaserate, 0) / im.packsize
                                    ELSE COALESCE(im.purchaserate, 0)
                                END,
                                0
                            ) AS unitcost,
                            COALESCE(sm.closingstock, 0) * COALESCE(
                                NULLIF(sm.unitcost, 0),
                                CASE
                                    WHEN COALESCE(im.packsize, 0) > 1 THEN COALESCE(im.purchaserate, 0) / im.packsize
                                    ELSE COALESCE(im.purchaserate, 0)
                                END,
                                0
                            ) AS stockvalue
                        FROM public.stock_master sm
                        JOIN public.item_master im
                          ON im.itemcode = sm.itemcode
                         AND im.tenantcode = sm.tenantcode
                         AND COALESCE(im.deleted, false) = false
                        LEFT JOIN public.category_master cm
                               ON cm.categorycode = im.categorycode
                              AND (cm.tenantcode = im.tenantcode OR cm.tenantcode IS NULL)
                        LEFT JOIN public.warehouse_master wm
                               ON wm.warehousecode::text = sm.warehousecode::text
                              AND wm.tenantcode = sm.tenantcode
                              AND COALESCE(wm.isdeleted, false) = false
                        WHERE COALESCE(sm.deleted, false) = false
                          AND sm.tenantcode = @tenant_code
                          AND (COALESCE(@warehousecode, '') = '' OR sm.warehousecode::text = @warehousecode)
                          AND (@itemcode IS NULL OR sm.itemcode = @itemcode)
                          AND (@categorycode IS NULL OR im.categorycode = @categorycode)
                          AND (@search IS NULL OR LOWER(im.itemname) LIKE @search)
                        ORDER BY {orderByClause};";
                    }

                    string? searchPattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim().ToLower()}%";
                    stockList = (await dbInv.QueryAsync<StockReportModel>(sqlStock, new
                    {
                        tenant_code,
                        warehousecode,
                        itemcode,
                        categorycode,
                        search = searchPattern,
                        effectiveFrom,
                        effectiveTo
                    })).ToList();
                }



                dynamic? companyInfo = null;

                byte[]? logoImage = null;



                using (IDbConnection db = new NpgsqlConnection(_conn))

                {

                    string sqlCompany = @"

                        SELECT legal_name, address_line1, contact_number, contact_email, logo_url

                        FROM mastertenant.tenants

                        WHERE tenant_code = @tenant_code";



                    companyInfo = await db.QueryFirstOrDefaultAsync<dynamic>(sqlCompany, new { tenant_code });

                    if (companyInfo != null && !string.IsNullOrEmpty((string?)companyInfo.logo_url))

                    {

                        try

                        {

                            var logoRes = await _s3Service.DownloadAsync((string)companyInfo.logo_url);

                            if (logoRes.HasValue) logoImage = logoRes.Value.Data;

                        }

                        catch { }

                    }

                }



                var payload = new StockReportRequest

                {

                    items = stockList,

                    LogoImage = logoImage,

                    CompanyName = (string?)(companyInfo?.legal_name),

                    CompanyAddress = (string?)(companyInfo?.address_line1),

                    CompanyContactNo = (string?)(companyInfo?.contact_number),

                    CompanyEmail = (string?)(companyInfo?.contact_email),

                    reporttype = isCategoryWise ? "Category-Wise Product Stock & Sales Movement Report" : "Product Stock & Sales Movement Report",
                    asofdate = date ?? todate ?? DateTime.Today,
                    fromdate = hasDateFilter ? effectiveFrom : null,
                    todate = hasDateFilter ? effectiveTo : null,
                    categorycode = categorycode,
                    categorywise = isCategoryWise,
                    tenant_code = tenant_code

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/summary/stock-report", content);

                if (!response.IsSuccessStatusCode)

                {

                    var error = await response.Content.ReadAsStringAsync();

                    throw new Exception($"Report server error {response.StatusCode}: {error}");

                }



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.StockReportPDF: {ex.Message}");

                throw;

            }

        }



        public async Task<string?> SalesReportPDF(DateTime fromdate, DateTime todate, string tenant_code, string? warehousecode = null)

        {

            try

            {

                string inventoryConn = _config.GetConnectionString("inventory_conn");

                List<SalesReportModel> salesList;

                using (IDbConnection dbInv = new NpgsqlConnection(inventoryConn))

                {

                    string sqlSales = @"

                        SELECT DISTINCT ON (sm.salescode)

                            sm.salescode,

                            sm.billno,

                            sm.billdate,

                            sm.invoiceno,

                            sm.invoicedate,

                            sm.patientid,

                            sm.patientname,

                            sm.salestype,

                            COALESCE(

                                NULLIF(sm.consultant, ''),

                                NULLIF(sm.address, ''),

                                ''

                            ) AS consultant,

                            COALESCE(sm.grossamount, 0) AS grossamount,

                            COALESCE(NULLIF(sm.discountamount, 0), sda.detail_discountamount, 0) AS discountamount,

                            COALESCE(NULLIF(sda.tax_percents, ''), '0%') AS taxpercentage,

                            COALESCE(NULLIF(sda.detail_taxamount, 0), sm.taxamount, 0) AS taxamount,

                            COALESCE(sm.roundoff, 0) AS roundoff,

                            COALESCE(sm.netamount, 0) AS netamount,

                            sm.paymentmode,

                            sm.paymentstatus,

                            CASE 

                                WHEN LOWER(COALESCE(sm.paymentstatus, '')) = 'paid' THEN COALESCE(sm.netamount, 0) 

                                ELSE 0 

                            END AS paidamount,

                            CASE 

                                WHEN LOWER(COALESCE(sm.paymentstatus, '')) = 'paid' THEN 0 

                                ELSE COALESCE(sm.netamount, 0) 

                            END AS balanceamount,

                            COALESCE(

                                NULLIF(wm.warehousename, ''),

                                NULLIF(wm2.warehousename, ''),

                                NULLIF(sm.warehousefield, ''),

                                'Main Store'

                            ) AS warehousename

                        FROM public.sales_master sm

                        LEFT JOIN public.warehouse_master wm 

                               ON (wm.warehousecode::text = sm.warehousecode::text OR wm.warehousecode::text = sm.warehousefield::text OR wm.warehousename = sm.warehousefield)

                              AND wm.tenantcode = sm.tenantcode

                        LEFT JOIN public.sales_detail sd 

                               ON sd.salescode = sm.salescode AND sd.tenantcode = sm.tenantcode

                        LEFT JOIN (

                            SELECT

                                salescode,

                                tenantcode,

                                COALESCE(SUM(discountamount), 0) AS detail_discountamount,

                                COALESCE(SUM(taxamount), 0) AS detail_taxamount,

                                STRING_AGG(

                                    DISTINCT (TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM ROUND(COALESCE(taxpercentage, 0), 2)::text)) || '%'),

                                    ', '

                                ) FILTER (WHERE COALESCE(taxpercentage, 0) > 0) AS tax_percents

                            FROM public.sales_detail

                            WHERE tenantcode = @tenant_code

                            GROUP BY salescode, tenantcode

                        ) sda

                               ON sda.salescode = sm.salescode AND sda.tenantcode = sm.tenantcode

                        LEFT JOIN public.warehouse_master wm2 

                               ON wm2.warehousecode::text = sd.warehousecode::text AND wm2.tenantcode = sd.tenantcode

                        WHERE COALESCE(sm.deleted, false) = false 

                          AND sm.tenantcode = @tenant_code

                          AND sm.billdate >= @fromdate 

                          AND sm.billdate < @todate + INTERVAL '1 day'

                          AND (

                                COALESCE(@warehousecode, '') = ''

                             OR COALESCE(@warehousecode, '') = 'null'

                             OR COALESCE(@warehousecode, '') = 'undefined'

                             OR COALESCE(@warehousecode, '') = 'all'

                             OR sm.warehousecode::text = @warehousecode

                             OR sm.warehousefield::text = @warehousecode

                             OR sd.warehousecode::text = @warehousecode

                             OR LOWER(wm.warehousename) = LOWER(@warehousecode)

                             OR LOWER(wm2.warehousename) = LOWER(@warehousecode)

                             OR LOWER(wm.shortname) = LOWER(@warehousecode)

                          )

                        ORDER BY sm.salescode, sm.billdate DESC";



                    salesList = (await dbInv.QueryAsync<SalesReportModel>(sqlSales, new { fromdate, todate, tenant_code, warehousecode })).ToList();

                }



                dynamic? companyInfo = null;

                byte[]? logoImage = null;



                using (IDbConnection db = new NpgsqlConnection(_conn))

                {

                    string sqlCompany = @"

                        SELECT legal_name, address_line1, contact_number, contact_email, logo_url

                        FROM mastertenant.tenants

                        WHERE tenant_code = @tenant_code";



                    companyInfo = await db.QueryFirstOrDefaultAsync<dynamic>(sqlCompany, new { tenant_code });

                    if (companyInfo != null && !string.IsNullOrEmpty((string?)companyInfo.logo_url))

                    {

                        try

                        {

                            var logoRes = await _s3Service.DownloadAsync((string)companyInfo.logo_url);

                            if (logoRes.HasValue) logoImage = logoRes.Value.Data;

                        }

                        catch { }

                    }

                }



                var payload = new SalesReportRequest

                {

                    items = salesList,

                    LogoImage = logoImage,

                    CompanyName = (string?)(companyInfo?.legal_name),

                    CompanyAddress = (string?)(companyInfo?.address_line1),

                    CompanyContactNo = (string?)(companyInfo?.contact_number),

                    CompanyEmail = (string?)(companyInfo?.contact_email),

                    fromdate = fromdate,

                    todate = todate,

                    reporttype = "Sales Report"

                };



                var client = _httpClientFactory.CreateClient("ReportServer");

                var json = JsonSerializer.Serialize(payload);

                var content = new StringContent(json, Encoding.UTF8, "application/json");



                var response = await client.PostAsync("/api/summary/sales-report", content);

                if (!response.IsSuccessStatusCode)

                {

                    var error = await response.Content.ReadAsStringAsync();

                    throw new Exception($"Report server error {response.StatusCode}: {error}");

                }



                return await response.Content.ReadAsStringAsync();

            }

            catch (Exception ex)

            {

                Console.WriteLine($"Error in ReportClass.SalesReportPDF: {ex.Message}");

                throw;

            }

        }

        public async Task<ProductAnalysisReportRequest> GetProductAnalysisReportAsync(
            string tenant_code,
            DateTime? fromdate = null,
            DateTime? todate = null,
            string? warehousecode = null,
            long? itemcode = null,
            long? categorycode = null,
            string? search = null)
        {
            try
            {
                string inventoryConn = _config.GetConnectionString("inventory_conn");
                DateTime effectiveFrom = (fromdate ?? DateTime.Today).Date;
                DateTime effectiveTo = (todate ?? DateTime.Today).Date.AddDays(1).AddTicks(-1);

                string? searchPattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim().ToLower()}%";

                using (IDbConnection dbInv = new NpgsqlConnection(inventoryConn))
                {
                    string sql = @"
                        WITH item_filtered AS (
                            SELECT 
                                im.itemcode,
                                im.itemname,
                                COALESCE(im.drugname, '') AS drugname,
                                COALESCE(im.hsncode, '') AS hsncode,
                                COALESCE(cm.categoryname, 'General') AS categoryname,
                                COALESCE(um.name, '') AS uomname,
                                COALESCE(im.purchaserate, 0) AS purchaserate,
                                COALESCE(im.salesrate, 0) AS salesrate,
                                COALESCE(im.mrp, 0) AS mrp,
                                COALESCE(im.currentstock, 0) AS currentstock
                            FROM public.item_master im
                            LEFT JOIN public.category_master cm ON cm.categorycode = im.categorycode AND cm.tenantcode = im.tenantcode
                            LEFT JOIN public.uom_master um ON um.ucode = im.uomcode
                            WHERE im.tenantcode = @tenant_code
                              AND COALESCE(im.deleted, false) = false
                              AND (@itemcode IS NULL OR im.itemcode = @itemcode)
                              AND (@categorycode IS NULL OR im.categorycode = @categorycode)
                              AND (@searchPattern IS NULL OR LOWER(im.itemname) LIKE @searchPattern OR LOWER(COALESCE(im.drugname, '')) LIKE @searchPattern)
                        ),
                        stock_base AS (
                            SELECT 
                                sm.itemcode,
                                COALESCE(SUM(sm.openingstock), 0) AS initial_opening,
                                COALESCE(SUM(sm.closingstock), 0) AS current_closing
                            FROM public.stock_master sm
                            WHERE sm.tenantcode = @tenant_code
                              AND COALESCE(sm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR sm.warehousecode::text = @warehousecode)
                            GROUP BY sm.itemcode
                        ),
                        prior_purchases AS (
                            SELECT 
                                pd.itemcode,
                                SUM(COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1))) AS prior_purch_qty
                            FROM public.purchase_detail pd
                            JOIN public.purchase_master pm ON pm.purchasecode = pd.purchasecode AND pm.tenantcode = pd.tenantcode
                            WHERE pd.tenantcode = @tenant_code
                              AND COALESCE(pm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR pd.warehousecode::text = @warehousecode)
                              AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) < @effectiveFrom
                            GROUP BY pd.itemcode
                        ),
                        prior_sales AS (
                            SELECT 
                                sd.itemcode,
                                SUM(COALESCE(sd.quantity, 0)) AS prior_sold_qty
                            FROM public.sales_detail sd
                            JOIN public.sales_master sm ON sm.salescode = sd.salescode AND sm.tenantcode = sd.tenantcode
                            WHERE sd.tenantcode = @tenant_code
                              AND COALESCE(sm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR sm.warehousefield::text = @warehousecode OR sm.warehousecode::text = @warehousecode OR sd.warehousecode::text = @warehousecode)
                              AND sm.billdate < @effectiveFrom
                            GROUP BY sd.itemcode
                        ),
                        period_purchases AS (
                            SELECT 
                                pd.itemcode,
                                SUM(COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1))) AS period_purch_qty,
                                SUM(COALESCE(pd.freequantity, 0) * COALESCE(NULLIF(pd.packsize, 0), 1)) AS period_free_purch_qty,
                                SUM(COALESCE(pd.totalamount, pd.amount, 0)) AS period_purch_amt
                            FROM public.purchase_detail pd
                            JOIN public.purchase_master pm ON pm.purchasecode = pd.purchasecode AND pm.tenantcode = pd.tenantcode
                            WHERE pd.tenantcode = @tenant_code
                              AND COALESCE(pm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR pd.warehousecode::text = @warehousecode)
                              AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @effectiveFrom
                              AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) <= @effectiveTo
                            GROUP BY pd.itemcode
                        ),
                        period_sales AS (
                            SELECT 
                                sd.itemcode,
                                COUNT(DISTINCT sm.salescode) AS invoice_count,
                                SUM(COALESCE(sd.quantity, 0)) AS sold_qty,
                                SUM(COALESCE(sd.freequantity, 0)) AS free_qty,
                                SUM(COALESCE(sd.amount, sd.quantity * sd.rate, 0)) AS gross_amount,
                                SUM(COALESCE(sd.discountamount, 0)) AS discount_amount,
                                SUM(COALESCE(sd.taxamount, 0)) AS tax_amount,
                                SUM(COALESCE(sd.totalamount, (COALESCE(sd.amount, sd.quantity * sd.rate, 0) - COALESCE(sd.discountamount, 0)))) AS net_amount,
                                SUM(
                                    CASE 
                                        WHEN LOWER(COALESCE(sm.paymentstatus, '')) IN ('pending', 'due') OR LOWER(COALESCE(sm.paymentmode, '')) = 'credit'
                                        THEN COALESCE(sd.totalamount, (COALESCE(sd.amount, sd.quantity * sd.rate, 0) - COALESCE(sd.discountamount, 0)))
                                        ELSE 0 
                                    END
                                ) AS due_amount,
                                SUM(
                                    CASE 
                                        WHEN LOWER(COALESCE(sm.paymentstatus, '')) NOT IN ('pending', 'due') AND LOWER(COALESCE(sm.paymentmode, '')) != 'credit'
                                        THEN COALESCE(sd.totalamount, (COALESCE(sd.amount, sd.quantity * sd.rate, 0) - COALESCE(sd.discountamount, 0)))
                                        ELSE 0 
                                    END
                                ) AS collected_amount
                            FROM public.sales_detail sd
                            JOIN public.sales_master sm ON sm.salescode = sd.salescode AND sm.tenantcode = sd.tenantcode
                            WHERE sd.tenantcode = @tenant_code
                              AND COALESCE(sm.deleted, false) = false
                              AND (COALESCE(@warehousecode, '') = '' OR sm.warehousefield::text = @warehousecode OR sm.warehousecode::text = @warehousecode OR sd.warehousecode::text = @warehousecode)
                              AND sm.billdate >= @effectiveFrom
                              AND sm.billdate <= @effectiveTo
                            GROUP BY sd.itemcode
                        )
                        SELECT 
                            im.itemcode,
                            im.itemname,
                            im.drugname,
                            im.categoryname,
                            im.uomname,
                            im.hsncode,
                            im.purchaserate,
                            im.salesrate,
                            im.mrp,
                            GREATEST(0, (COALESCE(sb.initial_opening, 0) + COALESCE(pp.prior_purch_qty, 0) - COALESCE(ps.prior_sold_qty, 0))) AS openingstock,
                            COALESCE(ppur.period_purch_qty, 0) AS purchasedqty,
                            COALESCE(psal.sold_qty, 0) AS soldqty,
                            COALESCE(psal.free_qty, 0) AS freeqty,
                            GREATEST(0, (
                                GREATEST(0, (COALESCE(sb.initial_opening, 0) + COALESCE(pp.prior_purch_qty, 0) - COALESCE(ps.prior_sold_qty, 0)))
                                + COALESCE(ppur.period_purch_qty, 0)
                                - COALESCE(psal.sold_qty, 0)
                            )) AS closingstock,
                            (GREATEST(0, (
                                GREATEST(0, (COALESCE(sb.initial_opening, 0) + COALESCE(pp.prior_purch_qty, 0) - COALESCE(ps.prior_sold_qty, 0)))
                                + COALESCE(ppur.period_purch_qty, 0)
                                - COALESCE(psal.sold_qty, 0)
                            )) * im.purchaserate) AS stockvalue,
                            COALESCE(psal.invoice_count, 0) AS invoicecount,
                            COALESCE(psal.gross_amount, 0) AS grossamount,
                            COALESCE(psal.discount_amount, 0) AS discountamount,
                            COALESCE(psal.tax_amount, 0) AS taxamount,
                            COALESCE(psal.net_amount, 0) AS netamount,
                            (COALESCE(psal.sold_qty, 0) * im.purchaserate) AS cogsamount,
                            (COALESCE(psal.net_amount, 0) - (COALESCE(psal.sold_qty, 0) * im.purchaserate)) AS profitamount,
                            CASE 
                                WHEN COALESCE(psal.net_amount, 0) > 0 
                                THEN ROUND(((COALESCE(psal.net_amount, 0) - (COALESCE(psal.sold_qty, 0) * im.purchaserate)) / psal.net_amount) * 100, 2)
                                ELSE 0 
                            END AS profitmarginpercentage,
                            COALESCE(psal.due_amount, 0) AS dueamount,
                            COALESCE(psal.collected_amount, 0) AS collectedamount
                        FROM item_filtered im
                        LEFT JOIN stock_base sb ON sb.itemcode = im.itemcode
                        LEFT JOIN prior_purchases pp ON pp.itemcode = im.itemcode
                        LEFT JOIN prior_sales ps ON ps.itemcode = im.itemcode
                        LEFT JOIN period_purchases ppur ON ppur.itemcode = im.itemcode
                        LEFT JOIN period_sales psal ON psal.itemcode = im.itemcode
                        WHERE (COALESCE(psal.sold_qty, 0) > 0 OR COALESCE(ppur.period_purch_qty, 0) > 0 OR COALESCE(sb.current_closing, 0) > 0 OR COALESCE(im.currentstock, 0) > 0)
                        ORDER BY psal.net_amount DESC NULLS LAST, im.itemname;";

                    var rows = (await dbInv.QueryAsync<ProductAnalysisReportItemModel>(sql, new
                    {
                        tenant_code,
                        effectiveFrom,
                        effectiveTo,
                        warehousecode,
                        itemcode,
                        categorycode,
                        searchPattern
                    })).ToList();

                    string? whName = null;
                    if (!string.IsNullOrWhiteSpace(warehousecode))
                    {
                        whName = await dbInv.QueryFirstOrDefaultAsync<string>(
                            "SELECT warehousename FROM public.warehouse_master WHERE warehousecode::text = @warehousecode AND tenantcode = @tenant_code LIMIT 1",
                            new { warehousecode, tenant_code });
                    }

                    var report = new ProductAnalysisReportRequest
                    {
                        items = rows,
                        fromdate = effectiveFrom,
                        todate = effectiveTo,
                        warehousecode = warehousecode,
                        warehousename = whName ?? (string.IsNullOrWhiteSpace(warehousecode) ? "All Stores" : warehousecode),
                        reporttype = "Product Analysis Report",
                        TotalProducts = rows.Count,
                        TotalSoldQty = rows.Sum(x => x.soldqty),
                        TotalGrossAmount = rows.Sum(x => x.grossamount),
                        TotalDiscountAmount = rows.Sum(x => x.discountamount),
                        TotalTaxAmount = rows.Sum(x => x.taxamount),
                        TotalNetAmount = rows.Sum(x => x.netamount),
                        TotalDueAmount = rows.Sum(x => x.dueamount),
                        TotalCollectedAmount = rows.Sum(x => x.collectedamount),
                        TotalClosingStock = rows.Sum(x => x.closingstock),
                        TotalStockValue = rows.Sum(x => x.stockvalue),
                        TotalProfitAmount = rows.Sum(x => x.profitamount),
                        AverageProfitMargin = rows.Sum(x => x.netamount) > 0 
                            ? Math.Round((rows.Sum(x => x.profitamount) / rows.Sum(x => x.netamount)) * 100, 2) 
                            : 0
                    };

                    return report;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ReportClass.GetProductAnalysisReportAsync: {ex.Message}");
                throw;
            }
        }

        public async Task<string?> GetProductAnalysisReportPDF(
            string tenant_code,
            DateTime? fromdate = null,
            DateTime? todate = null,
            string? warehousecode = null,
            long? itemcode = null,
            long? categorycode = null,
            string? search = null)
        {
            try
            {
                var payload = await GetProductAnalysisReportAsync(tenant_code, fromdate, todate, warehousecode, itemcode, categorycode, search);

                using (IDbConnection mainDb = new NpgsqlConnection(_conn))
                {
                    var companyInfo = await mainDb.QueryFirstOrDefaultAsync<dynamic>(
                        "SELECT legal_name, address_line1, contact_number, contact_email, logo_url FROM mastertenant.tenants WHERE tenant_code = @tenant_code",
                        new { tenant_code });

                    payload.CompanyName = (string?)(companyInfo?.legal_name);
                    payload.CompanyAddress = (string?)(companyInfo?.address_line1);
                    payload.CompanyContactNo = (string?)(companyInfo?.contact_number);
                    payload.CompanyEmail = (string?)(companyInfo?.contact_email);

                    if (companyInfo != null && !string.IsNullOrWhiteSpace((string)companyInfo.logo_url))
                    {
                        try
                        {
                            var logoRes = await _s3Service.DownloadAsync((string)companyInfo.logo_url);
                            if (logoRes.HasValue) payload.LogoImage = logoRes.Value.Data;
                        }
                        catch { }
                    }
                }

                var client = _httpClientFactory.CreateClient("ReportServer");
                var json = JsonSerializer.Serialize(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("/api/summary/product-analysis-report", content);
                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    throw new Exception($"Report server error {response.StatusCode}: {error}");
                }

                return await response.Content.ReadAsStringAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ReportClass.GetProductAnalysisReportPDF: {ex.Message}");
                throw;
            }
        }

	private class ConsolidatedSalesBillRawRow
	{
		public long salescode { get; set; }

		public DateTime sale_date { get; set; }

		public string bill_no { get; set; } = string.Empty;

		public decimal grossamount { get; set; }

		public decimal discountamount { get; set; }

		public decimal taxamount { get; set; }

		public decimal netamount { get; set; }

		public decimal collectedamount { get; set; }

		public decimal paidviarecipt { get; set; }

		public string? paymentstatus { get; set; }

		public string? paymentmode { get; set; }

		public string? pmc1 { get; set; }

		public decimal pmc1_amount { get; set; }

		public string? pmc2 { get; set; }

		public decimal pmc2_amount { get; set; }

		public string? pmc3 { get; set; }

		public decimal pmc3_amount { get; set; }
	}

	private class ConsolidatedSalesTaxSlabRow
	{
		public DateTime sale_date { get; set; }

		public decimal taxpercentage { get; set; }
	}


	public async Task<string?> DailyBillReportPDF(DateTime fromdate, DateTime todate, string tenant_code)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string sql = "\r\n\r\n                    SELECT\r\n\r\n                        lrm.requestdatetime                         AS date,\r\n\r\n                        COALESCE(cm.custcode, '')                   AS custcode,\r\n\r\n                        CONCAT(\r\n\r\n                            lrm.name, \r\n\r\n                            CASE \r\n\r\n                                WHEN COALESCE(lrm.ageyears, '') <> '' \r\n\r\n                                THEN CONCAT('-', lrm.ageyears, ' Yrs/', COALESCE(LEFT(lrm.gender, 1), '')) \r\n\r\n                                ELSE '' \r\n\r\n                            END\r\n\r\n                        )                                           AS patientname,\r\n\r\n                        COALESCE(dm.name, 'Self')                   AS referral,\r\n\r\n                        COALESCE(\r\n\r\n                            (\r\n\r\n                                SELECT STRING_AGG(COALESCE(lrd.item_name, tm.name, ''), ', ')\r\n\r\n                                  AND COALESCE(lrd.isdeleted, false) = false\r\n\r\n                            ),\r\n\r\n                            ''\r\n\r\n                        )                                           AS testnames,\r\n\r\n                        COALESCE(lrm.totalamount, 0)                AS totalamount,\r\n\r\n                        COALESCE(lrm.paidamount, 0)                 AS paidamount,\r\n\r\n                        COALESCE(lrm.totalamount - COALESCE(lrm.paidamount, 0), 0) AS balanceamount\r\n\r\n                    FROM lab_request_master lrm\r\n\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid\r\n\r\n                    LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode\r\n\r\n                    WHERE lrm.tenant_code = @tenant_code\r\n\r\n                      AND COALESCE(lrm.deleted, false) = false\r\n\r\n                      AND lrm.requestdatetime >= @fromUtc\r\n                      AND lrm.requestdatetime < @toUtc\r\n                    ORDER BY lrm.requestdatetime;\r\n\r\n                ";
			DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
			DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
			List<DailyBillReportModel> rows = (await db.QueryAsync<DailyBillReportModel>(sql, new { fromUtc, toUtc, tenant_code })).ToList();
			rows.ForEach((DailyBillReportModel r) =>
			{
				r.date = AppTimeZoneHelper.ToLocalTimeSafe(r.date);
			});
			Tenant companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>("SELECT legal_name, address_line1, contact_number, contact_email\r\n\r\n                      FROM mastertenant.tenants\r\n\r\n                      WHERE tenant_code = @tenant_code", new { tenant_code });
			DailyBillReportRequest payload = new DailyBillReportRequest
			{
				statements = rows,
				fromdate = fromdate,
				todate = todate,
				reportTitle = "BILLS",
				CompanyName = companyInfo?.legal_name,
				CompanyAddress = companyInfo?.address_line1,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			HttpResponseMessage response = await client.PostAsync("/api/Statement/GetDailyBillReport", new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Console.WriteLine("Error in ReportClass.DailyBillReportPDF: " + ex2.Message);
			throw;
		}
	}

	public async Task<List<OpAndIpPatientDto>> GetOpPatientsAsync(string tenant_code, DateTime? fromDate = null, DateTime? toDate = null, string? search = null)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string sql = "\r\n\r\n                    SELECT \r\n\r\n                        'OP' AS Type,\r\n\r\n                        op.op_id::text AS RequestGuid,\r\n\r\n                        COALESCE(NULLIF(op.op_no, ''), op.op_id::text) AS Id,\r\n\r\n                        COALESCE(op.custid, 0) AS CustId,\r\n\r\n                        COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(op.custid::text, ''), '') AS PatientCode,\r\n\r\n                        COALESCE(NULLIF(cm.name, ''), 'Patient') AS PatientName,\r\n\r\n                        CONCAT(COALESCE(cm.ageyears, 0), ' Y ', COALESCE(cm.agemonths, 0), ' M') AS Age,\r\n\r\n                        COALESCE(NULLIF(cm.gender, ''), '') AS Gender,\r\n\r\n                        COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS MobileNo,\r\n\r\n                        COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,\r\n\r\n                        COALESCE(op.visit_date, NOW()) AS VisitDate,\r\n\r\n                        NULL::timestamp AS DischargeDate,\r\n\r\n                        '-' AS BedNo\r\n\r\n                    FROM op_registration op\r\n\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = op.custid\r\n\r\n                    LEFT JOIN doctor_master dm ON dm.dcode = op.dcode\r\n\r\n                    WHERE (COALESCE(@tenant_code, '') = '' OR op.tenant_code IS NULL OR op.tenant_code = '' OR op.tenant_code = @tenant_code)\r\n\r\n                      AND (@fromDate IS NULL OR op.visit_date >= @fromDate)\r\n\r\n                      AND (@toDate IS NULL OR op.visit_date <= @toDate)\r\n\r\n                      AND (@search::text IS NULL OR @search::text = '' \r\n\r\n                           OR LOWER(cm.name) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                           OR LOWER(cm.custcode::text) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                           OR LOWER(op.op_no) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                           OR LOWER(cm.mobile) LIKE LOWER(CONCAT('%', @search, '%')))\r\n\r\n                    ORDER BY op.visit_date DESC";
			return (await db.QueryAsync<OpAndIpPatientDto>(sql, new { tenant_code, fromDate, toDate, search }, null, 120)).ToList();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Console.WriteLine("Error in ReportClass.GetOpPatientsAsync: " + ex2.Message);
			return new List<OpAndIpPatientDto>();
		}
	}

	public async Task<List<OpAndIpPatientDto>> GetIpPatientsAsync(string tenant_code, DateTime? fromDate = null, DateTime? toDate = null, string? search = null)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string sql = "\r\n\r\n                    SELECT \r\n\r\n                        'IP' AS Type,\r\n\r\n                        ip.ip_id::text AS RequestGuid,\r\n\r\n                        COALESCE(NULLIF(ip.ip_no, ''), ip.ip_id::text) AS Id,\r\n\r\n                        COALESCE(ip.custid, 0) AS CustId,\r\n\r\n                        COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(ip.custid::text, ''), '') AS PatientCode,\r\n\r\n                        COALESCE(NULLIF(cm.name, ''), 'Patient') AS PatientName,\r\n\r\n                        CONCAT(COALESCE(cm.ageyears, 0), ' Y ', COALESCE(cm.agemonths, 0), ' M') AS Age,\r\n\r\n                        COALESCE(NULLIF(cm.gender, ''), '') AS Gender,\r\n\r\n                        COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS MobileNo,\r\n\r\n                        COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,\r\n\r\n                        COALESCE(ip.admitdate, NOW()) AS VisitDate,\r\n\r\n                        ip.dischargedate AS DischargeDate,\r\n\r\n                        COALESCE(bm.bedname, ip.bedcode::text, '-') AS BedNo\r\n\r\n                    FROM ip_registration ip\r\n\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = ip.custid\r\n\r\n                    LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode\r\n\r\n                    LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND bm.tenant_code = ip.tenant_code\r\n\r\n                    WHERE (COALESCE(@tenant_code, '') = '' OR ip.tenant_code IS NULL OR ip.tenant_code = '' OR ip.tenant_code = @tenant_code)\r\n\r\n                      AND (@fromDate IS NULL OR ip.admitdate >= @fromDate)\r\n\r\n                      AND (@toDate IS NULL OR ip.admitdate <= @toDate)\r\n\r\n                      AND (@search::text IS NULL OR @search::text = '' \r\n\r\n                           OR LOWER(cm.name) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                           OR LOWER(cm.custcode::text) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                           OR LOWER(ip.ip_no) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                           OR LOWER(cm.mobile) LIKE LOWER(CONCAT('%', @search, '%')))\r\n\r\n                    ORDER BY ip.admitdate DESC";
			return (await db.QueryAsync<OpAndIpPatientDto>(sql, new { tenant_code, fromDate, toDate, search }, null, 120)).ToList();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Console.WriteLine("Error in ReportClass.GetIpPatientsAsync: " + ex2.Message);
			return new List<OpAndIpPatientDto>();
		}
	}

	public async Task<string> GetOpReportPDF(DateTime fromdate, DateTime todate, string tenant_code)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string sql = "\r\n\r\n                    SELECT \r\n\r\n                        COALESCE(op.visit_date, NOW()) AS date,\r\n\r\n                        COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(op.custid::text, ''), '') AS custcode,\r\n\r\n                        COALESCE(NULLIF(cm.name, ''), 'Patient') AS patientname,\r\n\r\n                        COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), NULLIF(dm_lrm.doctorfullname, ''), NULLIF(dm_lrm.name, ''), 'SELF') AS referral,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(\r\n\r\n                                CONCAT_WS(', ', uc_agg.testnames_uc, lrm_agg.testnames_lrm), ''\r\n\r\n                            ),\r\n\r\n                            'OP Consultation & Services'\r\n\r\n                        ) AS testnames,\r\n\r\n                        COALESCE(NULLIF(uc_agg.total_uc, 0) + NULLIF(lrm_agg.total_lrm, 0), uc_agg.total_uc + lrm_agg.total_lrm, COALESCE(NULLIF(dm.opcharge, 0), 0)) AS totalamount,\r\n\r\n                        COALESCE(op.token_no, '') AS token_no,\r\n\r\nCOALESCE(NULLIF(regexp_replace(op.token_no, '\\D', '', 'g'), '')::numeric, COALESCE(uc_agg.token_uc + lrm_agg.token_lrm, 0), 0) AS token_amount,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(uc_agg.consult_uc + lrm_agg.consult_lrm, 0),\r\n\r\n                            COALESCE(NULLIF(dm.opcharge, 0), 0)\r\n\r\n                        ) AS consultation_amount,\r\n\r\n                        COALESCE(uc_agg.dressing_uc + lrm_agg.dressing_lrm, 0) AS dressing_amount,\r\n\r\n                        COALESCE(uc_agg.service_uc + lrm_agg.service_lrm, 0) AS service_amount,\r\n\r\n                        COALESCE(uc_agg.observe_uc + lrm_agg.observe_lrm, 0) AS observation_amount,\r\n\r\n                        COALESCE(uc_agg.other_uc + lrm_agg.other_lrm, 0) AS other_amount,\r\n\r\n                        COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb, 0) AS paidamount,\r\n\r\n                        GREATEST(0, COALESCE(NULLIF(uc_agg.total_uc, 0) + NULLIF(lrm_agg.total_lrm, 0), uc_agg.total_uc + lrm_agg.total_lrm, COALESCE(NULLIF(dm.opcharge, 0), 0)) - COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb, 0)) AS balanceamount\r\n\r\n                    FROM op_registration op\r\n\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = op.custid\r\n\r\n                    LEFT JOIN doctor_master dm ON dm.dcode = op.dcode\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT dm_sub.doctorfullname, dm_sub.name\r\n\r\n                        FROM lab_request_master lrm_doc\r\n\r\n                        JOIN doctor_master dm_sub ON dm_sub.dcode = lrm_doc.dcode\r\n\r\n                        WHERE (lrm_doc.opvisitid = op.op_id::text OR lrm_doc.sheet_id = op.op_id::text OR lrm_doc.opvisitid = op.op_no OR lrm_doc.sheet_id = op.op_no)\r\n\r\n                          AND COALESCE(lrm_doc.deleted, false) = false\r\n\r\n                        LIMIT 1\r\n\r\n                    ) dm_lrm ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT COALESCE(NULLIF(uc.particulars, ''), NULLIF(tm.name, ''), NULLIF(dm_uc.doctorfullname, ''), NULLIF(dm_uc.name, ''), uc.entrytype, uc.tcode::text), ', ') AS testnames_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS total_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'TOKEN' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%token%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS token_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'CONSULTATION' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%consult%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS consult_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'DRESSING' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%dressing%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS dressing_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'SERVICE' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%service%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS service_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'OBSERVATION' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%observ%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS observe_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('TOKEN', 'CONSULTATION', 'DRESSING', 'SERVICE', 'OBSERVATION') AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%token%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%service%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%observ%' THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS other_uc\r\n\r\n                        FROM unbilledcharges uc\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode::text = uc.tcode::text\r\n\r\n                        LEFT JOIN doctor_master dm_uc ON dm_uc.dcode::text = uc.tcode::text\r\n\r\n                        WHERE (uc.opvisitid = op.op_id::text OR uc.opvisitid = op.op_no OR LOWER(uc.opvisitid) = LOWER(op.op_id::text) OR LOWER(uc.opvisitid) = LOWER(op.op_no))\r\n\r\n                          AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('PHARMACY', 'MEDICINE', 'MEDICINES', 'DRUG', 'INVENTORY')\r\n\r\n                          AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) uc_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT tm.name, ', ') AS testnames_lrm,\r\n\r\n                            GREATEST(0, COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.totalamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.opvisitid = op.op_id::text OR lrm_mst.sheet_id = op.op_id::text OR lrm_mst.opvisitid = op.op_no OR lrm_mst.sheet_id = op.op_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) - COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrd_p.newamount, lrd_p.testamount, 0))\r\n\r\n                                FROM lab_request_master lrm_p\r\n\r\n                                INNER JOIN lab_request_details lrd_p ON lrd_p.requestguid = lrm_p.requestguid AND COALESCE(lrd_p.isdeleted, false) = false\r\n\r\n                                LEFT JOIN test_master tm_p ON tm_p.tcode = lrd_p.tcode\r\n\r\n                                WHERE (lrm_p.opvisitid = op.op_id::text OR lrm_p.sheet_id = op.op_id::text OR lrm_p.opvisitid = op.op_no OR lrm_p.sheet_id = op.op_no)\r\n\r\n                                  AND COALESCE(lrm_p.deleted, false) = false\r\n\r\n                                  AND LOWER(COALESCE(lrd_p.item_name, tm_p.name, '')) LIKE '%pharmacy%'\r\n\r\n                            ), 0)) AS total_lrm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.paidamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.opvisitid = op.op_id::text OR lrm_mst.sheet_id = op.op_id::text OR lrm_mst.opvisitid = op.op_no OR lrm_mst.sheet_id = op.op_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) AS paid_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%token%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS token_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%consult%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS consult_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%dressing%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS dressing_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%service%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS service_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%observ%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS observe_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%token%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%service%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%observ%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS other_lrm\r\n\r\n                        FROM lab_request_master lrm\r\n\r\n                        LEFT JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid AND COALESCE(lrd.isdeleted, false) = false\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode = lrd.tcode\r\n\r\n                        WHERE (lrm.opvisitid = op.op_id::text OR lrm.sheet_id = op.op_id::text OR lrm.opvisitid = op.op_no OR lrm.sheet_id = op.op_no)\r\n\r\n                          AND COALESCE(lrm.deleted, false) = false\r\n\r\n                          AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) lrm_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            COALESCE(SUM(COALESCE(rm.amountpaid, 0)), 0) AS paid_rm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(bcb.collectedamount, 0))\r\n\r\n                                FROM balancecollectionby bcb\r\n\r\n                                WHERE (LOWER(bcb.request_guid) = LOWER(op.op_id::text) OR LOWER(bcb.requestguid) = LOWER(op.op_id::text))\r\n\r\n                                  AND COALESCE(bcb.deleted, false) = false\r\n\r\n                                  AND bcb.request_guid NOT IN (\r\n\r\n                                      SELECT lrm_b.requestguid::text FROM lab_request_master lrm_b WHERE COALESCE(lrm_b.deleted, false) = false\r\n\r\n                                  )\r\n\r\n                            ), 0) AS paid_bcb\r\n\r\n                        FROM receipt_master rm\r\n\r\n                        WHERE (rm.opvisitid = op.op_id::text OR rm.opvisitid = op.op_no)\r\n\r\n                          AND COALESCE(rm.deleted, false) = false\r\n\r\n                          AND rm.receiptguid NOT IN (\r\n\r\n                              SELECT rd_b.receiptguid FROM receipt_details rd_b JOIN lab_request_master lrm_b ON lrm_b.requestguid = rd_b.requestguid WHERE COALESCE(lrm_b.deleted, false) = false AND rd_b.receiptguid IS NOT NULL\r\n\r\n                          )\r\n\r\n                    ) paid_agg ON true\r\n\r\n                    WHERE (COALESCE(@tenant_code, '') = '' OR op.tenant_code IS NULL OR op.tenant_code = '' OR op.tenant_code = @tenant_code)\r\n\r\n                      AND op.visit_date >= @fromUtc\r\n                      AND op.visit_date < @toUtc\r\n                    ORDER BY op.visit_date;\r\n\r\n                ";
			DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
			DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
			List<DailyBillReportModel> rows = (await db.QueryAsync<DailyBillReportModel>(sql, new { fromUtc, toUtc, tenant_code }, null, 120)).ToList();
			foreach (DailyBillReportModel row in rows)
			{
				row.date = AppTimeZoneHelper.ToLocalTimeSafe(row.date);
				row.service_amount += row.other_amount;
				row.other_amount = 0m;
				decimal sumCats = row.token_amount + row.consultation_amount + row.dressing_amount + row.service_amount + row.observation_amount;
				if (sumCats > row.totalamount)
				{
					row.totalamount = sumCats;
				}
				decimal unallocated = row.totalamount - sumCats;
				if (unallocated > 0m)
				{
					row.service_amount += unallocated;
				}
				row.balanceamount = Math.Max(0m, row.totalamount - row.paidamount);
			}
			Tenant companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>("SELECT legal_name, address_line1, contact_number, contact_email\r\n\r\n                      FROM mastertenant.tenants\r\n\r\n                      WHERE tenant_code = @tenant_code", new { tenant_code }, null, 120);
			DailyBillReportRequest payload = new DailyBillReportRequest
			{
				statements = rows,
				fromdate = fromdate,
				todate = todate,
				reportTitle = "OP LIST",
				CompanyName = companyInfo?.legal_name,
				CompanyAddress = companyInfo?.address_line1,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			HttpResponseMessage response = await client.PostAsync("/api/Statement/GetDailyBillReport", new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("Error in ReportClass.GetOpReportPDF: " + ex3.Message);
			throw;
		}
	}

	public async Task<string> GetIpReportPDF(DateTime fromdate, DateTime todate, string tenant_code)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string sql = "\r\n\r\n                    SELECT \r\n\r\n                        COALESCE(ip.admitdate, NOW()) AS date,\r\n\r\n                        COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(ip.custid::text, ''), '') AS custcode,\r\n\r\n                        COALESCE(NULLIF(cm.name, ''), 'Patient') AS patientname,\r\n\r\n                        COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), NULLIF(dm_lrm.doctorfullname, ''), NULLIF(dm_lrm.name, ''), 'SELF') AS referral,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(\r\n\r\n                                CONCAT_WS(', ', uc_agg.testnames_uc, lrm_agg.testnames_lrm), ''\r\n\r\n                            ),\r\n\r\n                            CONCAT_WS(' - ', 'IP Stay & Services', NULLIF(bm.bedname, ''))\r\n\r\n                        ) AS testnames,\r\n\r\n                        COALESCE(NULLIF(uc_agg.total_uc + lrm_agg.total_lrm, 0), COALESCE(ip.insurance_approved_amount, 0)) AS totalamount,\r\n\r\n                        '' AS token_no,\r\n\r\n                        COALESCE(uc_agg.token_uc + lrm_agg.token_lrm, 0) AS token_amount,\r\n\r\n                        COALESCE(uc_agg.consult_uc + lrm_agg.consult_lrm, 0) AS consultation_amount,\r\n\r\n                        COALESCE(uc_agg.dressing_uc + lrm_agg.dressing_lrm, 0) AS dressing_amount,\r\n\r\n                        COALESCE(uc_agg.service_uc + lrm_agg.service_lrm, 0) AS service_amount,\r\n\r\n                        COALESCE(uc_agg.observe_uc + lrm_agg.observe_lrm, 0) AS observation_amount,\r\n\r\n                        COALESCE(uc_agg.other_uc + lrm_agg.other_lrm, 0) AS other_amount,\r\n\r\n                        COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb + paid_agg.paid_adv, 0) AS paidamount,\r\n\r\n                        GREATEST(0, COALESCE(NULLIF(uc_agg.total_uc + lrm_agg.total_lrm, 0), COALESCE(ip.insurance_approved_amount, 0)) - COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb + paid_agg.paid_adv, 0)) AS balanceamount\r\n\r\n                    FROM ip_registration ip\r\n\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = ip.custid\r\n\r\n                    LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode\r\n\r\n                    LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND (bm.tenant_code = ip.tenant_code OR ip.tenant_code IS NULL)\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT dm_sub.doctorfullname, dm_sub.name\r\n\r\n                        FROM lab_request_master lrm_doc\r\n\r\n                        JOIN doctor_master dm_sub ON dm_sub.dcode = lrm_doc.dcode\r\n\r\n                        WHERE (lrm_doc.ip_id::text = ip.ip_id::text OR lrm_doc.sheet_id = ip.ip_id::text OR lrm_doc.ip_id::text = ip.ip_no OR lrm_doc.sheet_id = ip.ip_no)\r\n\r\n                          AND COALESCE(lrm_doc.deleted, false) = false\r\n\r\n                        LIMIT 1\r\n\r\n                    ) dm_lrm ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT COALESCE(NULLIF(tm.name, ''), NULLIF(rm.name, ''), NULLIF(bm_uc.bedname, ''), uc.particulars, uc.entrytype, uc.tcode::text), ', ') AS testnames_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS total_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) IN ('TOKEN', 'REGISTRATION', 'ADMISSION') OR LOWER(COALESCE(uc.particulars, '')) LIKE '%token%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%admit%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%registration%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS token_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'CONSULTATION' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%consult%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%doctor%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS consult_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'DRESSING' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%dressing%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%nursing%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS dressing_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'SERVICE' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%service%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%lab%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%scan%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%x-ray%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS service_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) IN ('OBSERVATION', 'ROOM', 'BED', 'ROOMRENT') OR LOWER(COALESCE(uc.particulars, '')) LIKE '%observ%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%room%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%bed%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS observe_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('TOKEN', 'REGISTRATION', 'ADMISSION', 'CONSULTATION', 'DRESSING', 'SERVICE', 'OBSERVATION', 'ROOM', 'BED', 'ROOMRENT') AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%token%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%admit%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%registration%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%doctor%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%nursing%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%service%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%lab%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%scan%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%x-ray%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%observ%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%room%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%bed%' THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS other_uc\r\n\r\n                        FROM unbilledcharges uc\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode::text = uc.tcode::text\r\n\r\n                        LEFT JOIN public.roomtype_master rm ON rm.rmtcode = uc.tcode AND (rm.tenant_code = uc.tenant_code OR uc.tenant_code IS NULL)\r\n\r\n                        LEFT JOIN public.bed_master bm_uc ON bm_uc.bedcode = uc.bedcode AND (bm_uc.tenant_code = uc.tenant_code OR uc.tenant_code IS NULL)\r\n\r\n                        WHERE (TRIM(LOWER(uc.ip_id::text)) = TRIM(LOWER(ip.ip_id::text)) OR TRIM(LOWER(uc.ip_id::text)) = TRIM(LOWER(ip.ip_no)))\r\n\r\n                          AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('PHARMACY', 'MEDICINE', 'MEDICINES', 'DRUG', 'INVENTORY')\r\n\r\n                          AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) uc_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT tm.name, ', ') AS testnames_lrm,\r\n\r\n                            GREATEST(0, COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.totalamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.ip_id::text = ip.ip_id::text OR lrm_mst.sheet_id = ip.ip_id::text OR lrm_mst.ip_id::text = ip.ip_no OR lrm_mst.sheet_id = ip.ip_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) - COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrd_p.newamount, lrd_p.testamount, 0))\r\n\r\n                                FROM lab_request_master lrm_p\r\n\r\n                                INNER JOIN lab_request_details lrd_p ON lrd_p.requestguid = lrm_p.requestguid AND COALESCE(lrd_p.isdeleted, false) = false\r\n\r\n                                LEFT JOIN test_master tm_p ON tm_p.tcode = lrd_p.tcode\r\n\r\n                                WHERE (lrm_p.ip_id::text = ip.ip_id::text OR lrm_p.sheet_id = ip.ip_id::text OR lrm_p.ip_id::text = ip.ip_no OR lrm_p.sheet_id = ip.ip_no)\r\n\r\n                                  AND COALESCE(lrm_p.deleted, false) = false\r\n\r\n                                  AND LOWER(COALESCE(lrd_p.item_name, tm_p.name, '')) LIKE '%pharmacy%'\r\n\r\n                            ), 0)) AS total_lrm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.paidamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.ip_id::text = ip.ip_id::text OR lrm_mst.sheet_id = ip.ip_id::text OR lrm_mst.ip_id::text = ip.ip_no OR lrm_mst.sheet_id = ip.ip_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) AS paid_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%token%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%admit%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%registration%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS token_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%consult%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%doctor%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS consult_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%dressing%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%nursing%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS dressing_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%service%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%lab%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%scan%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%x-ray%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS service_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%observ%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%room%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%bed%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS observe_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%token%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%admit%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%registration%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%doctor%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%nursing%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%service%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%lab%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%scan%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%x-ray%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%observ%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%room%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%bed%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS other_lrm\r\n\r\n                        FROM lab_request_master lrm\r\n\r\n                        LEFT JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid AND COALESCE(lrd.isdeleted, false) = false\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode = lrd.tcode\r\n\r\n                        WHERE (lrm.ip_id::text = ip.ip_id::text OR lrm.sheet_id = ip.ip_id::text OR lrm.ip_id::text = ip.ip_no OR lrm.sheet_id = ip.ip_no)\r\n\r\n                          AND COALESCE(lrm.deleted, false) = false\r\n\r\n                          AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) lrm_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            0 AS paid_rm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(bcb.collectedamount, 0))\r\n\r\n                                FROM balancecollectionby bcb\r\n\r\n                                WHERE (LOWER(bcb.request_guid) = LOWER(ip.ip_id::text) OR LOWER(bcb.requestguid) = LOWER(ip.ip_id::text))\r\n\r\n                                  AND COALESCE(bcb.deleted, false) = false\r\n\r\n                                  AND bcb.request_guid NOT IN (\r\n\r\n                                      SELECT lrm_b.requestguid::text FROM lab_request_master lrm_b WHERE COALESCE(lrm_b.deleted, false) = false\r\n\r\n                                  )\r\n\r\n                            ), 0) AS paid_bcb,\r\n\r\n                            0 AS paid_adv\r\n\r\n                    ) paid_agg ON true\r\n\r\n                    WHERE (COALESCE(@tenant_code, '') = '' OR ip.tenant_code IS NULL OR ip.tenant_code = '' OR ip.tenant_code = @tenant_code)\r\n\r\n                      AND ip.admitdate >= @fromUtc\r\n\r\n                      AND ip.admitdate < @toUtc\r\n\r\n                      AND COALESCE(ip.isdeleted, false) = false\r\n\r\n                    ORDER BY ip.admitdate;\r\n\r\n                ";
			DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
			DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
			List<DailyBillReportModel> rows = (await db.QueryAsync<DailyBillReportModel>(sql, new
			{
				fromUtc = fromUtc,
				toUtc = toUtc,
				tenant_code = tenant_code,
				fromdate = fromUtc,
				todate = toUtc
			}, null, 120)).ToList();
			foreach (DailyBillReportModel row in rows)
			{
				row.date = AppTimeZoneHelper.ToLocalTimeSafe(row.date);
				row.service_amount += row.other_amount;
				row.other_amount = 0m;
				decimal sumCats = row.token_amount + row.consultation_amount + row.dressing_amount + row.service_amount + row.observation_amount;
				if (sumCats > row.totalamount)
				{
					row.totalamount = sumCats;
				}
				decimal unallocated = row.totalamount - sumCats;
				if (unallocated > 0m)
				{
					row.service_amount += unallocated;
				}
				row.balanceamount = Math.Max(0m, row.totalamount - row.paidamount);
			}
			Tenant companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>("SELECT legal_name, address_line1, contact_number, contact_email\r\n\r\n                      FROM mastertenant.tenants\r\n\r\n                      WHERE tenant_code = @tenant_code", new { tenant_code }, null, 120);
			DailyBillReportRequest payload = new DailyBillReportRequest
			{
				statements = rows,
				fromdate = fromdate,
				todate = todate,
				reportTitle = "IP LIST",
				CompanyName = companyInfo?.legal_name,
				CompanyAddress = companyInfo?.address_line1,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			HttpResponseMessage response = await client.PostAsync("/api/Statement/GetDailyBillReport", new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("Error in ReportClass.GetIpReportPDF: " + ex3.Message);
			throw;
		}
	}

	public async Task<string> GetDoctorwiseOpReportPDF(DateTime fromdate, DateTime todate, string tenant_code)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string sql = "\r\n\r\n                    SELECT \r\n\r\n                        COALESCE(op.visit_date, NOW()) AS date,\r\n\r\n                        COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(op.custid::text, ''), '') AS custcode,\r\n\r\n                        COALESCE(NULLIF(cm.name, ''), 'Patient') AS patientname,\r\n\r\n                        COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), NULLIF(dm_lrm.doctorfullname, ''), NULLIF(dm_lrm.name, ''), 'SELF') AS referral,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(\r\n\r\n                                CONCAT_WS(', ', uc_agg.testnames_uc, lrm_agg.testnames_lrm), ''\r\n\r\n                            ),\r\n\r\n                            'OP Consultation & Services'\r\n\r\n                        ) AS testnames,\r\n\r\n                        COALESCE(NULLIF(uc_agg.total_uc, 0) + NULLIF(lrm_agg.total_lrm, 0), uc_agg.total_uc + lrm_agg.total_lrm, COALESCE(NULLIF(dm.opcharge, 0), 0)) AS totalamount,\r\n\r\n                        COALESCE(op.token_no, '') AS token_no,\r\n\r\nCOALESCE(NULLIF(regexp_replace(op.token_no, '\\D', '', 'g'), '')::numeric, COALESCE(uc_agg.token_uc + lrm_agg.token_lrm, 0), 0) AS token_amount,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(uc_agg.consult_uc + lrm_agg.consult_lrm, 0),\r\n\r\n                            COALESCE(NULLIF(dm.opcharge, 0), 0)\r\n\r\n                        ) AS consultation_amount,\r\n\r\n                        COALESCE(uc_agg.dressing_uc + lrm_agg.dressing_lrm, 0) AS dressing_amount,\r\n\r\n                        COALESCE(uc_agg.service_uc + lrm_agg.service_lrm, 0) AS service_amount,\r\n\r\n                        COALESCE(uc_agg.observe_uc + lrm_agg.observe_lrm, 0) AS observation_amount,\r\n\r\n                        COALESCE(uc_agg.other_uc + lrm_agg.other_lrm, 0) AS other_amount,\r\n\r\n                        COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb, 0) AS paidamount,\r\n\r\n                        GREATEST(0, COALESCE(NULLIF(uc_agg.total_uc, 0) + NULLIF(lrm_agg.total_lrm, 0), uc_agg.total_uc + lrm_agg.total_lrm, COALESCE(NULLIF(dm.opcharge, 0), 0)) - COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb, 0)) AS balanceamount\r\n\r\n                    FROM op_registration op\r\n\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = op.custid\r\n\r\n                    LEFT JOIN doctor_master dm ON dm.dcode = op.dcode\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT dm_sub.doctorfullname, dm_sub.name\r\n\r\n                        FROM lab_request_master lrm_doc\r\n\r\n                        JOIN doctor_master dm_sub ON dm_sub.dcode = lrm_doc.dcode\r\n\r\n                        WHERE (lrm_doc.opvisitid = op.op_id::text OR lrm_doc.sheet_id = op.op_id::text OR lrm_doc.opvisitid = op.op_no OR lrm_doc.sheet_id = op.op_no)\r\n\r\n                          AND COALESCE(lrm_doc.deleted, false) = false\r\n\r\n                        LIMIT 1\r\n\r\n                    ) dm_lrm ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT COALESCE(NULLIF(uc.particulars, ''), NULLIF(tm.name, ''), NULLIF(dm_uc.doctorfullname, ''), NULLIF(dm_uc.name, ''), uc.entrytype, uc.tcode::text), ', ') AS testnames_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS total_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'TOKEN' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%token%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS token_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'CONSULTATION' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%consult%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS consult_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'DRESSING' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%dressing%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS dressing_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'SERVICE' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%service%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS service_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'OBSERVATION' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%observ%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS observe_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('TOKEN', 'CONSULTATION', 'DRESSING', 'SERVICE', 'OBSERVATION') AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%token%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%service%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%observ%' THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS other_uc\r\n\r\n                        FROM unbilledcharges uc\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode::text = uc.tcode::text\r\n\r\n                        LEFT JOIN doctor_master dm_uc ON dm_uc.dcode::text = uc.tcode::text\r\n\r\n                        WHERE (uc.opvisitid = op.op_id::text OR uc.opvisitid = op.op_no OR LOWER(uc.opvisitid) = LOWER(op.op_id::text) OR LOWER(uc.opvisitid) = LOWER(op.op_no))\r\n\r\n                          AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('PHARMACY', 'MEDICINE', 'MEDICINES', 'DRUG', 'INVENTORY')\r\n\r\n                          AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) uc_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT tm.name, ', ') AS testnames_lrm,\r\n\r\n                            GREATEST(0, COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.totalamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.opvisitid = op.op_id::text OR lrm_mst.sheet_id = op.op_id::text OR lrm_mst.opvisitid = op.op_no OR lrm_mst.sheet_id = op.op_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) - COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrd_p.newamount, lrd_p.testamount, 0))\r\n\r\n                                FROM lab_request_master lrm_p\r\n\r\n                                INNER JOIN lab_request_details lrd_p ON lrd_p.requestguid = lrm_p.requestguid AND COALESCE(lrd_p.isdeleted, false) = false\r\n\r\n                                LEFT JOIN test_master tm_p ON tm_p.tcode = lrd_p.tcode\r\n\r\n                                WHERE (lrm_p.opvisitid = op.op_id::text OR lrm_p.sheet_id = op.op_id::text OR lrm_p.opvisitid = op.op_no OR lrm_p.sheet_id = op.op_no)\r\n\r\n                                  AND COALESCE(lrm_p.deleted, false) = false\r\n\r\n                                  AND LOWER(COALESCE(lrd_p.item_name, tm_p.name, '')) LIKE '%pharmacy%'\r\n\r\n                            ), 0)) AS total_lrm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.paidamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.opvisitid = op.op_id::text OR lrm_mst.sheet_id = op.op_id::text OR lrm_mst.opvisitid = op.op_no OR lrm_mst.sheet_id = op.op_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) AS paid_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%token%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS token_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%consult%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS consult_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%dressing%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS dressing_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%service%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS service_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%observ%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS observe_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%token%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%service%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%observ%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS other_lrm\r\n\r\n                        FROM lab_request_master lrm\r\n\r\n                        LEFT JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid AND COALESCE(lrd.isdeleted, false) = false\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode = lrd.tcode\r\n\r\n                        WHERE (lrm.opvisitid = op.op_id::text OR lrm.sheet_id = op.op_id::text OR lrm.opvisitid = op.op_no OR lrm.sheet_id = op.op_no)\r\n\r\n                          AND COALESCE(lrm.deleted, false) = false\r\n\r\n                          AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) lrm_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            COALESCE(SUM(COALESCE(rm.amountpaid, 0)), 0) AS paid_rm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(bcb.collectedamount, 0))\r\n\r\n                                FROM balancecollectionby bcb\r\n\r\n                                WHERE (LOWER(bcb.request_guid) = LOWER(op.op_id::text) OR LOWER(bcb.requestguid) = LOWER(op.op_id::text))\r\n\r\n                                  AND COALESCE(bcb.deleted, false) = false\r\n\r\n                                  AND bcb.request_guid NOT IN (\r\n\r\n                                      SELECT lrm_b.requestguid::text FROM lab_request_master lrm_b WHERE COALESCE(lrm_b.deleted, false) = false\r\n\r\n                                  )\r\n\r\n                            ), 0) AS paid_bcb\r\n\r\n                        FROM receipt_master rm\r\n\r\n                        WHERE (rm.opvisitid = op.op_id::text OR rm.opvisitid = op.op_no)\r\n\r\n                          AND COALESCE(rm.deleted, false) = false\r\n\r\n                          AND rm.receiptguid NOT IN (\r\n\r\n                              SELECT rd_b.receiptguid FROM receipt_details rd_b JOIN lab_request_master lrm_b ON lrm_b.requestguid = rd_b.requestguid WHERE COALESCE(lrm_b.deleted, false) = false AND rd_b.receiptguid IS NOT NULL\r\n\r\n                          )\r\n\r\n                    ) paid_agg ON true\r\n\r\n                    WHERE (COALESCE(@tenant_code, '') = '' OR op.tenant_code IS NULL OR op.tenant_code = '' OR op.tenant_code = @tenant_code)\r\n\r\n                      AND op.visit_date >= @fromUtc\r\n                      AND op.visit_date < @toUtc\r\n                    ORDER BY dm.doctorfullname, op.visit_date;\r\n\r\n                ";
			DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
			DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
			List<DailyBillReportModel> rows = (await db.QueryAsync<DailyBillReportModel>(sql, new { fromUtc, toUtc, tenant_code }, null, 120)).ToList();
			foreach (DailyBillReportModel row in rows)
			{
				row.date = AppTimeZoneHelper.ToLocalTimeSafe(row.date);
				row.service_amount += row.other_amount;
				row.other_amount = 0m;
				decimal sumCats = row.token_amount + row.consultation_amount + row.dressing_amount + row.service_amount + row.observation_amount;
				if (sumCats > row.totalamount)
				{
					row.totalamount = sumCats;
				}
				decimal unallocated = row.totalamount - sumCats;
				if (unallocated > 0m)
				{
					row.service_amount += unallocated;
				}
				row.balanceamount = Math.Max(0m, row.totalamount - row.paidamount);
			}
			Tenant companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>("SELECT legal_name, address_line1, contact_number, contact_email\r\n\r\n                      FROM mastertenant.tenants\r\n\r\n                      WHERE tenant_code = @tenant_code", new { tenant_code }, null, 120);
			DailyBillReportRequest payload = new DailyBillReportRequest
			{
				statements = rows,
				fromdate = fromdate,
				todate = todate,
				reportTitle = "Doctor OP List",
				CompanyName = companyInfo?.legal_name,
				CompanyAddress = companyInfo?.address_line1,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			HttpResponseMessage response = await client.PostAsync("/api/Statement/GetDailyBillReport", new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("Error in ReportClass.GetDoctorwiseOpReportPDF: " + ex3.Message);
			throw;
		}
	}

	public async Task<string> GetDoctorwiseIpReportPDF(DateTime fromdate, DateTime todate, string tenant_code)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string sql = "\r\n\r\n                    SELECT \r\n\r\n                        COALESCE(ip.admitdate, NOW()) AS date,\r\n\r\n                        COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(ip.custid::text, ''), '') AS custcode,\r\n\r\n                        COALESCE(NULLIF(cm.name, ''), 'Patient') AS patientname,\r\n\r\n                        COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), NULLIF(dm_lrm.doctorfullname, ''), NULLIF(dm_lrm.name, ''), 'SELF') AS referral,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(\r\n\r\n                                CONCAT_WS(', ', uc_agg.testnames_uc, lrm_agg.testnames_lrm), ''\r\n\r\n                            ),\r\n\r\n                            CONCAT_WS(' - ', 'IP Stay & Services', NULLIF(bm.bedname, ''))\r\n\r\n                        ) AS testnames,\r\n\r\n                        COALESCE(NULLIF(uc_agg.total_uc + lrm_agg.total_lrm, 0), COALESCE(ip.insurance_approved_amount, 0)) AS totalamount,\r\n\r\n                        '' AS token_no,\r\n\r\n                        COALESCE(uc_agg.token_uc + lrm_agg.token_lrm, 0) AS token_amount,\r\n\r\n                        COALESCE(uc_agg.consult_uc + lrm_agg.consult_lrm, 0) AS consultation_amount,\r\n\r\n                        COALESCE(uc_agg.dressing_uc + lrm_agg.dressing_lrm, 0) AS dressing_amount,\r\n\r\n                        COALESCE(uc_agg.service_uc + lrm_agg.service_lrm, 0) AS service_amount,\r\n\r\n                        COALESCE(uc_agg.observe_uc + lrm_agg.observe_lrm, 0) AS observation_amount,\r\n\r\n                        COALESCE(uc_agg.other_uc + lrm_agg.other_lrm, 0) AS other_amount,\r\n\r\n                        COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb + paid_agg.paid_adv, 0) AS paidamount,\r\n\r\n                        GREATEST(0, COALESCE(NULLIF(uc_agg.total_uc + lrm_agg.total_lrm, 0), COALESCE(ip.insurance_approved_amount, 0)) - COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb + paid_agg.paid_adv, 0)) AS balanceamount\r\n\r\n                    FROM ip_registration ip\r\n\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = ip.custid\r\n\r\n                    LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode\r\n\r\n                    LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND (bm.tenant_code = ip.tenant_code OR ip.tenant_code IS NULL)\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT dm_sub.doctorfullname, dm_sub.name\r\n\r\n                        FROM lab_request_master lrm_doc\r\n\r\n                        JOIN doctor_master dm_sub ON dm_sub.dcode = lrm_doc.dcode\r\n\r\n                        WHERE (lrm_doc.ip_id::text = ip.ip_id::text OR lrm_doc.sheet_id = ip.ip_id::text OR lrm_doc.ip_id::text = ip.ip_no OR lrm_doc.sheet_id = ip.ip_no)\r\n\r\n                          AND COALESCE(lrm_doc.deleted, false) = false\r\n\r\n                        LIMIT 1\r\n\r\n                    ) dm_lrm ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT COALESCE(NULLIF(tm.name, ''), NULLIF(rm.name, ''), NULLIF(bm_uc.bedname, ''), uc.particulars, uc.entrytype, uc.tcode::text), ', ') AS testnames_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS total_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) IN ('TOKEN', 'REGISTRATION', 'ADMISSION') OR LOWER(COALESCE(uc.particulars, '')) LIKE '%token%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%admit%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%registration%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS token_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'CONSULTATION' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%consult%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%doctor%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS consult_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'DRESSING' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%dressing%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%nursing%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS dressing_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) = 'SERVICE' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%service%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%lab%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%scan%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%x-ray%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS service_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND (UPPER(COALESCE(uc.entrytype, '')) IN ('OBSERVATION', 'ROOM', 'BED', 'ROOMRENT') OR LOWER(COALESCE(uc.particulars, '')) LIKE '%observ%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%room%' OR LOWER(COALESCE(uc.particulars, '')) LIKE '%bed%') THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS observe_uc,\r\n\r\n                            COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('TOKEN', 'REGISTRATION', 'ADMISSION', 'CONSULTATION', 'DRESSING', 'SERVICE', 'OBSERVATION', 'ROOM', 'BED', 'ROOMRENT') AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%token%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%admit%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%registration%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%doctor%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%nursing%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%service%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%lab%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%scan%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%x-ray%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%observ%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%room%' AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%bed%' THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS other_uc\r\n\r\n                        FROM unbilledcharges uc\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode::text = uc.tcode::text\r\n\r\n                        LEFT JOIN public.roomtype_master rm ON rm.rmtcode = uc.tcode AND (rm.tenant_code = uc.tenant_code OR uc.tenant_code IS NULL)\r\n\r\n                        LEFT JOIN public.bed_master bm_uc ON bm_uc.bedcode = uc.bedcode AND (bm_uc.tenant_code = uc.tenant_code OR uc.tenant_code IS NULL)\r\n\r\n                        WHERE (TRIM(LOWER(uc.ip_id::text)) = TRIM(LOWER(ip.ip_id::text)) OR TRIM(LOWER(uc.ip_id::text)) = TRIM(LOWER(ip.ip_no)))\r\n\r\n                          AND UPPER(COALESCE(uc.entrytype, '')) NOT IN ('PHARMACY', 'MEDICINE', 'MEDICINES', 'DRUG', 'INVENTORY')\r\n\r\n                          AND LOWER(COALESCE(uc.particulars, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) uc_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            STRING_AGG(DISTINCT tm.name, ', ') AS testnames_lrm,\r\n\r\n                            GREATEST(0, COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.totalamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.ip_id::text = ip.ip_id::text OR lrm_mst.sheet_id = ip.ip_id::text OR lrm_mst.ip_id::text = ip.ip_no OR lrm_mst.sheet_id = ip.ip_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) - COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrd_p.newamount, lrd_p.testamount, 0))\r\n\r\n                                FROM lab_request_master lrm_p\r\n\r\n                                INNER JOIN lab_request_details lrd_p ON lrd_p.requestguid = lrm_p.requestguid AND COALESCE(lrd_p.isdeleted, false) = false\r\n\r\n                                LEFT JOIN test_master tm_p ON tm_p.tcode = lrd_p.tcode\r\n\r\n                                WHERE (lrm_p.ip_id::text = ip.ip_id::text OR lrm_p.sheet_id = ip.ip_id::text OR lrm_p.ip_id::text = ip.ip_no OR lrm_p.sheet_id = ip.ip_no)\r\n\r\n                                  AND COALESCE(lrm_p.deleted, false) = false\r\n\r\n                                  AND LOWER(COALESCE(lrd_p.item_name, tm_p.name, '')) LIKE '%pharmacy%'\r\n\r\n                            ), 0)) AS total_lrm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(lrm_mst.paidamount, 0))\r\n\r\n                                FROM lab_request_master lrm_mst\r\n\r\n                                WHERE (lrm_mst.ip_id::text = ip.ip_id::text OR lrm_mst.sheet_id = ip.ip_id::text OR lrm_mst.ip_id::text = ip.ip_no OR lrm_mst.sheet_id = ip.ip_no)\r\n\r\n                                  AND COALESCE(lrm_mst.deleted, false) = false\r\n\r\n                            ), 0) AS paid_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%token%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%admit%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%registration%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS token_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%consult%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%doctor%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS consult_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%dressing%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%nursing%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS dressing_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%service%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%lab%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%scan%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%x-ray%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS service_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN (LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%observ%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%room%' OR LOWER(COALESCE(lrd.item_name, tm.name, '')) LIKE '%bed%') THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS observe_lrm,\r\n\r\n                            COALESCE(SUM(CASE WHEN LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%token%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%admit%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%registration%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%consult%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%doctor%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%dressing%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%nursing%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%service%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%lab%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%scan%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%x-ray%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%observ%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%room%' AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%bed%' THEN COALESCE(lrd.newamount, lrd.testamount, 0) ELSE 0 END), 0) AS other_lrm\r\n\r\n                        FROM lab_request_master lrm\r\n\r\n                        LEFT JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid AND COALESCE(lrd.isdeleted, false) = false\r\n\r\n                        LEFT JOIN test_master tm ON tm.tcode = lrd.tcode\r\n\r\n                        WHERE (lrm.ip_id::text = ip.ip_id::text OR lrm.sheet_id = ip.ip_id::text OR lrm.ip_id::text = ip.ip_no OR lrm.sheet_id = ip.ip_no)\r\n\r\n                          AND COALESCE(lrm.deleted, false) = false\r\n\r\n                          AND LOWER(COALESCE(lrd.item_name, tm.name, '')) NOT LIKE '%pharmacy%'\r\n\r\n                    ) lrm_agg ON true\r\n\r\n                    LEFT JOIN LATERAL (\r\n\r\n                        SELECT \r\n\r\n                            COALESCE(SUM(COALESCE(rm.amountpaid, 0)), 0) AS paid_rm,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(bcb.collectedamount, 0))\r\n\r\n                                FROM balancecollectionby bcb\r\n\r\n                                WHERE (LOWER(bcb.request_guid) = LOWER(ip.ip_id::text) OR LOWER(bcb.requestguid) = LOWER(ip.ip_id::text))\r\n\r\n                                  AND COALESCE(bcb.deleted, false) = false\r\n\r\n                                  AND bcb.request_guid NOT IN (\r\n\r\n                                      SELECT lrm_b.requestguid::text FROM lab_request_master lrm_b WHERE COALESCE(lrm_b.deleted, false) = false\r\n\r\n                                  )\r\n\r\n                            ), 0) AS paid_bcb,\r\n\r\n                            COALESCE((\r\n\r\n                                SELECT SUM(COALESCE(ra.receiptamount, 0))\r\n\r\n                                FROM receipt_advances ra\r\n\r\n                                INNER JOIN receipt_master rm_adv ON ra.receiptguid = rm_adv.receiptguid AND COALESCE(rm_adv.isdeleted, false) = false AND COALESCE(rm_adv.deleted, false) = false\r\n\r\n                                WHERE rm_adv.custid = ip.custid AND COALESCE(ra.deleted, false) = false AND ra.requestguid IS NULL\r\n\r\n                            ), 0) AS paid_adv\r\n\r\n                        FROM receipt_master rm\r\n\r\n                        WHERE (rm.opvisitid = ip.ip_id::text OR rm.opvisitid = ip.ip_no)\r\n\r\n                          AND COALESCE(rm.deleted, false) = false\r\n\r\n                          AND rm.receiptguid NOT IN (\r\n\r\n                              SELECT rd_b.receiptguid FROM receipt_details rd_b JOIN lab_request_master lrm_b ON lrm_b.requestguid = rd_b.requestguid WHERE COALESCE(lrm_b.deleted, false) = false AND rd_b.receiptguid IS NOT NULL\r\n\r\n                          )\r\n\r\n                    ) paid_agg ON true\r\n\r\n                    WHERE (COALESCE(@tenant_code, '') = '' OR ip.tenant_code IS NULL OR ip.tenant_code = '' OR ip.tenant_code = @tenant_code)\r\n\r\n                      AND ip.admitdate >= @fromUtc\r\n                      AND ip.admitdate < @toUtc\r\n                    ORDER BY dm.doctorfullname, ip.admitdate;\r\n\r\n                ";
			DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
			DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
			List<DailyBillReportModel> rows = (await db.QueryAsync<DailyBillReportModel>(sql, new { fromUtc, toUtc, tenant_code }, null, 120)).ToList();
			foreach (DailyBillReportModel row in rows)
			{
				row.date = AppTimeZoneHelper.ToLocalTimeSafe(row.date);
				row.service_amount += row.other_amount;
				row.other_amount = 0m;
				decimal sumCats = row.token_amount + row.consultation_amount + row.dressing_amount + row.service_amount + row.observation_amount;
				if (sumCats > row.totalamount)
				{
					row.totalamount = sumCats;
				}
				decimal unallocated = row.totalamount - sumCats;
				if (unallocated > 0m)
				{
					row.service_amount += unallocated;
				}
				row.balanceamount = Math.Max(0m, row.totalamount - row.paidamount);
			}
			Tenant companyInfo = await db.QueryFirstOrDefaultAsync<Tenant>("SELECT legal_name, address_line1, contact_number, contact_email\r\n\r\n                      FROM mastertenant.tenants\r\n\r\n                      WHERE tenant_code = @tenant_code", new { tenant_code }, null, 120);
			DailyBillReportRequest payload = new DailyBillReportRequest
			{
				statements = rows,
				fromdate = fromdate,
				todate = todate,
				reportTitle = "Doctor IP List",
				CompanyName = companyInfo?.legal_name,
				CompanyAddress = companyInfo?.address_line1,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			HttpResponseMessage response = await client.PostAsync("/api/Statement/GetDailyBillReport", new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("Error in ReportClass.GetDoctorwiseIpReportPDF: " + ex3.Message);
			throw;
		}
	}

	public async Task<string?> GetPharmacyBillAsync(string billNo, string tenantCode, string orientation = "portrait")
	{
		try
		{
			string inventoryConn = _config.GetConnectionString("inventory_conn");
			if (string.IsNullOrEmpty(inventoryConn))
			{
				throw new Exception("Inventory connection string is not configured.");
			}
			using IDbConnection db = new NpgsqlConnection(inventoryConn);
			PharmacyBillResponse response = new PharmacyBillResponse();
			using (IDbConnection mainDb = new NpgsqlConnection(_conn))
			{
				LabSettingModel.lab_settings labSettings = await mainDb.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>("SELECT * FROM lab_settings WHERE tenant_code = @tenantCode AND COALESCE(deleted, false) = false ORDER BY bh_code LIMIT 1", new { tenantCode });
				response.ShowHeaderFooter = labSettings?.show_pharmacy_header_footer_image ?? labSettings?.show_bill_header_footer_image ?? true;
				if (response.ShowHeaderFooter)
				{
					object tenant = await mainDb.QueryFirstOrDefaultAsync<object>("SELECT logo_url FROM mastertenant.tenants WHERE tenant_code = @tenantCode", new { tenantCode });
					response.HeaderImagePath = labSettings?.pharmacy_header_path ?? labSettings?.pharmacy_header_image_path ?? labSettings?.header_path ?? labSettings?.header_image_path ?? ((dynamic)tenant)?.logo_url;
					response.FooterImagePath = labSettings?.pharmacy_footer_path ?? labSettings?.pharmacy_footer_image_path ?? labSettings?.footer_path ?? labSettings?.footer_image_path;
				}
				object companyInfo = await mainDb.QueryFirstOrDefaultAsync<object>("\r\n\r\n                        SELECT\r\n\r\n                            legal_name,\r\n\r\n                            COALESCE(address_line1,  '') AS address_line1,\r\n\r\n                            COALESCE(contact_number, '') AS contact_number,\r\n\r\n                            COALESCE(contact_email,  '') AS contact_email,\r\n\r\n                            COALESCE(gst_number,     '') AS gst_number\r\n\r\n                        FROM mastertenant.tenants\r\n\r\n                        WHERE tenant_code = @tenantCode", new { tenantCode });
				response.LabName = ((dynamic)companyInfo)?.legal_name ?? string.Empty;
				response.BranchName = "";
				response.Address = ((dynamic)companyInfo)?.address_line1 ?? string.Empty;
				response.MobileNo = ((dynamic)companyInfo)?.contact_number ?? string.Empty;
				response.Email = ((dynamic)companyInfo)?.contact_email ?? string.Empty;
				response.GSTNo = ((dynamic)companyInfo)?.gst_number ?? string.Empty;
				response.logo = null;
				response.isletterhead = response.ShowHeaderFooter;
				response.billauthorizedby = response.LabName;
				response.billauthorizesignature = null;
				response.Orientation = orientation;
			}
			string sqlMaster = "\r\n\r\n                    SELECT \r\n\r\n                        salescode, billno, billdate, invoiceno, invoicedate, customercode, \r\n\r\n                        grossamount, discountamount, taxamount, netamount, paymentmode, \r\n\r\n                        paymentstatus, currencycode, isactive, deleted, remarks, createddate, \r\n\r\n                        modifieddate, usercode, tenantcode, branchcode, companycode, ordercode, \r\n\r\n                        salestype, warehousecode, warehousefield, patientid, patientname, address, consultant, bh_code\r\n\r\n                    FROM sales_master\r\n\r\n                    WHERE billno = @billNo AND tenantcode = @tenantCode AND COALESCE(deleted, false) = false";
			SalesMasterModel master = await db.QueryFirstOrDefaultAsync<SalesMasterModel>(sqlMaster, new { billNo, tenantCode });
			if (master == null)
			{
				return null;
			}
			DateTime? actualTxTime = null;
			if (master.createddate.HasValue && master.createddate.Value.TimeOfDay != TimeSpan.Zero)
			{
				actualTxTime = master.createddate.Value;
			}
			else if (master.modifieddate.HasValue && master.modifieddate.Value.TimeOfDay != TimeSpan.Zero)
			{
				actualTxTime = master.modifieddate.Value;
			}
			DateTime baseBillDt;
			if (master.billdate != default(DateTime))
			{
				baseBillDt = ((!(master.billdate.TimeOfDay == new TimeSpan(18, 30, 0))) ? master.billdate.Date : master.billdate.Date.AddDays(1.0));
			}
			else
			{
				baseBillDt = master.invoicedate?.Date ?? actualTxTime?.Date ?? DateTime.Today;
			}
			if (actualTxTime.HasValue)
			{
				master.billdate = baseBillDt.Add(actualTxTime.Value.TimeOfDay);
			}
			else if (!(master.billdate != default(DateTime)) || !(master.billdate.TimeOfDay != TimeSpan.Zero) || !(master.billdate.TimeOfDay != new TimeSpan(18, 30, 0)))
			{
				master.billdate = baseBillDt;
			}
			using (IDbConnection mainDb2 = new NpgsqlConnection(_conn))
			{
				string resolvedDoctor = null;
				if (!string.IsNullOrWhiteSpace(master.consultant) && int.TryParse(master.consultant.Trim(), out var docDcode) && docDcode > 0)
				{
					resolvedDoctor = await mainDb2.QueryFirstOrDefaultAsync<string>("\r\n                            SELECT name \r\n                            FROM doctor_master \r\n                            WHERE dcode = @docDcode AND (tenant_code = @tenantCode OR tenant_code IS NULL) AND COALESCE(deleted, false) = false \r\n                            LIMIT 1", new { docDcode, tenantCode });
				}
				if (string.IsNullOrWhiteSpace(resolvedDoctor) && (string.IsNullOrWhiteSpace(master.consultant) || master.consultant.Trim().Equals("SELF", StringComparison.OrdinalIgnoreCase) || int.TryParse(master.consultant.Trim(), out var _)))
				{
					string patId = master.patientid?.Trim();
					long? custCode = master.customercode;
					if (!string.IsNullOrWhiteSpace(patId) || custCode.HasValue)
					{
						string opSql = "\r\n                                SELECT dm.name\r\n                                FROM op_registration op\r\n                                JOIN doctor_master dm ON dm.dcode = op.dcode AND (dm.tenant_code = op.tenant_code OR dm.tenant_code IS NULL)\r\n                                WHERE (op.op_no = @patId OR op.op_id::text = @patId OR op.custid::text = @patId OR (@custCode IS NOT NULL AND op.custid = @custCode))\r\n                                  AND op.tenant_code = @tenantCode\r\n                                  AND COALESCE(op.isdeleted, false) = false\r\n                                ORDER BY op.created_at DESC\r\n                                LIMIT 1";
						resolvedDoctor = await mainDb2.QueryFirstOrDefaultAsync<string>(opSql, new
						{
							patId = (patId ?? ""),
							custCode = custCode,
							tenantCode = tenantCode
						});
						if (string.IsNullOrWhiteSpace(resolvedDoctor))
						{
							string ipSql = "\r\n                                    SELECT dm.name\r\n                                    FROM ip_registration ip\r\n                                    JOIN doctor_master dm ON dm.dcode = ip.dcode AND (dm.tenant_code = ip.tenant_code OR dm.tenant_code IS NULL)\r\n                                    WHERE (ip.ip_no = @patId OR ip.ip_id::text = @patId OR ip.custid::text = @patId OR (@custCode IS NOT NULL AND ip.custid = @custCode))\r\n                                      AND ip.tenant_code = @tenantCode\r\n                                      AND COALESCE(ip.isdeleted, false) = false\r\n                                    ORDER BY ip.admitdate DESC\r\n                                    LIMIT 1";
							resolvedDoctor = await mainDb2.QueryFirstOrDefaultAsync<string>(ipSql, new
							{
								patId = (patId ?? ""),
								custCode = custCode,
								tenantCode = tenantCode
							});
						}
					}
				}
				if (!string.IsNullOrWhiteSpace(resolvedDoctor))
				{
					master.consultant = resolvedDoctor;
				}
				try
				{
					int? branchCode = master.bh_code;
					if (!branchCode.HasValue && int.TryParse(master.branchcode, out var parsedBc))
					{
						branchCode = parsedBc;
					}
					string branchSql = "\r\n                            SELECT \r\n                                COALESCE(NULLIF(mobile, ''), NULLIF(phone, ''), '') AS mobile,\r\n                                name AS branch_name\r\n                            FROM mastertenant.branch_master\r\n                            WHERE tenant_code = @tenantCode \r\n                              AND (@branchCode IS NULL OR bh_code = @branchCode)\r\n                              AND COALESCE(deleted, false) = false\r\n                            ORDER BY CASE WHEN bh_code = @branchCode THEN 0 ELSE 1 END, bh_code\r\n                            LIMIT 1";
					dynamic branchInfo = await mainDb2.QueryFirstOrDefaultAsync<object>(branchSql, new { tenantCode, branchCode });
					if (branchInfo == null)
					{
						branchInfo = await mainDb2.QueryFirstOrDefaultAsync<object>("\r\n                                SELECT \r\n                                    COALESCE(NULLIF(mobile, ''), NULLIF(phone, ''), '') AS mobile,\r\n                                    name AS branch_name\r\n                                FROM public.branch_master\r\n                                WHERE tenant_code = @tenantCode \r\n                                  AND (@branchCode IS NULL OR bh_code = @branchCode)\r\n                                  AND COALESCE(deleted, false) = false\r\n                                ORDER BY CASE WHEN bh_code = @branchCode THEN 0 ELSE 1 END, bh_code\r\n                                LIMIT 1", new { tenantCode, branchCode });
					}
					string branchMobile = branchInfo?.mobile?.ToString();
					if (!string.IsNullOrWhiteSpace(branchMobile))
					{
						response.MobileNo = branchMobile.Trim();
					}
					string branchName = branchInfo?.branch_name?.ToString();
					if (!string.IsNullOrWhiteSpace(branchName) && string.IsNullOrWhiteSpace(response.BranchName))
					{
						response.BranchName = branchName.Trim();
					}
				}
				catch (Exception ex)
				{
					Console.WriteLine("Error resolving branch_master mobile: " + ex.Message);
				}
			}
			response.BillDetails = master;
			string sqlDetails = "\r\n                    SELECT \r\n                        sd.salesdetailcode, sd.salescode, sd.itemcode, sd.quantity, sd.freequantity, \r\n                        sd.uomcode, sd.rate, sd.discountpercentage, sd.discountamount, \r\n                        COALESCE(\r\n                            NULLIF(im.gstpercentage, 0),\r\n                            NULLIF(sd.taxpercentage, 0),\r\n                            (\r\n                                SELECT pd.taxpercentage \r\n                                FROM public.purchase_detail pd \r\n                                WHERE pd.itemcode = sd.itemcode \r\n                                  AND (pd.batchno = sd.batchno OR sd.batchno IS NULL OR sd.batchno = '')\r\n                                  AND COALESCE(pd.taxpercentage, 0) > 0 \r\n                                  AND (pd.tenantcode = sd.tenantcode OR pd.tenantcode IS NULL)\r\n                                ORDER BY pd.purchasedetailcode DESC \r\n                                LIMIT 1\r\n                            ),\r\n                            (\r\n                                SELECT pd.taxpercentage \r\n                                FROM public.purchase_detail pd \r\n                                WHERE pd.itemcode = sd.itemcode \r\n                                  AND COALESCE(pd.taxpercentage, 0) > 0 \r\n                                  AND (pd.tenantcode = sd.tenantcode OR pd.tenantcode IS NULL)\r\n                                ORDER BY pd.purchasedetailcode DESC \r\n                                LIMIT 1\r\n                            ),\r\n                            0\r\n                        ) AS taxpercentage,\r\n                        sd.taxamount, \r\n                        COALESCE(sd.amount, (sd.rate * sd.quantity) - COALESCE(sd.discountamount, 0), 0) AS amount, \r\n                        COALESCE(sd.totalamount, sd.amount, (sd.rate * sd.quantity) - COALESCE(sd.discountamount, 0), 0) AS totalamount, \r\n                        sd.batchno, sd.manufacturingdate, \r\n                        sd.expirydate, sd.warehousecode, sd.tenantcode, sd.soldqty, sd.returnedqty,\r\n                        im.itemname,\r\n                        COALESCE(NULLIF(TRIM(im.hsncode::text), '0'), '') AS hsncode\r\n                    FROM public.sales_detail sd\r\n                    LEFT JOIN public.item_master im \r\n                           ON im.itemcode = sd.itemcode \r\n                          AND (im.tenantcode = sd.tenantcode OR im.tenantcode IS NULL)\r\n                    WHERE sd.salescode = @SalesCode AND sd.tenantcode = @tenantCode\r\n                    ORDER BY sd.salesdetailcode ASC";
			List<SalesDetailModel> details = (await db.QueryAsync<SalesDetailModel>(sqlDetails, new
			{
				SalesCode = master.salescode,
				tenantCode = tenantCode
			})).ToList();
			foreach (SalesDetailModel item in details)
			{
				if (item.taxpercentage.GetValueOrDefault() > 0m)
				{
					decimal lineTotal;
					if (item.totalamount.GetValueOrDefault() > 0m)
					{
						lineTotal = item.totalamount.GetValueOrDefault();
					}
					else
					{
						lineTotal = ((item.amount.GetValueOrDefault() > 0m) ? item.amount.GetValueOrDefault() : (item.rate.GetValueOrDefault() * (item.quantity ?? 1m) - item.discountamount.GetValueOrDefault()));
					}
					decimal taxable = Math.Round(lineTotal / (1m + item.taxpercentage.GetValueOrDefault() / 100m), 2);
					item.taxamount = lineTotal - taxable;
				}
				else
				{
					item.taxamount = 0m;
				}
			}
			if (response.BillDetails != null && response.BillDetails.taxamount.GetValueOrDefault() <= 0m && details.Any((SalesDetailModel i) => i.taxamount.GetValueOrDefault() > 0m))
			{
				response.BillDetails.taxamount = details.Sum((SalesDetailModel i) => i.taxamount.GetValueOrDefault());
			}
			response.Items = details;
			try
			{
				long? whCode = null;
				if (long.TryParse(master.warehousecode, out var parsedWh))
				{
					whCode = parsedWh;
				}
				else if (response.Items != null && response.Items.Any((SalesDetailModel i) => i.warehousecode.HasValue))
				{
					whCode = response.Items.FirstOrDefault((SalesDetailModel i) => i.warehousecode.HasValue)?.warehousecode;
				}
				string whField = master.warehousefield?.Trim();
				string whSql = "\r\n                        SELECT gstno, druglicenseno \r\n                        FROM public.warehouse_master \r\n                        WHERE ((@whCode IS NOT NULL AND warehousecode = @whCode) \r\n                            OR (@whField IS NOT NULL AND (warehousecode::text = @whField OR LOWER(warehousename) = LOWER(@whField))))\r\n                          AND (tenantcode = @tenantCode OR tenantcode IS NULL)\r\n                          AND COALESCE(isdeleted, false) = false\r\n                        LIMIT 1";
				dynamic whRow = await db.QueryFirstOrDefaultAsync<object>(whSql, new { whCode, whField, tenantCode });
				if (whRow == null)
				{
					whRow = await db.QueryFirstOrDefaultAsync<object>("\r\n                            SELECT gstno, druglicenseno \r\n                            FROM public.warehouse_master \r\n                            WHERE tenantcode = @tenantCode \r\n                              AND COALESCE(isdeleted, false) = false \r\n                            ORDER BY warehousecode\r\n                            LIMIT 1", new { tenantCode });
				}
				if (whRow != null)
				{
					string warehouseGst = whRow.gstno?.ToString();
					string warehouseDl = whRow.druglicenseno?.ToString();
					if (!string.IsNullOrWhiteSpace(warehouseGst))
					{
						response.GSTNo = warehouseGst.Trim();
					}
					if (!string.IsNullOrWhiteSpace(warehouseDl))
					{
						response.druglicenseno = warehouseDl.Trim();
					}
				}
				if (tenantCode == "0033" && (whCode == 36 || (whField != null && (whField == "36" || whField.Contains("36") || whField.Contains("mani", StringComparison.OrdinalIgnoreCase))) || (response.Items != null && response.Items.Any((SalesDetailModel i) => i.warehousecode == 36))))
				{
					if (string.IsNullOrWhiteSpace(response.druglicenseno))
					{
						response.druglicenseno = "5202/MDU/20B/21B";
					}
					if (string.IsNullOrWhiteSpace(response.GSTNo))
					{
						response.GSTNo = "33ADEPV1391GIZJ";
					}
				}
				if (response.BillDetails != null)
				{
					response.BillDetails.druglicenseno = response.druglicenseno;
					if (!string.IsNullOrWhiteSpace(response.GSTNo) && string.IsNullOrWhiteSpace(response.BillDetails.GSTNo))
					{
						response.BillDetails.GSTNo = response.GSTNo;
					}
				}
			}
			catch (Exception ex2)
			{
				Console.WriteLine("Error resolving warehouse_master gstno & druglicenseno: " + ex2.Message);
			}
			string json = JsonSerializer.Serialize(response);
			StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
			HttpResponseMessage apiResponse = await client.PostAsync("/api/Statement/GetPharmacyBill", content);
			apiResponse.EnsureSuccessStatusCode();
			return await apiResponse.Content.ReadAsStringAsync();
		}
		catch (Exception ex3)
		{
			Exception ex4 = ex3;
			Exception ex5 = ex4;
			Console.WriteLine("Error in ReportClass.GetPharmacyBillAsync: " + ex5.Message);
			throw;
		}
	}

	private static byte[] GenerateBarcodePng(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return GenerateBlankPng();
		}
		try
		{
			List<int> list = new List<int>();
			AppendBarPattern(list, Code128Special[0]);
			int num = 104;
			for (int i = 0; i < text.Length; i++)
			{
				int num2 = text[i] - 32;
				if (num2 < 0 || num2 >= Code128BEncoding.Length)
				{
					num2 = 0;
				}
				num += num2 * (i + 1);
				AppendBarPattern(list, Code128BEncoding[num2]);
			}
			int num3 = Math.Abs(num % 103);
			if (num3 >= Code128BEncoding.Length)
			{
				num3 = 0;
			}
			AppendBarPattern(list, Code128BEncoding[num3]);
			AppendBarPattern(list, Code128Special[1]);
			int num4 = list.Sum() * 3;
			int width = Math.Max(num4 + 28, 100);
			using SKBitmap bitmap = new SKBitmap(width, 80);
			using SKCanvas sKCanvas = new SKCanvas(bitmap);
			sKCanvas.Clear(SKColors.White);
			using SKPaint paint = new SKPaint
			{
				Color = SKColors.Black,
				IsAntialias = false
			};
			int num5 = 14;
			for (int j = 0; j < list.Count; j++)
			{
				int num6 = list[j] * 3;
				if (j % 2 == 0)
				{
					sKCanvas.DrawRect(num5, 0f, num6, 80f, paint);
				}
				num5 += num6;
			}
			using SKImage sKImage = SKImage.FromBitmap(bitmap);
			using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Png, 100);
			return sKData?.ToArray() ?? GenerateBlankPng();
		}
		catch (Exception ex)
		{
			Console.WriteLine("[GenerateBarcodePng] Error generating barcode for '" + text + "': " + ex.Message);
			return GenerateBlankPng();
		}
	}

	private static void AppendBarPattern(List<int> bars, int pattern)
	{
		string text = pattern.ToString();
		string text2 = text;
		string text3 = text2;
		foreach (char c in text3)
		{
			bars.Add(c - 48);
		}
	}

	private static byte[] GenerateBlankPng()
	{
		using SKBitmap bitmap = new SKBitmap(1, 1);
		using SKImage sKImage = SKImage.FromBitmap(bitmap);
		using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Png, 100);
		return sKData.ToArray();
	}

	public Task<string?> GetGstBillPDF(DateTime fromdate, DateTime todate, string tenant_code, string? billtype = "all", long? warehousecode = null, string? warehousefield = null)
	{
		return GenerateGstReportAsync(fromdate, todate, tenant_code, billtype, warehousecode, summaryOnly: false, "/api/GstReport/getgstbill", warehousefield);
	}

	public Task<string?> GetGstSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string? billtype = "all", long? warehousecode = null, string? warehousefield = null)
	{
		return GenerateGstReportAsync(fromdate, todate, tenant_code, billtype, warehousecode, summaryOnly: true, "/api/GstReport/getgstsummary", warehousefield);
	}

	private async Task<string?> GenerateGstReportAsync(DateTime fromdate, DateTime todate, string tenant_code, string? billtype, long? warehousecode, bool summaryOnly, string endpoint, string? warehousefield = null)
	{
		try
		{
			string inventoryConn = _config.GetConnectionString("inventory_conn");
			List<GstDetailRow> inwardRows = new List<GstDetailRow>();
			List<GstDetailRow> outwardRows = new List<GstDetailRow>();
			List<GstDetailRow> salesReturnRows = new List<GstDetailRow>();
			string btype = (billtype ?? "all").ToLower().Trim();
			string whFilter;
			if (string.IsNullOrWhiteSpace(warehousefield))
			{
				whFilter = ((warehousecode.HasValue && warehousecode.Value > 0) ? warehousecode.Value.ToString() : null);
			}
			else
			{
				whFilter = warehousefield.Trim();
			}
			string warehouseName = null;
			if (!string.IsNullOrWhiteSpace(whFilter))
			{
				using IDbConnection dbWh = new NpgsqlConnection(inventoryConn);
				warehouseName = (await dbWh.QueryFirstOrDefaultAsync<string>("SELECT warehousename FROM public.warehouse_master WHERE warehousecode::text = @whFilter OR LOWER(TRIM(warehousename)) = LOWER(@whFilter) LIMIT 1", new { whFilter })) ?? whFilter;
			}
			if (btype == "inward" || btype == "all" || btype == "both")
			{
				using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);
				string sqlPurchase = "\r\n\r\n                    WITH purchase_returns AS (\r\n\r\n                        SELECT purchasedetailcode,\r\n\r\n                               SUM(COALESCE(amount, returnqty * rate, 0)) AS returnedamount\r\n\r\n                        FROM public.purchase_return_master\r\n\r\n                        WHERE COALESCE(deleted, false) = false\r\n\r\n                          AND tenantcode = @tenant_code\r\n\r\n                        GROUP BY purchasedetailcode\r\n\r\n                    )\r\n\r\n                    SELECT\r\n\r\n                        COALESCE(NULLIF(pm.billno, ''), NULLIF(pm.invoiceno, ''), 'BILL') AS BillNo,\r\n\r\n                        COALESCE(pm.billdate, pm.createddate) AS BillDate,\r\n\r\n                        COALESCE(vm.vendorname, 'Supplier') AS VendorName,\r\n\r\n                        COALESCE(vm.gstnumber, '') AS GstNo,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(pd.taxpercentage, 0),\r\n\r\n                            NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0),\r\n\r\n                            NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0),\r\n\r\n                            NULLIF(im.gstpercentage, 0),\r\n\r\n                            0\r\n\r\n                        ) AS GstPercentage,\r\n\r\n                        GREATEST(\r\n\r\n                            COALESCE(pd.amount, (pd.rate * pd.quantity) - COALESCE(pd.discountamount, 0), 0)\r\n\r\n                            - COALESCE(pr.returnedamount, 0),\r\n\r\n                            0\r\n\r\n                        ) AS TaxableValue,\r\n\r\n                        (GREATEST(\r\n\r\n                            COALESCE(pd.amount, (pd.rate * pd.quantity) - COALESCE(pd.discountamount, 0), 0)\r\n\r\n                            - COALESCE(pr.returnedamount, 0), 0\r\n\r\n                        ) * (COALESCE(\r\n\r\n                            NULLIF(pd.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0)) / 2.0 AS CgstAmount,\r\n\r\n                        (GREATEST(\r\n\r\n                            COALESCE(pd.amount, (pd.rate * pd.quantity) - COALESCE(pd.discountamount, 0), 0)\r\n\r\n                            - COALESCE(pr.returnedamount, 0), 0\r\n\r\n                        ) * (COALESCE(\r\n\r\n                            NULLIF(pd.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0)) / 2.0 AS SgstAmount,\r\n\r\n                        GREATEST(\r\n\r\n                            COALESCE(pd.amount, (pd.rate * pd.quantity) - COALESCE(pd.discountamount, 0), 0)\r\n\r\n                            - COALESCE(pr.returnedamount, 0), 0\r\n\r\n                        ) * (COALESCE(\r\n\r\n                            NULLIF(pd.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0) AS TotalTax,\r\n\r\n                        GREATEST(\r\n\r\n                            COALESCE(pd.amount, (pd.rate * pd.quantity) - COALESCE(pd.discountamount, 0), 0)\r\n\r\n                            - COALESCE(pr.returnedamount, 0), 0\r\n\r\n                        ) * (1.0 + (COALESCE(\r\n\r\n                            NULLIF(pd.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0)) AS NettTotal\r\n\r\n                    FROM public.purchase_master pm\r\n\r\n                    INNER JOIN public.purchase_detail pd\r\n\r\n                            ON pd.purchasecode = pm.purchasecode AND pd.tenantcode = pm.tenantcode\r\n\r\n                    LEFT JOIN purchase_returns pr\r\n\r\n                           ON pr.purchasedetailcode = pd.purchasedetailcode\r\n\r\n                    LEFT JOIN public.item_master im\r\n\r\n                           ON im.itemcode = pd.itemcode AND im.tenantcode = pd.tenantcode\r\n\r\n                          AND COALESCE(im.deleted, false) = false\r\n\r\n                    LEFT JOIN public.ledger_group_master lgm\r\n\r\n                           ON lgm.ledgergroupcode = im.ledgergroupcode AND lgm.tenantcode = im.tenantcode\r\n\r\n                          AND COALESCE(lgm.deleted, false) = false\r\n\r\n                    LEFT JOIN public.ledger_type_master ltm\r\n\r\n                           ON ltm.ledgertypecode = lgm.ledgertypecode AND ltm.tenantcode = lgm.tenantcode\r\n\r\n                          AND COALESCE(ltm.deleted, false) = false\r\n\r\n                    LEFT JOIN public.ledger_master lm\r\n\r\n                           ON lm.ledgercode = im.taxcode AND lm.tenantcode = im.tenantcode\r\n\r\n                          AND COALESCE(lm.deleted, false) = false\r\n\r\n                    LEFT JOIN public.vendor_master vm\r\n\r\n                           ON vm.vendorcode = pm.vendorcode AND vm.tenantcode = pm.tenantcode\r\n\r\n                    WHERE COALESCE(pm.deleted, false) = false\r\n\r\n                      AND pm.tenantcode = @tenant_code\r\n\r\n                      AND pm.billdate >= @fromdate\r\n\r\n                      AND pm.billdate < @todate + INTERVAL '1 day'\r\n\r\n                      AND (@warehousecode IS NULL OR @warehousecode = 0 OR pd.warehousecode = @warehousecode)\r\n\r\n                    ORDER BY pm.billdate DESC, pm.billno ASC";
				List<GstDetailRow> purchaseRows = (await dbInv.QueryAsync<GstDetailRow>(sqlPurchase, new { fromdate, todate, tenant_code, warehousecode })).ToList();
				string sqlPurchaseEntry = "\r\n\r\n                    SELECT\r\n\r\n                        COALESCE(NULLIF(pem.billno, ''), NULLIF(pem.invoiceno, ''), NULLIF(pem.grnno, ''), 'BILL') AS BillNo,\r\n\r\n                        COALESCE(pem.billdate, pem.grndate, pem.createddate) AS BillDate,\r\n\r\n                        COALESCE(vm.vendorname, 'Supplier') AS VendorName,\r\n\r\n                        COALESCE(vm.gstnumber, '') AS GstNo,\r\n\r\n                        COALESCE(\r\n\r\n                            NULLIF(ped.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) AS GstPercentage,\r\n\r\n                        COALESCE(ped.amount, (ped.rate * ped.quantity) - COALESCE(ped.discountamount, 0), 0) AS TaxableValue,\r\n\r\n                        (COALESCE(ped.amount, (ped.rate * ped.quantity) - COALESCE(ped.discountamount, 0), 0) *\r\n\r\n                        (COALESCE(\r\n\r\n                            NULLIF(ped.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0)) / 2.0 AS CgstAmount,\r\n\r\n                        (COALESCE(ped.amount, (ped.rate * ped.quantity) - COALESCE(ped.discountamount, 0), 0) *\r\n\r\n                        (COALESCE(\r\n\r\n                            NULLIF(ped.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0)) / 2.0 AS SgstAmount,\r\n\r\n                        COALESCE(ped.amount, (ped.rate * ped.quantity) - COALESCE(ped.discountamount, 0), 0) *\r\n\r\n                        (COALESCE(\r\n\r\n                            NULLIF(ped.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0) AS TotalTax,\r\n\r\n                        COALESCE(ped.amount, (ped.rate * ped.quantity) - COALESCE(ped.discountamount, 0), 0) *\r\n\r\n                        (1.0 + (COALESCE(\r\n\r\n                            NULLIF(ped.taxpercentage, 0), NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n\r\n                            NULLIF(ltm.igstpercentage, 0), NULLIF(lm.gstpercentage, 0),\r\n\r\n                            NULLIF(lm.taxpercentage, 0), NULLIF(im.gstpercentage, 0), 0\r\n\r\n                        ) / 100.0)) AS NettTotal\r\n\r\n                    FROM public.purchase_entry_master pem\r\n\r\n                    INNER JOIN public.purchase_entry_detail ped\r\n\r\n                            ON ped.purchaseentrycode = pem.purchaseentrycode AND ped.tenantcode = pem.tenantcode\r\n\r\n                    LEFT JOIN public.purchase_master pm2\r\n\r\n                           ON pm2.grncode = pem.purchaseentrycode AND pm2.tenantcode = pem.tenantcode\r\n\r\n                          AND COALESCE(pm2.deleted, false) = false\r\n\r\n                    LEFT JOIN public.item_master im\r\n\r\n                           ON im.itemcode = ped.itemcode AND im.tenantcode = ped.tenantcode\r\n\r\n                          AND COALESCE(im.deleted, false) = false\r\n\r\n                    LEFT JOIN public.ledger_group_master lgm\r\n\r\n                           ON lgm.ledgergroupcode = im.ledgergroupcode AND lgm.tenantcode = im.tenantcode\r\n\r\n                          AND COALESCE(lgm.deleted, false) = false\r\n\r\n                    LEFT JOIN public.ledger_type_master ltm\r\n\r\n                           ON ltm.ledgertypecode = lgm.ledgertypecode AND ltm.tenantcode = lgm.tenantcode\r\n\r\n                          AND COALESCE(ltm.deleted, false) = false\r\n\r\n                    LEFT JOIN public.ledger_master lm\r\n\r\n                           ON lm.ledgercode = im.taxcode AND lm.tenantcode = im.tenantcode\r\n\r\n                          AND COALESCE(lm.deleted, false) = false\r\n\r\n                    LEFT JOIN public.vendor_master vm\r\n\r\n                           ON vm.vendorcode = pem.vendorcode AND vm.tenantcode = pem.tenantcode\r\n\r\n                    WHERE COALESCE(pem.deleted, false) = false\r\n\r\n                      AND pem.tenantcode = @tenant_code\r\n\r\n                      AND pm2.purchasecode IS NULL\r\n\r\n                      AND (NULLIF(pem.billno, '') IS NOT NULL OR NULLIF(pem.invoiceno, '') IS NOT NULL)\r\n\r\n                      AND COALESCE(pem.billdate, pem.grndate) >= @fromdate\r\n\r\n                      AND COALESCE(pem.billdate, pem.grndate) < @todate + INTERVAL '1 day'\r\n\r\n                      AND (@warehousecode IS NULL OR @warehousecode = 0 OR ped.warehousecode = @warehousecode)\r\n\r\n                    ORDER BY BillDate DESC";
				List<GstDetailRow> purchaseEntryRows = (await dbInv.QueryAsync<GstDetailRow>(sqlPurchaseEntry, new { fromdate, todate, tenant_code, warehousecode })).ToList();
				inwardRows = purchaseRows.Concat(purchaseEntryRows).ToList();
			}
			if (btype == "outward" || btype == "all" || btype == "both")
			{
				using IDbConnection dbInv2 = new NpgsqlConnection(inventoryConn);
				string salesWarehouseFilter = (summaryOnly ? "AND (@whFilter::text IS NULL OR LOWER(TRIM(COALESCE(sm.warehousefield::text, ''))) = LOWER(@whFilter::text))" : "AND (@whFilter::text IS NULL OR LOWER(TRIM(COALESCE(sm.warehousefield::text, ''))) = LOWER(@whFilter::text) OR sm.warehousecode::text = @whFilter::text OR sd.warehousecode::text = @whFilter::text)");
				string sqlSalesDetails = "\r\nWITH slabs(r) AS (\r\n    VALUES (0::numeric),(0.25),(3),(5),(12),(18),(28)\r\n),\r\nline AS (\r\n    SELECT\r\n        sm.salescode                                                       AS RecordId,\r\n        COALESCE(NULLIF(sm.billno, ''), NULLIF(sm.invoiceno, ''), 'BILL') AS BillNo,\r\n        COALESCE(sm.billdate, sm.createddate)                              AS BillDate,\r\n        COALESCE(NULLIF(sm.patientname, ''), 'Customer')                   AS VendorName,\r\n        ''                                                                 AS GstNo,\r\n        COALESCE(sd.discountamount, 0)                                     AS DiscountAmount,\r\n        COALESCE(sm.discountamount, 0)                                     AS MasterDiscountAmount,\r\n        COALESCE(sd.amount,\r\n                 (COALESCE(sd.rate, 0) * COALESCE(sd.quantity, 0)) - COALESCE(sd.discountamount, 0),\r\n                 0)::numeric                                               AS LineAmt,\r\n        COALESCE(sd.taxamount, 0)::numeric                                 AS TaxAmt,\r\n        COALESCE(im.gstpercentage, 0)::numeric                             AS ItemGst,\r\n        COALESCE(\r\n            NULLIF(sd.taxpercentage, 0),\r\n            NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n            NULLIF(ltm.igstpercentage, 0),\r\n            NULLIF(lm.gstpercentage, 0),\r\n            NULLIF(lm.taxpercentage, 0),\r\n            0)::numeric                                                    AS FallbackGst\r\n    FROM public.sales_master sm\r\n    INNER JOIN public.sales_detail sd\r\n            ON sd.salescode = sm.salescode AND sd.tenantcode = sm.tenantcode\r\n    LEFT JOIN public.item_master im\r\n           ON im.itemcode = sd.itemcode AND im.tenantcode = sd.tenantcode\r\n          AND COALESCE(im.deleted, false) = false\r\n    LEFT JOIN public.ledger_group_master lgm\r\n           ON lgm.ledgergroupcode = im.ledgergroupcode AND lgm.tenantcode = im.tenantcode\r\n          AND COALESCE(lgm.deleted, false) = false\r\n    LEFT JOIN public.ledger_type_master ltm\r\n           ON ltm.ledgertypecode = lgm.ledgertypecode AND ltm.tenantcode = lgm.tenantcode\r\n          AND COALESCE(ltm.deleted, false) = false\r\n    LEFT JOIN public.ledger_master lm\r\n           ON lm.ledgercode = im.taxcode AND lm.tenantcode = im.tenantcode\r\n          AND COALESCE(lm.deleted, false) = false\r\n    WHERE COALESCE(sm.deleted, false) = false\r\n      AND sm.tenantcode = @tenant_code\r\n      AND sm.billdate >= @fromdate\r\n      AND sm.billdate <  @todate + INTERVAL '1 day'\r\n      " + salesWarehouseFilter + "\r\n),\r\nmatched AS (\r\n    SELECT l.*, m.r AS MatchedRate, m.basis AS Basis\r\n    FROM line l\r\n    LEFT JOIN LATERAL (\r\n        SELECT x.r, x.basis\r\n        FROM (\r\n            SELECT k.r, k.pri, 'E' AS basis,\r\n                   ABS(l.TaxAmt - l.LineAmt * k.r / 100.0) AS diff\r\n            FROM (SELECT l.ItemGst AS r, 0 AS pri WHERE l.ItemGst > 0\r\n                  UNION ALL SELECT s.r, 1 FROM slabs s) k\r\n            UNION ALL\r\n            SELECT k.r, k.pri, 'I',\r\n                   ABS(l.TaxAmt - (l.LineAmt - l.LineAmt / (1 + k.r / 100.0)))\r\n            FROM (SELECT l.ItemGst AS r, 0 AS pri WHERE l.ItemGst > 0\r\n                  UNION ALL SELECT s.r, 1 FROM slabs s) k\r\n        ) x\r\n        WHERE l.TaxAmt > 0 AND l.LineAmt > 0 AND x.diff <= GREATEST(l.LineAmt * 0.02, 1.0)\r\n        ORDER BY (CASE WHEN x.diff <= 0.05 THEN 0 ELSE 1 END), x.pri, x.diff, x.basis DESC\r\n        LIMIT 1\r\n    ) m ON true\r\n),\r\nbase AS (\r\n    SELECT\r\n        RecordId, BillNo, BillDate, VendorName, GstNo, DiscountAmount, MasterDiscountAmount,\r\n        CASE\r\n            WHEN TaxAmt > 0 THEN COALESCE(MatchedRate, NULLIF(ItemGst, 0), FallbackGst)\r\n            ELSE 0\r\n        END                                                                AS GstPercentage,\r\n        CASE\r\n            WHEN TaxAmt > 0 AND Basis = 'I' THEN GREATEST(LineAmt - TaxAmt, 0)\r\n            ELSE LineAmt\r\n        END                                                                AS TaxableValue,\r\n        TaxAmt\r\n    FROM matched\r\n)\r\nSELECT\r\n    RecordId, BillNo, BillDate, VendorName, GstNo, GstPercentage,\r\n    ROUND(DiscountAmount, 2)                                       AS DiscountAmount,\r\n    ROUND(MasterDiscountAmount, 2)                                 AS MasterDiscountAmount,\r\n    ROUND(TaxableValue, 2)                                         AS TaxableValue,\r\n    ROUND(TaxAmt / 2.0, 2)                                         AS CgstAmount,\r\n    ROUND(TaxAmt, 2) - ROUND(TaxAmt / 2.0, 2)                      AS SgstAmount,\r\n    ROUND(TaxAmt, 2)                                               AS TotalTax,\r\n    ROUND(TaxableValue + TaxAmt, 2)                                AS NettTotal\r\nFROM base\r\nORDER BY BillDate DESC, BillNo ASC";
				try
				{
					outwardRows = (await dbInv2.QueryAsync<GstDetailRow>(sqlSalesDetails, new { fromdate, todate, tenant_code, warehousecode, whFilter })).ToList();
				}
				catch (Exception ex)
				{
					Console.WriteLine("Sales GST query failed: " + ex.Message);
					throw;
				}
				string sqlSalesReturnDetails = "\r\n    WITH ret_base AS (\r\n        SELECT\r\n            srm.salesreturncode                                                AS RecordId,\r\n            srm.salesreturncode::text                                          AS BillNo,\r\n            srm.createddate                                                    AS BillDate,\r\n            COALESCE(NULLIF(sm.patientname, ''), 'Customer')                   AS VendorName,\r\n            ''                                                                 AS GstNo,\r\n            COALESCE(srm.discountamount, 0)                                    AS DiscountAmount,\r\n            COALESCE(srm.billdiscountamount, 0)                                AS MasterDiscountAmount,\r\n            COALESCE(\r\n                srm.amount,\r\n                (COALESCE(srm.rate, 0) * COALESCE(srm.totalqty, srm.returnqty, 0)) - COALESCE(srm.discountamount, 0),\r\n                0\r\n            )                                                                  AS TaxableValue,\r\n            COALESCE(\r\n                NULLIF(im.gstpercentage, 0),\r\n                NULLIF(ltm.cgstpercentage + ltm.sgstpercentage, 0),\r\n                NULLIF(ltm.igstpercentage, 0),\r\n                NULLIF(lm.gstpercentage, 0),\r\n                NULLIF(lm.taxpercentage, 0),\r\n                NULLIF(sd.taxpercentage, 0),\r\n                0\r\n            )                                                                  AS GstPercentage\r\n        FROM public.sales_return_master srm\r\n        LEFT JOIN public.sales_detail sd\r\n               ON sd.salesdetailcode = srm.salesdetailcode AND sd.tenantcode = srm.tenantcode\r\n        LEFT JOIN public.sales_master sm\r\n               ON sm.salescode = srm.salescode AND sm.tenantcode = srm.tenantcode\r\n        LEFT JOIN public.item_master im\r\n               ON im.itemcode = srm.itemcode AND im.tenantcode = srm.tenantcode\r\n              AND COALESCE(im.deleted, false) = false\r\n        LEFT JOIN public.ledger_group_master lgm\r\n               ON lgm.ledgergroupcode = im.ledgergroupcode AND lgm.tenantcode = im.tenantcode\r\n              AND COALESCE(lgm.deleted, false) = false\r\n        LEFT JOIN public.ledger_type_master ltm\r\n               ON ltm.ledgertypecode = lgm.ledgertypecode AND ltm.tenantcode = lgm.tenantcode\r\n              AND COALESCE(ltm.deleted, false) = false\r\n        LEFT JOIN public.ledger_master lm\r\n               ON lm.ledgercode = im.taxcode AND lm.tenantcode = im.tenantcode\r\n              AND COALESCE(lm.deleted, false) = false\r\n        WHERE COALESCE(srm.deleted, false) = false\r\n          AND srm.tenantcode = @tenant_code\r\n          AND srm.createddate >= @fromdate\r\n          AND srm.createddate <  @todate + INTERVAL '1 day'\r\n          AND (@whFilter::text IS NULL OR LOWER(TRIM(COALESCE(NULLIF(TRIM(sm.warehousefield::text), ''), srm.warehousecode::text, ''))) = LOWER(@whFilter::text))\r\n    )\r\n    SELECT\r\n        RecordId, BillNo, BillDate, VendorName, GstNo, GstPercentage,\r\n        ROUND(DiscountAmount, 2)                                       AS DiscountAmount,\r\n        ROUND(MasterDiscountAmount, 2)                                 AS MasterDiscountAmount,\r\n        ROUND(TaxableValue, 2)                                         AS TaxableValue,\r\n        ROUND(TaxableValue * GstPercentage / 200.0, 2)                 AS CgstAmount,\r\n        ROUND(TaxableValue * GstPercentage / 200.0, 2)                 AS SgstAmount,\r\n        ROUND(TaxableValue * GstPercentage / 100.0, 2)                 AS TotalTax,\r\n        ROUND(TaxableValue * (1.0 + GstPercentage / 100.0), 2)         AS NettTotal\r\n    FROM ret_base\r\n    ORDER BY BillDate DESC, BillNo ASC";
				salesReturnRows = (await dbInv2.QueryAsync<GstDetailRow>(sqlSalesReturnDetails, new { fromdate, todate, tenant_code, warehousecode, whFilter })).ToList();
			}
			List<GstSummaryRow> inwardSummaryRows = (from d in inwardRows
				group d by d.GstPercentage into g
				select new GstSummaryRow
				{
					GstPercentage = g.Key,
					TaxableValue = g.Sum((GstDetailRow x) => x.TaxableValue),
					CgstAmount = g.Sum((GstDetailRow x) => x.CgstAmount),
					SgstAmount = g.Sum((GstDetailRow x) => x.SgstAmount),
					TotalTax = g.Sum((GstDetailRow x) => x.TotalTax),
					NettTotal = g.Sum((GstDetailRow x) => x.NettTotal)
				} into s
				orderby s.GstPercentage
				select s).ToList();
			List<GstSummaryRow> outwardSummaryRows = (from d in outwardRows
				group d by d.GstPercentage into g
				select new GstSummaryRow
				{
					GstPercentage = g.Key,
					TaxableValue = g.Sum((GstDetailRow x) => x.TaxableValue),
					CgstAmount = g.Sum((GstDetailRow x) => x.CgstAmount),
					SgstAmount = g.Sum((GstDetailRow x) => x.SgstAmount),
					TotalTax = g.Sum((GstDetailRow x) => x.TotalTax),
					NettTotal = g.Sum((GstDetailRow x) => x.NettTotal)
				} into s
				orderby s.GstPercentage
				select s).ToList();
			string text = btype;
			List<GstDetailRow> list;
			if (text == "inward")
			{
				list = inwardRows;
			}
			else
			{
				list = ((!(text == "outward")) ? inwardRows.Concat(outwardRows).ToList() : outwardRows);
			}
			List<GstDetailRow> combinedRows = list;
			int snoSeq = 1;
			foreach (GstDetailRow item in combinedRows)
			{
				item.SNo = snoSeq++;
			}
			List<GstSummaryRow> summaryRows = (from d in combinedRows
				group d by d.GstPercentage into g
				select new GstSummaryRow
				{
					GstPercentage = g.Key,
					TaxableValue = g.Sum((GstDetailRow x) => x.TaxableValue),
					CgstAmount = g.Sum((GstDetailRow x) => x.CgstAmount),
					SgstAmount = g.Sum((GstDetailRow x) => x.SgstAmount),
					TotalTax = g.Sum((GstDetailRow x) => x.TotalTax),
					NettTotal = g.Sum((GstDetailRow x) => x.NettTotal)
				} into s
				orderby s.GstPercentage
				select s).ToList();
			List<GstDateSummaryRow> dateSummaryRows = GroupByDate(combinedRows);
			List<GstDateSummaryRow> inwardDateSummaryRows = GroupByDate(inwardRows);
			List<GstDateSummaryRow> outwardDateSummaryRows = GroupByDate(outwardRows);
			List<GstDailySummaryRow> dailySummaryRows = BuildDailySummary(combinedRows);
			List<GstDailySummaryRow> inwardDailySummaryRows = BuildDailySummary(inwardRows);
			List<GstDailySummaryRow> outwardDailySummaryRows = BuildDailySummary(outwardRows);
			List<GstDailySummaryRow> salesReturnDailySummaryRows = BuildDailySummary(salesReturnRows);
			string compName = null;
			string compAddr = null;
			string compPhone = null;
			string compEmail = null;
			byte[] logoImage = null;
			using (IDbConnection db = new NpgsqlConnection(_conn))
			{
				IDictionary<string, object> cDict = (await db.QueryFirstOrDefaultAsync<object>("SELECT * FROM mastertenant.tenants WHERE tenant_code = @tenant_code LIMIT 1", new { tenant_code })) as IDictionary<string, object>;
				if (cDict != null)
				{
					compName = GetCompVal(new string[3] { "legal_name", "tenant_name", "company_name" });
					compAddr = GetCompVal(new string[1] { "address_line1" });
					compPhone = GetCompVal(new string[3] { "contact_number", "phone", "mobile" });
					compEmail = GetCompVal(new string[2] { "contact_email", "email" });
					string logoUrl = GetCompVal(new string[1] { "logo_url" });
					if (!string.IsNullOrEmpty(logoUrl))
					{
						try
						{
							(byte[] Data, string ContentType, string FileName)? logoRes = await _s3Service.DownloadAsync(logoUrl);
							if (logoRes.HasValue)
							{
								logoImage = logoRes.Value.Data;
							}
						}
						catch
						{
						}
					}
				}
				string GetCompVal(params string[] keys)
				{
					foreach (string key in keys)
					{
						if (cDict.TryGetValue(key, out object value) && value != null)
						{
							string text3 = value.ToString()?.Trim();
							if (!string.IsNullOrEmpty(text3))
							{
								return text3;
							}
						}
					}
					return string.Empty;
				}
			}
			string text2 = btype;
			if (text2 == "inward")
			{
				text = "GST Inward Returns Report";
			}
			else
			{
				text = ((!(text2 == "outward")) ? "GST Return Summary Report" : "GST Outward Returns Report");
			}
			string title = text;
			GstReportRequestPayload payload = new GstReportRequestPayload
			{
				summary_only = summaryOnly,
				summary = summaryRows,
				inward_summary = inwardSummaryRows,
				outward_summary = outwardSummaryRows,
				date_summary = dateSummaryRows,
				inward_date_summary = inwardDateSummaryRows,
				outward_date_summary = outwardDateSummaryRows,
				daily_summary = dailySummaryRows,
				inward_daily_summary = inwardDailySummaryRows,
				outward_daily_summary = outwardDailySummaryRows,
				sales_return_daily_summary = salesReturnDailySummaryRows,
				details = (summaryOnly ? new List<GstDetailRow>() : combinedRows),
				LogoImage = logoImage,
				BranchName = warehouseName,
				CompanyName = compName,
				CompanyAddress = compAddr,
				CompanyContactNo = compPhone,
				CompanyEmail = compEmail,
				fromdate = fromdate,
				todate = todate,
				billtype = btype,
				reporttype = title
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			string json = JsonSerializer.Serialize(payload);
			StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
			HttpResponseMessage response = await client.PostAsync(endpoint, content);
			if (response.StatusCode == System.Net.HttpStatusCode.NotFound && !string.Equals(endpoint, "/api/GstReport/getgstbill", StringComparison.OrdinalIgnoreCase))
			{
				using StringContent fallbackContent = new StringContent(json, Encoding.UTF8, "application/json");
				response = await client.PostAsync("/api/GstReport/getgstbill", fallbackContent);
			}
			if (!response.IsSuccessStatusCode)
			{
				string error = await response.Content.ReadAsStringAsync();
				throw new Exception($"Report server error {response.StatusCode}: {error}");
			}
			return await response.Content.ReadAsStringAsync();
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Exception ex4 = ex3;
			Console.WriteLine("Error in ReportClass.GetGstBillPDF: " + ex4.Message);
			throw;
		}
		static List<GstDailySummaryRow> BuildDailySummary(IEnumerable<GstDetailRow> rows)
		{
			int dailySno = 1;
			return (from d in rows
				group d by d.BillDate.Date into g
				orderby g.Key
				select g).Select((IGrouping<DateTime, GstDetailRow> g) =>
			{
				var source = (from x in g
					group x by new { x.RecordId, x.BillNo } into b
					orderby b.Min((GstDetailRow x) => x.BillDate), b.Key.RecordId
					select b).ThenBy(b => b.Key.BillNo, StringComparer.OrdinalIgnoreCase).ToList();
				string invoiceStartNo = source.FirstOrDefault()?.Key.BillNo ?? string.Empty;
				string invoiceEndNo = source.LastOrDefault()?.Key.BillNo ?? string.Empty;
				decimal discountAmount = source.Sum(b => Math.Max(b.First().MasterDiscountAmount, b.Sum((GstDetailRow x) => x.DiscountAmount)));
				List<GstDetailRow> source2 = g.Where((GstDetailRow x) => Math.Round(x.GstPercentage, 2) == 5m).ToList();
				List<GstDetailRow> source3 = g.Where((GstDetailRow x) => Math.Round(x.GstPercentage, 2) == 18m).ToList();
				decimal num = source2.Sum((GstDetailRow x) => x.TotalTax);
				decimal num2 = Math.Round(num / 2m, 2, MidpointRounding.AwayFromZero);
				decimal value = num - num2;
				decimal num3 = source3.Sum((GstDetailRow x) => x.TotalTax);
				decimal num4 = Math.Round(num3 / 2m, 2, MidpointRounding.AwayFromZero);
				decimal value2 = num3 - num4;
				return new GstDailySummaryRow
				{
					SNo = dailySno++,
					Date = g.Key,
					InvoiceStartNo = invoiceStartNo,
					InvoiceEndNo = invoiceEndNo,
					TotalAmountInclGst = g.Sum((GstDetailRow x) => x.NettTotal),
					DiscountAmount = discountAmount,
					Gst5Amount = num,
					Gst5SalesAmount = source2.Sum((GstDetailRow x) => x.TaxableValue),
					Cgst25Amount = num2,
					Sgst25Amount = value,
					Gst18Amount = num3,
					Gst18SalesAmount = source3.Sum((GstDetailRow x) => x.TaxableValue),
					Cgst9Amount = num4,
					Sgst9Amount = value2
				};
			}).ToList();
		}
		static List<GstDateSummaryRow> GroupByDate(IEnumerable<GstDetailRow> rows)
		{
			return (from d in rows
				group d by new
				{
					d.BillDate.Date,
					d.GstPercentage
				} into g
				orderby g.Key.Date, g.Key.GstPercentage
				select new GstDateSummaryRow
				{
					Date = g.Key.Date,
					GstPercentage = g.Key.GstPercentage,
					BillCount = g.Select((GstDetailRow x) => x.BillNo).Distinct().Count(),
					TaxableValue = g.Sum((GstDetailRow x) => x.TaxableValue),
					CgstAmount = g.Sum((GstDetailRow x) => x.CgstAmount),
					SgstAmount = g.Sum((GstDetailRow x) => x.SgstAmount),
					TotalTax = g.Sum((GstDetailRow x) => x.TotalTax),
					NettTotal = g.Sum((GstDetailRow x) => x.NettTotal)
				}).ToList();
		}
	}

	public async Task<string?> GetSalesRegisterPDF(DateTime fromdate, DateTime todate, string tenant_code, long? warehousecode = null)
	{
		try
		{
			string inventoryConn = _config.GetConnectionString("inventory_conn");
			List<SalesRegisterDetailRow> details = new List<SalesRegisterDetailRow>();
			warehouse_master warehouse = new warehouse_master();
			using (IDbConnection dbInv = new NpgsqlConnection(inventoryConn))
			{
				try
				{
					if (warehousecode.HasValue && warehousecode.Value > 0)
					{
						try
						{
							string sqlWh = "SELECT * FROM public.warehouse_master WHERE warehousecode = @warehousecode Limit 1";
							warehouse = await dbInv.QueryFirstOrDefaultAsync<warehouse_master>(sqlWh, new { warehousecode });
						}
						catch
						{
						}
					}
					string sqlSales = "\r\n\r\n                            SELECT \r\n\r\n                                COALESCE(sm.billdate, sm.createddate) AS Date,\r\n\r\n                                COALESCE(NULLIF(sm.billno, ''), NULLIF(sm.invoiceno, ''), 'INV-001') AS BillNo,\r\n\r\n                                COALESCE(im.itemname, 'Item') AS ItemName,\r\n\r\n                                COALESCE(sd.batchno, '-') AS BatchNo,\r\n\r\n                                CASE \r\n\r\n                                    WHEN sd.expirydate IS NOT NULL THEN TO_CHAR(sd.expirydate, 'MM/YYYY')\r\n\r\n                                    ELSE '-'\r\n\r\n                                END AS Expiry,\r\n\r\n                                COALESCE(sd.quantity, 0) AS Qty,\r\n\r\n                                COALESCE(im.mrp, sd.rate, 0) AS Mrp,\r\n\r\n                                COALESCE(sd.rate, 0) AS SaleRate,\r\n\r\n                                COALESCE(sd.discountamount, 0) AS Discount,\r\n\r\n                                COALESCE(sd.taxamount, 0) AS Tax,\r\n\r\n                                COALESCE(sd.totalamount, sd.amount, (sd.rate * sd.quantity) - COALESCE(sd.discountamount, 0) + COALESCE(sd.taxamount, 0), 0) AS NetAmount\r\n\r\n                            FROM public.sales_master sm\r\n\r\n                            INNER JOIN public.sales_detail sd \r\n\r\n                                    ON sd.salescode = sm.salescode AND sd.tenantcode = sm.tenantcode\r\n\r\n                            LEFT JOIN public.item_master im \r\n\r\n                                   ON im.itemcode::text = sd.itemcode::text AND im.tenantcode = sd.tenantcode\r\n\r\n                            WHERE COALESCE(sm.deleted, false) = false\r\n\r\n                              AND sm.tenantcode = @tenant_code\r\n\r\n                              AND sm.billdate >= @fromdate\r\n\r\n                              AND sm.billdate < @todate + INTERVAL '1 day'\r\n\r\n                              AND (@warehousecode IS NULL OR @warehousecode = 0 OR sm.warehousefield::text = @warehousecode::text OR sd.warehousecode = @warehousecode)\r\n\r\n                            ORDER BY sm.billdate ASC, sm.billno ASC";
					details = (await dbInv.QueryAsync<SalesRegisterDetailRow>(sqlSales, new { fromdate, todate, tenant_code, warehousecode })).ToList();
				}
				catch (Exception ex)
				{
					Exception ex2 = ex;
					Exception exSales = ex2;
					Console.WriteLine("GetSalesRegisterPDF query note: " + exSales.Message);
				}
			}
			int sno = 1;
			foreach (SalesRegisterDetailRow item in details)
			{
				item.SNo = sno++;
			}
			dynamic companyInfo = null;
			byte[] logoImage = null;
			using (IDbConnection db = new NpgsqlConnection(_conn))
			{
				string sqlCompany = "\r\n\r\n                        SELECT legal_name, address_line1, contact_number, contact_email, logo_url\r\n\r\n                        FROM mastertenant.tenants\r\n\r\n                        WHERE tenant_code = @tenant_code";
				companyInfo = await db.QueryFirstOrDefaultAsync<object>(sqlCompany, new { tenant_code });
				if (companyInfo != null && !string.IsNullOrEmpty((string)companyInfo.logo_url))
				{
					try
					{
						(byte[] Data, string ContentType, string FileName)? logoRes = await _s3Service.DownloadAsync((string)companyInfo.logo_url);
						if (logoRes.HasValue)
						{
							logoImage = logoRes.Value.Data;
						}
					}
					catch
					{
					}
				}
			}
			LabSettingModel.lab_settings labSetting = null;
			using (IDbConnection db2 = new NpgsqlConnection(_conn))
			{
				try
				{
					string sqlSetting = "SELECT * FROM lab_settings WHERE tenant_code = @tenant_code AND deleted = false LIMIT 1";
					labSetting = await db2.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>(sqlSetting, new { tenant_code });
				}
				catch
				{
				}
			}
			SalesRegisterHeader header = new SalesRegisterHeader
			{
				CompanyName = companyInfo?.legal_name,
				BranchName = (warehouse.warehousename ?? labSetting?.company),
				CompanyAddress = companyInfo?.address_line1,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email,
				LogoImage = logoImage,
				PharmacyName = companyInfo?.legal_name,
				LicenseNo = warehouse.pharmacyregistrationno,
				PharmacyRCNo = warehouse.pharmacyregistrationno,
				GSTNo = warehouse.gstno,
				MSMENo = warehouse.msmeno,
				Address = companyInfo?.address_line1,
				Branch = warehouse.warehousename,
				WarehouseCode = warehouse.warehousecode,
				PeriodFrom = fromdate,
				PeriodTo = todate,
				GeneratedDate = DateTime.Now,
				RegisterStatus = "Verified",
				PreparedByName = labSetting?.preparedby_name,
				PreparedByDescription = labSetting?.preparedby_description,
				PreparedBySignature = labSetting?.preparedby_signature,
				InspectedByName = labSetting?.inspectedby_name
			};
			SalesRegisterReportModel reportModel = new SalesRegisterReportModel
			{
				Header = header,
				Details = details
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			string json = JsonSerializer.Serialize(reportModel);
			StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
			HttpResponseMessage response = await client.PostAsync("/api/SalesRegister/getsalesregister", content);
			if (!response.IsSuccessStatusCode)
			{
				string error = await response.Content.ReadAsStringAsync();
				throw new Exception($"Report server error {response.StatusCode}: {error}");
			}
			return (await response.Content.ReadAsStringAsync()).Trim('"');
		}
		catch (Exception ex)
		{
			Exception ex3 = ex;
			Exception ex4 = ex3;
			Console.WriteLine("GetSalesRegisterPDF Exception: " + ex4.Message);
			throw;
		}
	}

	public async Task<ConsolidatedListsReportData> GetConsolidatedListsDataAsync(string tenant_code, DateTime fromDate, DateTime toDate, string? type = "ALL", string? search = null)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			string typeFilter = (type ?? "ALL").Trim().ToUpperInvariant();
			bool includeOp = typeFilter == "ALL" || typeFilter == "OP";
			bool includeIp = typeFilter == "ALL" || typeFilter == "IP";
			bool includeLab = typeFilter == "ALL" || typeFilter == "LAB";
			DateTime fDate = AppTimeZoneHelper.ToUtcFromLocal(fromDate.Date);
			DateTime tDate = AppTimeZoneHelper.ToUtcFromLocal(toDate.Date.AddDays(1.0));
			string companySql = "\r\n\r\n                    SELECT legal_name, address_line1, contact_number, contact_email\r\n\r\n                    FROM mastertenant.tenants\r\n\r\n                    WHERE tenant_code = @tenant_code\r\n\r\n                    LIMIT 1";
			object company = await db.QueryFirstOrDefaultAsync<object>(companySql, new { tenant_code });
			List<ConsolidatedListRowDto> rows = new List<ConsolidatedListRowDto>();
			if (includeOp)
			{
				string opSql = "\r\n\r\n                        SELECT \r\n\r\n                            'OP' AS Type,\r\n\r\n                            op.op_id::text AS RequestGuid,\r\n\r\n                            COALESCE(NULLIF(op.op_no, ''), op.op_id::text) AS Id,\r\n\r\n                            COALESCE(op.custid, 0) AS CustId,\r\n\r\n                            COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(op.custid::text, ''), '') AS PatientCode,\r\n\r\n                            COALESCE(NULLIF(cm.name, ''), 'Patient') AS PatientName,\r\n\r\n                            CONCAT(COALESCE(cm.ageyears, 0), ' Y ', COALESCE(cm.agemonths, 0), ' M ', COALESCE(cm.agedays, 0), ' D') AS Age,\r\n\r\n                            COALESCE(NULLIF(cm.gender, ''), '') AS Gender,\r\n\r\n                            COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS MobileNo,\r\n\r\n                            COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,\r\n\r\n                            '-' AS BedNo,\r\n\r\n                            COALESCE(op.visit_date, NOW()) AS VisitDate,\r\n\r\n                            NULL::timestamp AS DischargeDate,\r\n\r\n                            COALESCE(NULLIF(op.visit_status, ''), 'WAITING') AS Status,\r\n\r\n                            COALESCE(NULLIF(uc_agg.total_uc, 0) + NULLIF(lrm_agg.total_lrm, 0), uc_agg.total_uc + lrm_agg.total_lrm, COALESCE(NULLIF(dm.opcharge, 0), 0)) AS TotalAmount,\r\n\r\n                            0 AS DiscountAmount,\r\n\r\n                            COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb, 0) AS PaidAmount\r\n\r\n                        FROM op_registration op\r\n\r\n                        LEFT JOIN customerdb.customer_master cm ON cm.custid = op.custid\r\n\r\n                        LEFT JOIN doctor_master dm ON dm.dcode = op.dcode\r\n\r\n                        LEFT JOIN LATERAL (\r\n\r\n                            SELECT COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS total_uc\r\n\r\n                            FROM unbilledcharges uc\r\n\r\n                            WHERE (uc.opvisitid = op.op_id::text OR uc.opvisitid = op.op_no OR LOWER(uc.opvisitid) = LOWER(op.op_id::text) OR LOWER(uc.opvisitid) = LOWER(op.op_no))\r\n\r\n                        ) uc_agg ON true\r\n\r\n                        LEFT JOIN LATERAL (\r\n\r\n                            SELECT \r\n\r\n                                COALESCE(SUM(COALESCE(lrm.totalamount, 0)), 0) AS total_lrm,\r\n\r\n                                COALESCE(SUM(COALESCE(lrm.paidamount, 0)), 0) AS paid_lrm\r\n\r\n                            FROM lab_request_master lrm\r\n\r\n                            WHERE (lrm.opvisitid = op.op_id::text OR lrm.sheet_id = op.op_id::text OR lrm.opvisitid = op.op_no OR lrm.sheet_id = op.op_no)\r\n\r\n                              AND COALESCE(lrm.deleted, false) = false\r\n\r\n                        ) lrm_agg ON true\r\n\r\n                        LEFT JOIN LATERAL (\r\n\r\n                            SELECT \r\n\r\n                                COALESCE(SUM(COALESCE(rm.amountpaid, 0)), 0) AS paid_rm,\r\n\r\n                                COALESCE((\r\n\r\n                                    SELECT SUM(COALESCE(bcb.collectedamount, 0))\r\n\r\n                                    FROM balancecollectionby bcb\r\n\r\n                                    WHERE (LOWER(bcb.request_guid) = LOWER(op.op_id::text) OR LOWER(bcb.requestguid) = LOWER(op.op_id::text))\r\n\r\n                                      AND COALESCE(bcb.deleted, false) = false\r\n\r\n                                      AND bcb.request_guid NOT IN (\r\n\r\n                                          SELECT lrm_b.requestguid::text FROM lab_request_master lrm_b WHERE COALESCE(lrm_b.deleted, false) = false\r\n\r\n                                      )\r\n\r\n                                ), 0) AS paid_bcb\r\n\r\n                            FROM receipt_master rm\r\n\r\n                            WHERE (rm.opvisitid = op.op_id::text OR rm.opvisitid = op.op_no)\r\n\r\n                              AND COALESCE(rm.deleted, false) = false\r\n\r\n                              AND rm.receiptguid NOT IN (\r\n\r\n                                  SELECT rd_b.receiptguid FROM receipt_details rd_b JOIN lab_request_master lrm_b ON lrm_b.requestguid = rd_b.requestguid WHERE COALESCE(lrm_b.deleted, false) = false AND rd_b.receiptguid IS NOT NULL\r\n\r\n                              )\r\n\r\n                        ) paid_agg ON true\r\n\r\n                        WHERE (COALESCE(@tenant_code, '') = '' OR op.tenant_code IS NULL OR op.tenant_code = '' OR op.tenant_code = @tenant_code)\r\n\r\n                          AND COALESCE(op.isdeleted, false) = false\r\n\r\n                          AND op.visit_date >= @fDate AND op.visit_date < @tDate\r\n\r\n                          AND (@search::text IS NULL OR @search::text = '' \r\n\r\n                               OR LOWER(cm.name) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(cm.custcode::text) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(op.op_no) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(cm.mobile) LIKE LOWER(CONCAT('%', @search, '%')))";
				List<ConsolidatedListRowDto> opRows = (await db.QueryAsync<ConsolidatedListRowDto>(opSql, new { tenant_code, fDate, tDate, search })).ToList();
				foreach (ConsolidatedListRowDto row in opRows)
				{
					row.NetAmount = row.TotalAmount - row.DiscountAmount;
					row.BalanceAmount = Math.Max(0m, row.NetAmount - row.PaidAmount);
					ConsolidatedListRowDto consolidatedListRowDto = row;
					string paymentStatus;
					if (!(row.BalanceAmount <= 0m) || !(row.NetAmount > 0m))
					{
						paymentStatus = ((row.PaidAmount > 0m) ? "PARTIAL" : "UNPAID");
					}
					else
					{
						paymentStatus = "PAID";
					}
					consolidatedListRowDto.PaymentStatus = paymentStatus;
					row.ServicesOrTests = "OP Consultation & Services";
				}
				rows.AddRange(opRows);
			}
			if (includeIp)
			{
				string ipSql = "\r\n\r\n                        SELECT \r\n\r\n                            'IP' AS Type,\r\n\r\n                            ip.ip_id::text AS RequestGuid,\r\n\r\n                            COALESCE(NULLIF(ip.ip_no, ''), ip.ip_id::text) AS Id,\r\n\r\n                            COALESCE(ip.custid, 0) AS CustId,\r\n\r\n                            COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(ip.custid::text, ''), '') AS PatientCode,\r\n\r\n                            COALESCE(NULLIF(cm.name, ''), 'Patient') AS PatientName,\r\n\r\n                            CONCAT(COALESCE(cm.ageyears, 0), ' Y ', COALESCE(cm.agemonths, 0), ' M ', COALESCE(cm.agedays, 0), ' D') AS Age,\r\n\r\n                            COALESCE(NULLIF(cm.gender, ''), '') AS Gender,\r\n\r\n                            COALESCE(NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS MobileNo,\r\n\r\n                            COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,\r\n\r\n                            COALESCE(bm.bedname, ip.bedcode::text, '-') AS BedNo,\r\n\r\n                            COALESCE(ip.admitdate, NOW()) AS VisitDate,\r\n\r\n                            ip.dischargedate AS DischargeDate,\r\n\r\n                            CASE WHEN ip.dischargedate IS NOT NULL THEN 'DISCHARGED' ELSE 'ADMITTED' END AS Status,\r\n\r\n                            COALESCE(NULLIF(uc_agg.total_uc + lrm_agg.total_lrm, 0), COALESCE(ip.insurance_approved_amount, 0)) AS TotalAmount,\r\n\r\n                            0 AS DiscountAmount,\r\n\r\n                            COALESCE(lrm_agg.paid_lrm + paid_agg.paid_rm + paid_agg.paid_bcb + paid_agg.paid_adv, 0) AS PaidAmount\r\n\r\n                        FROM ip_registration ip\r\n\r\n                        LEFT JOIN customerdb.customer_master cm ON cm.custid = ip.custid\r\n\r\n                        LEFT JOIN doctor_master dm ON dm.dcode = ip.dcode\r\n\r\n                        LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND (bm.tenant_code = ip.tenant_code OR ip.tenant_code IS NULL)\r\n\r\n                        LEFT JOIN LATERAL (\r\n\r\n                            SELECT COALESCE(SUM(CASE WHEN (COALESCE(uc.billedstatus, false) = false OR uc.billid IS NULL) THEN CASE WHEN uc.amount = 0 THEN COALESCE(uc.quantity, 1) * COALESCE(uc.rate, 0) ELSE uc.amount END ELSE 0 END), 0) AS total_uc\r\n\r\n                            FROM unbilledcharges uc\r\n\r\n                            WHERE (TRIM(LOWER(uc.ip_id::text)) = TRIM(LOWER(ip.ip_id::text)) OR TRIM(LOWER(uc.ip_id::text)) = TRIM(LOWER(ip.ip_no)))\r\n\r\n                        ) uc_agg ON true\r\n\r\n                        LEFT JOIN LATERAL (\r\n\r\n                            SELECT \r\n\r\n                                COALESCE(SUM(COALESCE(lrm.totalamount, 0)), 0) AS total_lrm,\r\n\r\n                                COALESCE(SUM(COALESCE(lrm.paidamount, 0)), 0) AS paid_lrm\r\n\r\n                            FROM lab_request_master lrm\r\n\r\n                            WHERE (lrm.ip_id::text = ip.ip_id::text OR lrm.sheet_id = ip.ip_id::text OR lrm.ip_id::text = ip.ip_no OR lrm.sheet_id = ip.ip_no)\r\n\r\n                              AND COALESCE(lrm.deleted, false) = false\r\n\r\n                        ) lrm_agg ON true\r\n\r\n                        LEFT JOIN LATERAL (\r\n\r\n                            SELECT \r\n\r\n                                COALESCE(SUM(COALESCE(rm.amountpaid, 0)), 0) AS paid_rm,\r\n\r\n                                COALESCE((\r\n\r\n                                    SELECT SUM(COALESCE(bcb.collectedamount, 0))\r\n\r\n                                    FROM balancecollectionby bcb\r\n\r\n                                    WHERE (LOWER(bcb.request_guid) = LOWER(ip.ip_id::text) OR LOWER(bcb.requestguid) = LOWER(ip.ip_id::text))\r\n\r\n                                      AND COALESCE(bcb.deleted, false) = false\r\n\r\n                                      AND bcb.request_guid NOT IN (\r\n\r\n                                          SELECT lrm_b.requestguid::text FROM lab_request_master lrm_b WHERE COALESCE(lrm_b.deleted, false) = false\r\n\r\n                                      )\r\n\r\n                                ), 0) AS paid_bcb,\r\n\r\n                                COALESCE((\r\n\r\n                                    SELECT SUM(COALESCE(ra.receiptamount, 0))\r\n\r\n                                    FROM receipt_advances ra\r\n\r\n                                    INNER JOIN receipt_master rm_adv ON ra.receiptguid = rm_adv.receiptguid AND COALESCE(rm_adv.isdeleted, false) = false AND COALESCE(rm_adv.deleted, false) = false\r\n\r\n                                    WHERE rm_adv.custid = ip.custid AND COALESCE(ra.deleted, false) = false AND ra.requestguid IS NULL\r\n\r\n                                ), 0) AS paid_adv\r\n\r\n                            FROM receipt_master rm\r\n\r\n                            WHERE (rm.opvisitid = ip.ip_id::text OR rm.opvisitid = ip.ip_no)\r\n\r\n                              AND COALESCE(rm.deleted, false) = false\r\n\r\n                              AND rm.receiptguid NOT IN (\r\n\r\n                                  SELECT rd_b.receiptguid FROM receipt_details rd_b JOIN lab_request_master lrm_b ON lrm_b.requestguid = rd_b.requestguid WHERE COALESCE(lrm_b.deleted, false) = false AND rd_b.receiptguid IS NOT NULL\r\n\r\n                              )\r\n\r\n                        ) paid_agg ON true\r\n\r\n                        WHERE (COALESCE(@tenant_code, '') = '' OR ip.tenant_code IS NULL OR ip.tenant_code = '' OR ip.tenant_code = @tenant_code)\r\n\r\n                          AND COALESCE(ip.isdeleted, false) = false\r\n\r\n                          AND ip.admitdate >= @fDate AND ip.admitdate < @tDate\r\n\r\n                          AND (@search::text IS NULL OR @search::text = '' \r\n\r\n                               OR LOWER(cm.name) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(cm.custcode::text) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(ip.ip_no) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(cm.mobile) LIKE LOWER(CONCAT('%', @search, '%')))";
				List<ConsolidatedListRowDto> ipRows = (await db.QueryAsync<ConsolidatedListRowDto>(ipSql, new { tenant_code, fDate, tDate, search })).ToList();
				foreach (ConsolidatedListRowDto row2 in ipRows)
				{
					row2.NetAmount = row2.TotalAmount - row2.DiscountAmount;
					row2.BalanceAmount = Math.Max(0m, row2.NetAmount - row2.PaidAmount);
					ConsolidatedListRowDto consolidatedListRowDto2 = row2;
					string paymentStatus2;
					if (!(row2.BalanceAmount <= 0m) || !(row2.NetAmount > 0m))
					{
						paymentStatus2 = ((row2.PaidAmount > 0m) ? "PARTIAL" : "UNPAID");
					}
					else
					{
						paymentStatus2 = "PAID";
					}
					consolidatedListRowDto2.PaymentStatus = paymentStatus2;
					row2.ServicesOrTests = "Inpatient Stay & Room Charges";
				}
				rows.AddRange(ipRows);
			}
			if (includeLab)
			{
				string labSql = "\r\n\r\n                        SELECT \r\n\r\n                            'LAB' AS Type,\r\n\r\n                            lrm.requestguid::text AS RequestGuid,\r\n\r\n                            COALESCE(NULLIF(lrm.requestsno::text, ''), NULLIF(lrm.requestguid::text, ''), 'BILL-001') AS Id,\r\n\r\n                            COALESCE(lrm.custid, 0) AS CustId,\r\n\r\n                            COALESCE(NULLIF(cm.custcode::text, ''), NULLIF(lrm.custid::text, ''), '') AS PatientCode,\r\n\r\n                            COALESCE(NULLIF(lrm.name, ''), NULLIF(cm.name, ''), 'Patient') AS PatientName,\r\n\r\n                            COALESCE(\r\n\r\n                                NULLIF(CONCAT(NULLIF(lrm.ageyears, '0'), ' Y ', NULLIF(lrm.agemonths, '0'), ' M ', NULLIF(lrm.agedays, '0'), ' D'), ' Y  M  D'),\r\n\r\n                                CONCAT(COALESCE(cm.ageyears, 0), ' Y ', COALESCE(cm.agemonths, 0), ' M ', COALESCE(cm.agedays, 0), ' D')\r\n\r\n                            ) AS Age,\r\n\r\n                            COALESCE(NULLIF(lrm.gender, ''), NULLIF(cm.gender, ''), '') AS Gender,\r\n\r\n                            COALESCE(NULLIF(lrm.mobileno, ''), NULLIF(cm.mobile, ''), NULLIF(cm.phone, ''), '') AS MobileNo,\r\n\r\n                            COALESCE(NULLIF(dm.doctorfullname, ''), NULLIF(dm.name, ''), 'SELF') AS DoctorName,\r\n\r\n                            '-' AS BedNo,\r\n\r\n                            COALESCE(lrm.requestdatetime, lrm.entereddate, NOW()) AS VisitDate,\r\n\r\n                            NULL::timestamp AS DischargeDate,\r\n\r\n                            'COMPLETED' AS Status,\r\n\r\n                            COALESCE(lrm.requestamount, 0) AS TotalAmount,\r\n\r\n                            COALESCE(lrm.discountamount, 0) + COALESCE(lrm.ourdiscount, 0) + COALESCE(lrm.specialdiscount, 0) AS DiscountAmount,\r\n\r\n                            COALESCE(lrm.totalamount, 0) AS NetAmount,\r\n\r\n                            COALESCE(lrm.paidamount, 0) AS PaidAmount,\r\n\r\n                            GREATEST(0, COALESCE(lrm.totalamount, 0) - COALESCE(lrm.paidamount, 0)) AS BalanceAmount,\r\n\r\n                            (\r\n\r\n                                SELECT STRING_AGG(DISTINCT tm.name, ', ')\r\n\r\n                                FROM lab_request_details lrd\r\n\r\n                                JOIN test_master tm ON tm.tcode = lrd.tcode\r\n\r\n                                WHERE lrd.requestguid::text = lrm.requestguid::text\r\n\r\n                                  AND COALESCE(lrd.isdeleted, false) = false\r\n\r\n                            ) AS ServicesOrTests\r\n\r\n                        FROM lab_request_master lrm\r\n\r\n                        LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid\r\n\r\n                        LEFT JOIN doctor_master dm ON dm.dcode = lrm.dcode\r\n\r\n                        WHERE (COALESCE(@tenant_code, '') = '' OR lrm.tenant_code IS NULL OR lrm.tenant_code = '' OR lrm.tenant_code = @tenant_code)\r\n\r\n                          AND COALESCE(lrm.deleted, false) = false\r\n\r\n                          AND lrm.requestdatetime >= @fDate AND lrm.requestdatetime < @tDate\r\n\r\n                          AND (@search::text IS NULL OR @search::text = '' \r\n\r\n                               OR LOWER(lrm.name) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(cm.name) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(cm.custcode::text) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(lrm.requestsno::text) LIKE LOWER(CONCAT('%', @search, '%'))\r\n\r\n                               OR LOWER(lrm.mobileno) LIKE LOWER(CONCAT('%', @search, '%')))";
				List<ConsolidatedListRowDto> labRows = (await db.QueryAsync<ConsolidatedListRowDto>(labSql, new { tenant_code, fDate, tDate, search })).ToList();
				foreach (ConsolidatedListRowDto row3 in labRows)
				{
					ConsolidatedListRowDto consolidatedListRowDto3 = row3;
					string paymentStatus3;
					if (row3.BalanceAmount <= 0m)
					{
						paymentStatus3 = "PAID";
					}
					else
					{
						paymentStatus3 = ((row3.PaidAmount > 0m) ? "PARTIAL" : "UNPAID");
					}
					consolidatedListRowDto3.PaymentStatus = paymentStatus3;
					if (string.IsNullOrWhiteSpace(row3.ServicesOrTests))
					{
						row3.ServicesOrTests = "Laboratory Test Bills";
					}
				}
				rows.AddRange(labRows);
			}
			foreach (ConsolidatedListRowDto r in rows)
			{
				r.Age = FormatPatientAge(r.Age);
			}
			rows = (from consolidatedListRowDto4 in rows
				orderby (consolidatedListRowDto4.Type == "IP") ? 1 : ((consolidatedListRowDto4.Type == "OP") ? 2 : 3), consolidatedListRowDto4.VisitDate descending
				select consolidatedListRowDto4).ToList();
			rows.ForEach((ConsolidatedListRowDto consolidatedListRowDto4) =>
			{
				consolidatedListRowDto4.VisitDate = AppTimeZoneHelper.ToLocalTimeSafe(consolidatedListRowDto4.VisitDate);
				consolidatedListRowDto4.DischargeDate = AppTimeZoneHelper.ToLocalTimeSafe(consolidatedListRowDto4.DischargeDate);
			});
			ConsolidatedListsSummaryDto summary = new ConsolidatedListsSummaryDto
			{
				TotalCount = rows.Count,
				IpCount = Enumerable.Count(rows, (ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.Type == "IP"),
				OpCount = Enumerable.Count(rows, (ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.Type == "OP"),
				LabCount = Enumerable.Count(rows, (ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.Type == "LAB"),
				IpTotalAmount = rows.Where((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.Type == "IP").Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.TotalAmount),
				OpTotalAmount = rows.Where((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.Type == "OP").Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.TotalAmount),
				LabTotalAmount = rows.Where((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.Type == "LAB").Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.TotalAmount),
				GrandTotalAmount = rows.Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.TotalAmount),
				TotalDiscountAmount = rows.Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.DiscountAmount),
				TotalNetAmount = rows.Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.NetAmount),
				TotalPaidAmount = rows.Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.PaidAmount),
				TotalBalanceAmount = rows.Sum((ConsolidatedListRowDto consolidatedListRowDto4) => consolidatedListRowDto4.BalanceAmount)
			};
			return new ConsolidatedListsReportData
			{
				CompanyName = (string)(((dynamic)company)?.legal_name ?? ""),
				BranchName = "",
				CompanyAddress = (string)(((dynamic)company)?.address_line1 ?? ""),
				CompanyContactNo = (string)(((dynamic)company)?.contact_number ?? ""),
				CompanyEmail = (string)(((dynamic)company)?.contact_email ?? ""),
				FromDate = fromDate,
				ToDate = toDate,
				FilterType = typeFilter,
				Summary = summary,
				Rows = rows
			};
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("Error in ReportClass.GetConsolidatedListsDataAsync: " + ex3.Message);
			throw;
		}
	}

	public async Task<string> ConsolidatedListsReportPDF(DateTime fromDate, DateTime toDate, string tenant_code, string? type = "ALL", string? search = null, bool? isletterhead = false)
	{
		try
		{
			ConsolidatedListsReportData reportData = await GetConsolidatedListsDataAsync(tenant_code, fromDate, toDate, type, search);
			using IDbConnection db = new NpgsqlConnection(_conn);
			LabSettingModel.lab_settings lsConfig = await db.QueryFirstOrDefaultAsync<LabSettingModel.lab_settings>("SELECT * FROM lab_settings WHERE tenant_code = @tenant_code AND COALESCE(deleted, false) = false ORDER BY bh_code LIMIT 1", new { tenant_code });
			byte[] headerImage = null;
			byte[] footerImage = null;
			byte[] logoImage = null;
			if (lsConfig != null)
			{
				string hKey = ((!string.IsNullOrWhiteSpace(lsConfig.header_path)) ? lsConfig.header_path : lsConfig.header_image_path);
				string fKey = ((!string.IsNullOrWhiteSpace(lsConfig.footer_path)) ? lsConfig.footer_path : lsConfig.footer_image_path);
				if (!string.IsNullOrWhiteSpace(hKey))
				{
					try
					{
						(byte[] Data, string ContentType, string FileName)? hRes = await _s3Service.DownloadAsync(hKey);
						if (hRes.HasValue)
						{
							headerImage = hRes.Value.Data;
						}
					}
					catch
					{
					}
				}
				if (!string.IsNullOrWhiteSpace(fKey))
				{
					try
					{
						(byte[] Data, string ContentType, string FileName)? fRes = await _s3Service.DownloadAsync(fKey);
						if (fRes.HasValue)
						{
							footerImage = fRes.Value.Data;
						}
					}
					catch
					{
					}
				}
			}
			ConsolidatedListsReportRequest payload = new ConsolidatedListsReportRequest
			{
				ReportData = reportData,
				IsLetterhead = (isletterhead == true),
				HeaderImage = headerImage,
				FooterImage = footerImage,
				LogoImage = logoImage,
				show_header_footer_image = true,
				TenantId = tenant_code
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			string json = JsonSerializer.Serialize(payload);
			StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
			HttpResponseMessage response = await client.PostAsync("/api/ConsolidatedListsReport/getconsolidatedlists", content);
			response.EnsureSuccessStatusCode();
			return await response.Content.ReadAsStringAsync();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("Error in ReportClass.ConsolidatedListsReportPDF: " + ex3.Message);
			throw;
		}
	}

	public static string FormatPatientAge(string? rawAge)
	{
		if (string.IsNullOrWhiteSpace(rawAge))
		{
			return "0 Y";
		}
		string text = rawAge.Trim();
		int result = 0;
		int result2 = 0;
		int result3 = 0;
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		Match match = Regex.Match(text, "(\\d+)\\s*Y", RegexOptions.IgnoreCase);
		if (match.Success && int.TryParse(match.Groups[1].Value, out result))
		{
			flag = true;
		}
		Match match2 = Regex.Match(text, "(\\d+)\\s*M", RegexOptions.IgnoreCase);
		if (match2.Success && int.TryParse(match2.Groups[1].Value, out result2))
		{
			flag2 = true;
		}
		Match match3 = Regex.Match(text, "(\\d+)\\s*D", RegexOptions.IgnoreCase);
		if (match3.Success && int.TryParse(match3.Groups[1].Value, out result3))
		{
			flag3 = true;
		}
		if (flag | flag2 | flag3)
		{
			if (result > 0)
			{
				return $"{result} Y";
			}
			if (result2 > 0)
			{
				return $"{result2} M";
			}
			if (result3 > 0)
			{
				return $"{result3} D";
			}
			return "0 Y";
		}
		if (int.TryParse(text, out var result4))
		{
			return (result4 > 0) ? $"{result4} Y" : "0 Y";
		}
		return text;
	}

	public async Task<List<ItemSalesReportSearchItemDto>> GetItemsForSalesReport(string tenantcode, string? search = null)
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn");
		using IDbConnection db = new NpgsqlConnection(inventoryConn);
		string sql = "\r\n                SELECT \r\n                    im.itemcode,\r\n                    im.itemname,\r\n                    im.drugname,\r\n                    im.packaging,\r\n                    COALESCE(NULLIF(im.packsize, 0), 1) AS packsize,\r\n                    COALESCE(im.mrp, 0) AS mrp,\r\n                    COALESCE(im.salesrate, 0) AS salesrate,\r\n                    COALESCE(im.currentstock, 0) AS currentstock\r\n                FROM public.item_master im\r\n                WHERE (im.tenantcode::text = @tenantcode::text OR TRIM(im.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM im.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                  AND COALESCE(im.deleted, false) = false\r\n                  AND (\r\n                      @search::text IS NULL OR @search::text = ''\r\n                      OR im.itemname ILIKE '%' || @search::text || '%'\r\n                      OR im.drugname ILIKE '%' || @search::text || '%'\r\n                      OR im.itemcode::text = @search::text\r\n                  )\r\n                ORDER BY im.itemname ASC\r\n                LIMIT 100;";
		return (await db.QueryAsync<ItemSalesReportSearchItemDto>(sql, new
		{
			tenantcode = tenantcode,
			search = search?.Trim()
		})).ToList();
	}

	public async Task<ItemSalesReportResponse?> GetItemPatientSalesReport(long itemcode, DateTime? fromdate, DateTime? todate, string? batchno, string? salestype, long? warehousecode, string tenantcode)
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn");
		using IDbConnection db = new NpgsqlConnection(inventoryConn);
		string whCodeStr = ((warehousecode.HasValue && warehousecode.Value > 0) ? warehousecode.Value.ToString() : null);
		string itemSql = "\r\n                SELECT \r\n                    im.itemcode,\r\n                    im.itemname,\r\n                    im.drugname,\r\n                    im.packaging,\r\n                    COALESCE(NULLIF(im.packsize, 0), 1) AS packsize,\r\n                    COALESCE(im.mrp, 0) AS mrp,\r\n                    COALESCE(im.salesrate, 0) AS salesrate,\r\n                    COALESCE(im.purchaserate, 0) AS purchaserate,\r\n                    COALESCE((\r\n                        SELECT SUM(sm.closingstock)\r\n                        FROM public.stock_master sm\r\n                        WHERE sm.itemcode = im.itemcode \r\n                          AND (sm.tenantcode::text = im.tenantcode::text OR TRIM(sm.tenantcode::text) = TRIM(im.tenantcode::text) OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM im.tenantcode::text)) \r\n                          AND COALESCE(sm.deleted, false) = false\r\n                          AND (@warehousecode::text IS NULL OR sm.warehousecode::text = @warehousecode::text)\r\n                    ), im.currentstock, 0) AS currentstock,\r\n                    COALESCE(im.gstpercentage, 0) AS gstpercentage\r\n                FROM public.item_master im\r\n                WHERE im.itemcode = @itemcode\r\n                  AND (im.tenantcode::text = @tenantcode::text OR TRIM(im.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM im.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                  AND COALESCE(im.deleted, false) = false;";
		DynamicParameters itemParams = new DynamicParameters();
		itemParams.Add("itemcode", itemcode, DbType.Int64);
		itemParams.Add("tenantcode", tenantcode, DbType.String);
		itemParams.Add("warehousecode", whCodeStr, DbType.String);
		ItemSalesReportItemHeader item = await db.QueryFirstOrDefaultAsync<ItemSalesReportItemHeader>(itemSql, itemParams);
		if (item == null)
		{
			return null;
		}
		DateTime? fromUtc = fromdate?.Date;
		DateTime? toUtc = todate?.Date.AddDays(1.0).AddSeconds(-1.0);
		DynamicParameters p = new DynamicParameters();
		p.Add("itemcode", itemcode, DbType.Int64);
		p.Add("tenantcode", tenantcode, DbType.String);
		p.Add("batchno", string.IsNullOrWhiteSpace(batchno) ? null : batchno.Trim(), DbType.String);
		p.Add("salestype", (string.IsNullOrWhiteSpace(salestype) || salestype.Equals("ALL", StringComparison.OrdinalIgnoreCase)) ? null : salestype.Trim(), DbType.String);
		p.Add("warehousecode", whCodeStr, DbType.String);
		p.Add("fromdate", fromUtc, DbType.DateTime);
		p.Add("todate", toUtc, DbType.DateTime);
		bool isAllSalesType = string.IsNullOrWhiteSpace(salestype) || salestype.Equals("ALL", StringComparison.OrdinalIgnoreCase);
		decimal openingBalance;
		if (fromUtc.HasValue & isAllSalesType)
		{
			string openFromLiveSql = "\r\n                    SELECT\r\n                        COALESCE((\r\n                            SELECT SUM(sm.closingstock)\r\n                            FROM public.stock_master sm\r\n                            WHERE sm.itemcode = @itemcode\r\n                              AND (sm.tenantcode::text = @tenantcode::text OR TRIM(sm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND COALESCE(sm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(sm.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR sm.warehousecode::text = @warehousecode::text)\r\n                        ), 0)\r\n                        -\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1)))\r\n                            FROM public.purchase_detail pd\r\n                            JOIN public.purchase_master pm ON pm.purchasecode = pd.purchasecode AND pm.tenantcode::text = pd.tenantcode::text\r\n                            WHERE pd.itemcode = @itemcode\r\n                              AND (pd.tenantcode::text = @tenantcode::text OR TRIM(pd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM pd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND COALESCE(pm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(pd.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR pd.warehousecode IS NULL OR pd.warehousecode::text = @warehousecode::text)\r\n                              AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @fromdate::timestamp\r\n                        ), 0)\r\n                        +\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(prm.totalqty, prm.returnqty, 0))\r\n                            FROM public.purchase_return_master prm\r\n                            WHERE prm.itemcode = @itemcode\r\n                              AND (prm.tenantcode::text = @tenantcode::text OR TRIM(prm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM prm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND COALESCE(prm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(prm.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR prm.warehousecode IS NULL OR prm.warehousecode::text = @warehousecode::text)\r\n                              AND prm.createddate >= @fromdate::timestamp\r\n                        ), 0)\r\n                        -\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(srm.totalqty, srm.returnqty, 0))\r\n                            FROM public.sales_return_master srm\r\n                            LEFT JOIN public.sales_master sm ON sm.salescode = srm.salescode AND sm.tenantcode::text = srm.tenantcode::text\r\n                            WHERE srm.itemcode = @itemcode\r\n                              AND (srm.tenantcode::text = @tenantcode::text OR TRIM(srm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM srm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND COALESCE(srm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(srm.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR COALESCE(srm.warehousecode::text, sm.warehousecode::text) = @warehousecode::text)\r\n                              AND COALESCE(srm.createddate, sm.billdate, sm.createddate) >= @fromdate::timestamp\r\n                        ), 0)\r\n                        +\r\n                        COALESCE((\r\n                            SELECT SUM(sd.quantity)\r\n                            FROM public.sales_detail sd\r\n                            JOIN public.sales_master sm ON sm.salescode = sd.salescode AND sm.tenantcode::text = sd.tenantcode::text\r\n                            WHERE sd.itemcode = @itemcode\r\n                              AND (sd.tenantcode::text = @tenantcode::text OR TRIM(sd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND COALESCE(sm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(sd.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR sm.warehousefield::text = @warehousecode::text OR sm.warehousecode::text = @warehousecode::text OR sd.warehousecode::text = @warehousecode::text)\r\n                              AND COALESCE(sm.billdate, sm.invoicedate, sm.createddate) >= @fromdate::timestamp\r\n                        ), 0)\r\n                        -\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0))\r\n                            FROM public.stock_adjustment_log sal\r\n                            WHERE sal.itemcode = @itemcode\r\n                              AND (sal.tenantcode::text = @tenantcode::text OR TRIM(sal.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sal.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND COALESCE(sal.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(sal.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR sal.warehousecode::text = @warehousecode::text)\r\n                              AND COALESCE(sal.adjustmentdate, sal.createddate) >= @fromdate::timestamp\r\n                        ), 0)\r\n                        +\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(std.transferqty, 0))\r\n                            FROM public.stock_transfer_detail std\r\n                            JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode::text = std.tenantcode::text\r\n                            WHERE std.itemcode = @itemcode\r\n                              AND (std.tenantcode::text = @tenantcode::text OR TRIM(std.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM std.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND UPPER(COALESCE(stm.status, '')) IN ('IN_TRANSIT', 'RECEIVED', 'COMPLETED', 'DISPATCHED', 'APPROVED')\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(std.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR stm.fromwarehousecode::text = @warehousecode::text)\r\n                              AND COALESCE(stm.transferdate, stm.createddate) >= @fromdate::timestamp\r\n                        ), 0)\r\n                        -\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(std.transferqty, 0))\r\n                            FROM public.stock_transfer_detail std\r\n                            JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode::text = std.tenantcode::text\r\n                            WHERE std.itemcode = @itemcode\r\n                              AND (std.tenantcode::text = @tenantcode::text OR TRIM(std.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM std.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND UPPER(COALESCE(stm.status, '')) IN ('RECEIVED', 'COMPLETED')\r\n                              AND (@batchno::text IS NULL OR TRIM(COALESCE(std.batchno, '')) = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR stm.towarehousecode::text = @warehousecode::text)\r\n                              AND COALESCE(stm.transferdate, stm.createddate) >= @fromdate::timestamp\r\n                        ), 0);";
			openingBalance = await db.ExecuteScalarAsync<decimal>(openFromLiveSql, p);
		}
		else if (fromUtc.HasValue)
		{
			string openSql = "\r\n                    SELECT \r\n                        COALESCE((\r\n                            SELECT SUM(sm.openingstock)\r\n                            FROM public.stock_master sm\r\n                            WHERE sm.itemcode = @itemcode \r\n                              AND (sm.tenantcode::text = @tenantcode::text OR TRIM(sm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                              AND COALESCE(sm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR sm.batchno = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR sm.warehousecode::text = @warehousecode::text)\r\n                        ), 0)\r\n                        +\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1)))\r\n                            FROM public.purchase_detail pd\r\n                            JOIN public.purchase_master pm ON pm.purchasecode = pd.purchasecode AND pm.tenantcode::text = pd.tenantcode::text\r\n                            WHERE pd.itemcode = @itemcode AND (pd.tenantcode::text = @tenantcode::text OR TRIM(pd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM pd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text)) AND COALESCE(pm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR pd.batchno = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR pd.warehousecode IS NULL OR pd.warehousecode::text = @warehousecode::text)\r\n                              AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) < @fromdate::timestamp\r\n                        ), 0)\r\n                        +\r\n                        COALESCE((\r\n                            SELECT SUM(COALESCE(srm.totalqty, srm.returnqty, 0))\r\n                            FROM public.sales_return_master srm\r\n                            LEFT JOIN public.sales_master sm ON sm.salescode = srm.salescode AND sm.tenantcode::text = srm.tenantcode::text\r\n                            WHERE srm.itemcode = @itemcode AND (srm.tenantcode::text = @tenantcode::text OR TRIM(srm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM srm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text)) AND COALESCE(srm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR srm.batchno = @batchno::text)\r\n                              AND (@warehousecode::text IS NULL OR COALESCE(srm.warehousecode::text, sm.warehousecode::text) = @warehousecode::text)\r\n                              AND (\r\n                                  @salestype::text IS NULL OR @salestype = '' OR UPPER(@salestype) = 'ALL'\r\n                                  OR (UPPER(@salestype) = 'OP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'OP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'OUTPATIENT%'))\r\n                                  OR (UPPER(@salestype) = 'IP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'IP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'INPATIENT%'))\r\n                                  OR (UPPER(@salestype) = 'COUNTER' AND (UPPER(COALESCE(sm.salestype,'')) LIKE '%COUNTER%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%WALKIN%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%CASH%' OR sm.salestype IS NULL OR TRIM(sm.salestype) = ''))\r\n                                  OR UPPER(TRIM(COALESCE(sm.salestype,''))) = UPPER(TRIM(@salestype))\r\n                              )\r\n                              AND COALESCE(srm.createddate, sm.billdate) < @fromdate::timestamp\r\n                        ), 0)\r\n                        -\r\n                        COALESCE((\r\n                            SELECT SUM(sd.quantity)\r\n                            FROM public.sales_detail sd\r\n                            JOIN public.sales_master sm ON sm.salescode = sd.salescode AND sm.tenantcode::text = sd.tenantcode::text\r\n                            WHERE sd.itemcode = @itemcode AND (sd.tenantcode::text = @tenantcode::text OR TRIM(sd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text)) AND COALESCE(sm.deleted, false) = false\r\n                              AND (@batchno::text IS NULL OR sd.batchno = @batchno::text)\r\n                              AND (\r\n                                  @salestype::text IS NULL OR @salestype = '' OR UPPER(@salestype) = 'ALL'\r\n                                  OR (UPPER(@salestype) = 'OP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'OP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'OUTPATIENT%'))\r\n                                  OR (UPPER(@salestype) = 'IP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'IP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'INPATIENT%'))\r\n                                  OR (UPPER(@salestype) = 'COUNTER' AND (UPPER(COALESCE(sm.salestype,'')) LIKE '%COUNTER%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%WALKIN%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%CASH%' OR sm.salestype IS NULL OR TRIM(sm.salestype) = ''))\r\n                                  OR UPPER(TRIM(COALESCE(sm.salestype,''))) = UPPER(TRIM(@salestype))\r\n                              )\r\n                              AND (@warehousecode::text IS NULL OR sm.warehousefield::text = @warehousecode::text OR sm.warehousecode::text = @warehousecode::text OR sd.warehousecode::text = @warehousecode::text)\r\n                              AND COALESCE(sm.billdate, sm.invoicedate, sm.createddate) < @fromdate::timestamp\r\n                        ), 0);";
			openingBalance = await db.ExecuteScalarAsync<decimal>(openSql, p);
		}
		else
		{
			string openInitSql = "\r\n                    SELECT COALESCE(SUM(sm.openingstock), 0)\r\n                    FROM public.stock_master sm\r\n                    WHERE sm.itemcode = @itemcode \r\n                      AND (sm.tenantcode::text = @tenantcode::text OR TRIM(sm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND COALESCE(sm.deleted, false) = false\r\n                      AND (@batchno::text IS NULL OR sm.batchno = @batchno::text)\r\n                      AND (@warehousecode::text IS NULL OR sm.warehousecode::text = @warehousecode::text);";
			openingBalance = await db.ExecuteScalarAsync<decimal>(openInitSql, p);
		}
		string transSql = "\r\n                SELECT * FROM (\r\n                    -- 1. Patient Sales (ISSUE)\r\n                    SELECT \r\n                        COALESCE(\r\n                            CASE \r\n                                WHEN sm.createddate IS NOT NULL AND sm.createddate::time <> '00:00:00'::time THEN \r\n                                    (COALESCE(sm.billdate::date, sm.createddate::date) + sm.createddate::time)::timestamp\r\n                                WHEN sm.modifieddate IS NOT NULL AND sm.modifieddate::time <> '00:00:00'::time THEN \r\n                                    (COALESCE(sm.billdate::date, sm.modifieddate::date) + sm.modifieddate::time)::timestamp\r\n                                WHEN sm.billdate IS NOT NULL AND sm.billdate::time <> '00:00:00'::time THEN\r\n                                    sm.billdate::timestamp\r\n                                ELSE\r\n                                    COALESCE(sm.billdate, sm.createddate, sm.invoicedate)::timestamp\r\n                            END,\r\n                            sm.billdate::timestamp\r\n                        ) AS trans_date,\r\n                        COALESCE(sm.billno, sm.invoiceno, sm.salescode::text) AS bill_no,\r\n                        'SALES' AS transaction_type,\r\n                        'ISSUE' AS movement_type,\r\n                        COALESCE(NULLIF(TRIM(sm.patientname::text), ''), CASE WHEN sm.customercode IS NOT NULL THEN 'Customer #' || sm.customercode::text ELSE NULL END, 'Cash Customer') AS particulars,\r\n                        COALESCE(NULLIF(sm.patientid::text, ''), sm.customercode::text, '') AS patient_id,\r\n                        COALESCE(NULLIF(TRIM(sm.patientname::text), ''), 'Cash Customer') AS patient_name,\r\n                        COALESCE(sm.mobileno::text, '') AS mobile_no,\r\n                        COALESCE(sm.consultant::text, '') AS doctor_name,\r\n                        UPPER(COALESCE(NULLIF(TRIM(sm.salestype::text), ''), 'COUNTER')) AS sales_type,\r\n                        sd.batchno AS batch_no,\r\n                        sd.expirydate AS expiry_date,\r\n                        0::numeric AS receive_qty,\r\n                        COALESCE(sd.quantity, 0)::numeric AS issue_qty,\r\n                        COALESCE(sd.rate, 0)::numeric AS rate,\r\n                        COALESCE(sd.totalamount, sd.amount, (COALESCE(sd.rate,0) * COALESCE(sd.quantity,0)))::numeric AS total_amount,\r\n                        COALESCE(NULLIF(sd.warehousecode::text, ''), NULLIF(sm.warehousecode::text, ''), NULLIF(sm.warehousefield::text, ''), '0') AS warehouse_code,\r\n                        COALESCE(NULLIF(wm.warehousename, ''), NULLIF(sm.warehousefield::text, ''), 'Main Store') AS warehouse_name\r\n                    FROM public.sales_detail sd\r\n                    JOIN public.sales_master sm ON sm.salescode = sd.salescode AND sm.tenantcode::text = sd.tenantcode::text\r\n                    LEFT JOIN public.warehouse_master wm\r\n                           ON wm.warehousecode::text = COALESCE(NULLIF(sd.warehousecode::text, ''), NULLIF(sm.warehousecode::text, ''), NULLIF(sm.warehousefield::text, ''))\r\n                          AND wm.tenantcode = sm.tenantcode\r\n                          AND COALESCE(wm.isdeleted, false) = false\r\n                    WHERE sd.itemcode = @itemcode\r\n                      AND (sd.tenantcode::text = @tenantcode::text OR TRIM(sd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND COALESCE(sm.deleted, false) = false\r\n                      AND (@batchno::text IS NULL OR sd.batchno = @batchno::text)\r\n                      AND (\r\n                          @salestype::text IS NULL OR @salestype = '' OR UPPER(@salestype) = 'ALL'\r\n                          OR (UPPER(@salestype) = 'OP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'OP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'OUTPATIENT%'))\r\n                          OR (UPPER(@salestype) = 'IP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'IP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'INPATIENT%'))\r\n                          OR (UPPER(@salestype) = 'COUNTER' AND (UPPER(COALESCE(sm.salestype,'')) LIKE '%COUNTER%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%WALKIN%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%CASH%' OR sm.salestype IS NULL OR TRIM(sm.salestype::text) = ''))\r\n                          OR UPPER(TRIM(COALESCE(sm.salestype,'')::text)) = UPPER(TRIM(@salestype))\r\n                      )\r\n                      AND (@warehousecode::text IS NULL OR sm.warehousefield::text = @warehousecode::text OR sm.warehousecode::text = @warehousecode::text OR sd.warehousecode::text = @warehousecode::text)\r\n                      AND (@fromdate::timestamp IS NULL OR COALESCE(sm.billdate, sm.invoicedate, sm.createddate) >= @fromdate::timestamp)\r\n                      AND (@todate::timestamp IS NULL OR COALESCE(sm.billdate, sm.invoicedate, sm.createddate) <= @todate::timestamp)\r\n\r\n                    UNION ALL\r\n\r\n                    -- 2. Sales Returns from Patients (RECEIVE)\r\n                    SELECT \r\n                        COALESCE(\r\n                            CASE \r\n                                WHEN srm.createddate IS NOT NULL AND srm.createddate::time <> '00:00:00'::time THEN \r\n                                    (COALESCE(srm.createddate::date, sm.billdate::date) + srm.createddate::time)::timestamp\r\n                                WHEN sm.createddate IS NOT NULL AND sm.createddate::time <> '00:00:00'::time THEN \r\n                                    (COALESCE(srm.createddate::date, sm.billdate::date) + sm.createddate::time)::timestamp\r\n                                ELSE\r\n                                    COALESCE(srm.createddate, sm.billdate, sm.createddate)::timestamp\r\n                            END,\r\n                            srm.createddate::timestamp\r\n                        ) AS trans_date,\r\n                        COALESCE(sm.billno, 'RET-' || srm.salesreturncode::text) AS bill_no,\r\n                        'SALES RETURN' AS transaction_type,\r\n                        'RECEIVE' AS movement_type,\r\n                        'Return - ' || COALESCE(NULLIF(TRIM(sm.patientname::text), ''), CASE WHEN srm.customercode IS NOT NULL THEN 'Customer #' || srm.customercode::text WHEN sm.customercode IS NOT NULL THEN 'Customer #' || sm.customercode::text ELSE NULL END, 'Cash Customer') AS particulars,\r\n                        COALESCE(NULLIF(sm.patientid::text, ''), srm.customercode::text, sm.customercode::text, '') AS patient_id,\r\n                        COALESCE(NULLIF(TRIM(sm.patientname::text), ''), 'Cash Customer') AS patient_name,\r\n                        COALESCE(sm.mobileno::text, '') AS mobile_no,\r\n                        COALESCE(sm.consultant::text, '') AS doctor_name,\r\n                        UPPER(COALESCE(NULLIF(TRIM(sm.salestype::text), ''), 'COUNTER')) AS sales_type,\r\n                        srm.batchno AS batch_no,\r\n                        sd.expirydate AS expiry_date,\r\n                        COALESCE(srm.totalqty, srm.returnqty, 0)::numeric AS receive_qty,\r\n                        0::numeric AS issue_qty,\r\n                        COALESCE(srm.rate, sd.rate, 0)::numeric AS rate,\r\n                        -(COALESCE(srm.amount, srm.refundamount, (COALESCE(srm.rate,0) * COALESCE(srm.totalqty,0))))::numeric AS total_amount,\r\n                        COALESCE(NULLIF(srm.warehousecode::text, ''), NULLIF(sm.warehousecode::text, ''), '0') AS warehouse_code,\r\n                        COALESCE(NULLIF(wm.warehousename, ''), 'Main Store') AS warehouse_name\r\n                    FROM public.sales_return_master srm\r\n                    LEFT JOIN public.sales_detail sd ON sd.salesdetailcode = srm.salesdetailcode AND (sd.tenantcode::text = srm.tenantcode::text OR TRIM(sd.tenantcode::text) = TRIM(srm.tenantcode::text) OR TRIM(LEADING '0' FROM sd.tenantcode::text) = TRIM(LEADING '0' FROM srm.tenantcode::text))\r\n                    LEFT JOIN public.sales_master sm ON sm.salescode = srm.salescode AND (sm.tenantcode::text = srm.tenantcode::text OR TRIM(sm.tenantcode::text) = TRIM(srm.tenantcode::text) OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM srm.tenantcode::text))\r\n                    LEFT JOIN public.warehouse_master wm\r\n                           ON wm.warehousecode::text = COALESCE(NULLIF(srm.warehousecode::text, ''), NULLIF(sm.warehousecode::text, ''))\r\n                          AND wm.tenantcode = srm.tenantcode\r\n                          AND COALESCE(wm.isdeleted, false) = false\r\n                    WHERE srm.itemcode = @itemcode\r\n                      AND (srm.tenantcode::text = @tenantcode::text OR TRIM(srm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM srm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND COALESCE(srm.deleted, false) = false\r\n                      AND (@batchno::text IS NULL OR srm.batchno = @batchno::text)\r\n                      AND (\r\n                          @salestype::text IS NULL OR @salestype = '' OR UPPER(@salestype) = 'ALL'\r\n                          OR (UPPER(@salestype) = 'OP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'OP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'OUTPATIENT%'))\r\n                          OR (UPPER(@salestype) = 'IP' AND (UPPER(COALESCE(sm.salestype,'')) LIKE 'IP%' OR UPPER(COALESCE(sm.salestype,'')) LIKE 'INPATIENT%'))\r\n                          OR (UPPER(@salestype) = 'COUNTER' AND (UPPER(COALESCE(sm.salestype,'')) LIKE '%COUNTER%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%WALKIN%' OR UPPER(COALESCE(sm.salestype,'')) LIKE '%CASH%' OR sm.salestype IS NULL OR TRIM(sm.salestype::text) = ''))\r\n                          OR UPPER(TRIM(COALESCE(sm.salestype,'')::text)) = UPPER(TRIM(@salestype))\r\n                      )\r\n                      AND (@warehousecode::text IS NULL OR COALESCE(srm.warehousecode::text, sm.warehousecode::text) = @warehousecode::text)\r\n                      AND (@fromdate::timestamp IS NULL OR COALESCE(srm.createddate, sm.billdate, sm.createddate) >= @fromdate::timestamp)\r\n                      AND (@todate::timestamp IS NULL OR COALESCE(srm.createddate, sm.billdate, sm.createddate) <= @todate::timestamp)\r\n\r\n                    UNION ALL\r\n\r\n                    -- 3. Purchases from Suppliers (RECEIVE)\r\n                    SELECT \r\n                        COALESCE(\r\n                            CASE \r\n                                WHEN pm.createddate IS NOT NULL AND pm.createddate::time <> '00:00:00'::time THEN \r\n                                    (COALESCE(pm.billdate::date, pm.createddate::date) + pm.createddate::time)::timestamp\r\n                                WHEN pm.billdate IS NOT NULL AND pm.billdate::time <> '00:00:00'::time THEN\r\n                                    pm.billdate::timestamp\r\n                                ELSE\r\n                                    COALESCE(pm.billdate, pm.invoicedate, pm.createddate)::timestamp\r\n                            END,\r\n                            pm.billdate::timestamp\r\n                        ) AS trans_date,\r\n                        COALESCE(pm.invoiceno, pm.billno, pm.purchasecode::text) AS bill_no,\r\n                        'PURCHASE' AS transaction_type,\r\n                        'RECEIVE' AS movement_type,\r\n                        COALESCE(vm.vendorname, 'Supplier Purchase') AS particulars,\r\n                        '' AS patient_id,\r\n                        '' AS patient_name,\r\n                        COALESCE(vm.phonenumber::text, '') AS mobile_no,\r\n                        '' AS doctor_name,\r\n                        'PURCHASE' AS sales_type,\r\n                        pd.batchno AS batch_no,\r\n                        pd.expirydate AS expiry_date,\r\n                        (COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1)))::numeric AS receive_qty,\r\n                        0::numeric AS issue_qty,\r\n                        COALESCE(pd.rate, 0)::numeric AS rate,\r\n                        COALESCE(pd.totalamount, pd.amount, (COALESCE(pd.rate,0) * COALESCE(pd.quantity,0)))::numeric AS total_amount,\r\n                        COALESCE(NULLIF(pd.warehousecode::text, ''), '0') AS warehouse_code,\r\n                        COALESCE(NULLIF(wm.warehousename, ''), 'Main Store') AS warehouse_name\r\n                    FROM public.purchase_detail pd\r\n                    JOIN public.purchase_master pm ON pm.purchasecode = pd.purchasecode AND pm.tenantcode::text = pd.tenantcode::text\r\n                    LEFT JOIN public.vendor_master vm ON vm.vendorcode = pm.vendorcode AND vm.tenantcode::text = pm.tenantcode::text\r\n                    LEFT JOIN public.warehouse_master wm\r\n                           ON wm.warehousecode::text = pd.warehousecode::text\r\n                          AND wm.tenantcode = pd.tenantcode\r\n                          AND COALESCE(wm.isdeleted, false) = false\r\n                    WHERE pd.itemcode = @itemcode\r\n                      AND (pd.tenantcode::text = @tenantcode::text OR TRIM(pd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM pd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND COALESCE(pm.deleted, false) = false\r\n                      AND (@batchno::text IS NULL OR pd.batchno = @batchno::text)\r\n                      AND (@warehousecode::text IS NULL OR pd.warehousecode IS NULL OR pd.warehousecode::text = @warehousecode::text)\r\n                      AND (@salestype IS NULL)\r\n                      AND (@fromdate::timestamp IS NULL OR COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @fromdate::timestamp)\r\n                      AND (@todate::timestamp IS NULL OR COALESCE(pm.billdate, pm.invoicedate, pm.createddate) <= @todate::timestamp)\r\n\r\n                    UNION ALL\r\n\r\n                    -- 4. Purchase Returns to Suppliers (ISSUE)\r\n                    SELECT \r\n                        prm.createddate::timestamp AS trans_date,\r\n                        'PRET-' || prm.purchasereturncode::text AS bill_no,\r\n                        'PURCHASE RETURN' AS transaction_type,\r\n                        'ISSUE' AS movement_type,\r\n                        COALESCE(vm.vendorname, 'Supplier Return') AS particulars,\r\n                        '' AS patient_id,\r\n                        '' AS patient_name,\r\n                        COALESCE(vm.phonenumber::text, '') AS mobile_no,\r\n                        '' AS doctor_name,\r\n                        'PURCHASE RETURN' AS sales_type,\r\n                        prm.batchno AS batch_no,\r\n                        NULL::timestamp AS expiry_date,\r\n                        0::numeric AS receive_qty,\r\n                        COALESCE(prm.totalqty, prm.returnqty, 0)::numeric AS issue_qty,\r\n                        COALESCE(prm.rate, 0)::numeric AS rate,\r\n                        -(COALESCE(prm.amount, 0))::numeric AS total_amount,\r\n                        COALESCE(NULLIF(prm.warehousecode::text, ''), '0') AS warehouse_code,\r\n                        COALESCE(NULLIF(wm.warehousename, ''), 'Main Store') AS warehouse_name\r\n                    FROM public.purchase_return_master prm\r\n                    LEFT JOIN public.vendor_master vm ON vm.vendorcode = prm.vendorcode AND vm.tenantcode::text = prm.tenantcode::text\r\n                    LEFT JOIN public.warehouse_master wm\r\n                           ON wm.warehousecode::text = prm.warehousecode::text\r\n                          AND wm.tenantcode = prm.tenantcode\r\n                          AND COALESCE(wm.isdeleted, false) = false\r\n                    WHERE prm.itemcode = @itemcode\r\n                      AND (prm.tenantcode::text = @tenantcode::text OR TRIM(prm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM prm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND COALESCE(prm.deleted, false) = false\r\n                      AND (@batchno::text IS NULL OR prm.batchno = @batchno::text)\r\n                      AND (@warehousecode::text IS NULL OR prm.warehousecode IS NULL OR prm.warehousecode::text = @warehousecode::text)\r\n                      AND (@salestype IS NULL)\r\n                      AND (@fromdate::timestamp IS NULL OR prm.createddate >= @fromdate::timestamp)\r\n                      AND (@todate::timestamp IS NULL OR prm.createddate <= @todate::timestamp)\r\n\r\n                    UNION ALL\r\n\r\n                    -- 5. Stock Adjustments\r\n                    SELECT\r\n                        COALESCE(sal.adjustmentdate, sal.createddate)::timestamp AS trans_date,\r\n                        'ADJ-' || COALESCE(sal.adjustmentlogcode::text, sal.stockcode::text) AS bill_no,\r\n                        'STOCK ADJUSTMENT' AS transaction_type,\r\n                        CASE WHEN (COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0)) >= 0 THEN 'RECEIVE' ELSE 'ISSUE' END AS movement_type,\r\n                        COALESCE(NULLIF(TRIM(sal.adjustmenttype), ''), 'ADJUSTMENT')\r\n                            || CASE WHEN NULLIF(TRIM(sal.adjustmentreason), '') IS NOT NULL THEN ' - ' || TRIM(sal.adjustmentreason) ELSE '' END\r\n                            || CASE WHEN NULLIF(TRIM(sal.remarks), '') IS NOT NULL THEN ' (' || TRIM(sal.remarks) || ')' ELSE '' END AS particulars,\r\n                        '' AS patient_id,\r\n                        '' AS patient_name,\r\n                        '' AS mobile_no,\r\n                        '' AS doctor_name,\r\n                        'ADJUSTMENT' AS sales_type,\r\n                        sal.batchno AS batch_no,\r\n                        NULL::timestamp AS expiry_date,\r\n                        CASE WHEN (COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0)) > 0 THEN (COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0)) ELSE 0 END::numeric AS receive_qty,\r\n                        CASE WHEN (COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0)) < 0 THEN (COALESCE(sal.beforeqty, 0) - COALESCE(sal.afterqty, 0)) ELSE 0 END::numeric AS issue_qty,\r\n                        COALESCE(sal.unitcost, 0)::numeric AS rate,\r\n                        COALESCE(sal.stockvalue, 0)::numeric AS total_amount,\r\n                        COALESCE(NULLIF(sal.warehousecode::text, ''), '0') AS warehouse_code,\r\n                        COALESCE(NULLIF(wm.warehousename, ''), 'Main Store') AS warehouse_name\r\n                    FROM public.stock_adjustment_log sal\r\n                    LEFT JOIN public.warehouse_master wm\r\n                           ON wm.warehousecode::text = sal.warehousecode::text\r\n                          AND wm.tenantcode = sal.tenantcode\r\n                          AND COALESCE(wm.isdeleted, false) = false\r\n                    WHERE sal.itemcode = @itemcode\r\n                      AND (sal.tenantcode::text = @tenantcode::text OR TRIM(sal.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sal.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND COALESCE(sal.deleted, false) = false\r\n                      AND (@batchno::text IS NULL OR sal.batchno = @batchno::text)\r\n                      AND (@warehousecode::text IS NULL OR sal.warehousecode::text = @warehousecode::text)\r\n                      AND (@salestype IS NULL)\r\n                      AND (@fromdate::timestamp IS NULL OR COALESCE(sal.adjustmentdate, sal.createddate) >= @fromdate::timestamp)\r\n                      AND (@todate::timestamp IS NULL OR COALESCE(sal.adjustmentdate, sal.createddate) <= @todate::timestamp)\r\n\r\n                    UNION ALL\r\n\r\n                    -- 6. Stock Transfer Out (ISSUE from source store)\r\n                    SELECT\r\n                        COALESCE(stm.transferdate, stm.createddate)::timestamp AS trans_date,\r\n                        COALESCE(NULLIF(TRIM(stm.transferno), ''), 'TRF-' || stm.transfercode::text) AS bill_no,\r\n                        'TRANSFER OUT' AS transaction_type,\r\n                        'ISSUE' AS movement_type,\r\n                        'Transfer Out -> ' || COALESCE(NULLIF(wm_to.warehousename, ''), 'Store #' || stm.towarehousecode::text)\r\n                            || CASE WHEN NULLIF(TRIM(stm.reason), '') IS NOT NULL THEN ' (' || TRIM(stm.reason) || ')' ELSE '' END AS particulars,\r\n                        '' AS patient_id,\r\n                        '' AS patient_name,\r\n                        '' AS mobile_no,\r\n                        '' AS doctor_name,\r\n                        'TRANSFER OUT' AS sales_type,\r\n                        std.batchno AS batch_no,\r\n                        std.expirydate::timestamp AS expiry_date,\r\n                        0::numeric AS receive_qty,\r\n                        COALESCE(std.transferqty, 0)::numeric AS issue_qty,\r\n                        COALESCE(std.unitcost, 0)::numeric AS rate,\r\n                        COALESCE(std.stockvalue, 0)::numeric AS total_amount,\r\n                        COALESCE(NULLIF(stm.fromwarehousecode::text, ''), '0') AS warehouse_code,\r\n                        COALESCE(NULLIF(wm_from.warehousename, ''), 'Main Store') AS warehouse_name\r\n                    FROM public.stock_transfer_detail std\r\n                    JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode::text = std.tenantcode::text\r\n                    LEFT JOIN public.warehouse_master wm_from\r\n                           ON wm_from.warehousecode::text = stm.fromwarehousecode::text\r\n                          AND wm_from.tenantcode = stm.tenantcode\r\n                          AND COALESCE(wm_from.isdeleted, false) = false\r\n                    LEFT JOIN public.warehouse_master wm_to\r\n                           ON wm_to.warehousecode::text = stm.towarehousecode::text\r\n                          AND wm_to.tenantcode = stm.tenantcode\r\n                          AND COALESCE(wm_to.isdeleted, false) = false\r\n                    WHERE std.itemcode = @itemcode\r\n                      AND (std.tenantcode::text = @tenantcode::text OR TRIM(std.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM std.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND UPPER(COALESCE(stm.status, '')) IN ('IN_TRANSIT', 'RECEIVED', 'COMPLETED', 'DISPATCHED', 'APPROVED')\r\n                      AND (@batchno::text IS NULL OR std.batchno = @batchno::text)\r\n                      AND (@warehousecode::text IS NULL OR stm.fromwarehousecode::text = @warehousecode::text)\r\n                      AND (@salestype IS NULL)\r\n                      AND (@fromdate::timestamp IS NULL OR COALESCE(stm.transferdate, stm.createddate) >= @fromdate::timestamp)\r\n                      AND (@todate::timestamp IS NULL OR COALESCE(stm.transferdate, stm.createddate) <= @todate::timestamp)\r\n\r\n                    UNION ALL\r\n\r\n                    -- 7. Stock Transfer In (RECEIVE into destination store)\r\n                    SELECT\r\n                        COALESCE(stm.transferdate, stm.createddate)::timestamp AS trans_date,\r\n                        COALESCE(NULLIF(TRIM(stm.transferno), ''), 'TRF-' || stm.transfercode::text) AS bill_no,\r\n                        'TRANSFER IN' AS transaction_type,\r\n                        'RECEIVE' AS movement_type,\r\n                        'Transfer In <- ' || COALESCE(NULLIF(wm_from.warehousename, ''), 'Store #' || stm.fromwarehousecode::text)\r\n                            || CASE WHEN NULLIF(TRIM(stm.reason), '') IS NOT NULL THEN ' (' || TRIM(stm.reason) || ')' ELSE '' END AS particulars,\r\n                        '' AS patient_id,\r\n                        '' AS patient_name,\r\n                        '' AS mobile_no,\r\n                        '' AS doctor_name,\r\n                        'TRANSFER IN' AS sales_type,\r\n                        std.batchno AS batch_no,\r\n                        std.expirydate::timestamp AS expiry_date,\r\n                        COALESCE(std.transferqty, 0)::numeric AS receive_qty,\r\n                        0::numeric AS issue_qty,\r\n                        COALESCE(std.unitcost, 0)::numeric AS rate,\r\n                        COALESCE(std.stockvalue, 0)::numeric AS total_amount,\r\n                        COALESCE(NULLIF(stm.towarehousecode::text, ''), '0') AS warehouse_code,\r\n                        COALESCE(NULLIF(wm_to.warehousename, ''), 'Main Store') AS warehouse_name\r\n                    FROM public.stock_transfer_detail std\r\n                    JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode::text = std.tenantcode::text\r\n                    LEFT JOIN public.warehouse_master wm_from\r\n                           ON wm_from.warehousecode::text = stm.fromwarehousecode::text\r\n                          AND wm_from.tenantcode = stm.tenantcode\r\n                          AND COALESCE(wm_from.isdeleted, false) = false\r\n                    LEFT JOIN public.warehouse_master wm_to\r\n                           ON wm_to.warehousecode::text = stm.towarehousecode::text\r\n                          AND wm_to.tenantcode = stm.tenantcode\r\n                          AND COALESCE(wm_to.isdeleted, false) = false\r\n                    WHERE std.itemcode = @itemcode\r\n                      AND (std.tenantcode::text = @tenantcode::text OR TRIM(std.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM std.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                      AND UPPER(COALESCE(stm.status, '')) IN ('RECEIVED', 'COMPLETED')\r\n                      AND (@batchno::text IS NULL OR std.batchno = @batchno::text)\r\n                      AND (@warehousecode::text IS NULL OR stm.towarehousecode::text = @warehousecode::text)\r\n                      AND (@salestype IS NULL)\r\n                      AND (@fromdate::timestamp IS NULL OR COALESCE(stm.transferdate, stm.createddate) >= @fromdate::timestamp)\r\n                      AND (@todate::timestamp IS NULL OR COALESCE(stm.transferdate, stm.createddate) <= @todate::timestamp)\r\n                ) raw_trans\r\n                ORDER BY trans_date ASC, bill_no ASC;";
		List<ItemSalesReportRowDto> transactions = (await db.QueryAsync<ItemSalesReportRowDto>(transSql, p)).ToList();
		string storeStockSql = "\r\n                SELECT\r\n                    COALESCE(NULLIF(sm.warehousecode::text, ''), '0') AS warehouse_code,\r\n                    COALESCE(NULLIF(wm.warehousename, ''), 'Main Store') AS warehouse_name,\r\n                    COALESCE(SUM(sm.openingstock), 0)::numeric AS init_opening,\r\n                    COALESCE(SUM(sm.closingstock), 0)::numeric AS current_stock\r\n                FROM public.stock_master sm\r\n                LEFT JOIN public.warehouse_master wm\r\n                       ON wm.warehousecode::text = sm.warehousecode::text\r\n                      AND wm.tenantcode = sm.tenantcode\r\n                      AND COALESCE(wm.isdeleted, false) = false\r\n                WHERE sm.itemcode = @itemcode\r\n                  AND (sm.tenantcode::text = @tenantcode::text OR TRIM(sm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                  AND COALESCE(sm.deleted, false) = false\r\n                  AND (@batchno::text IS NULL OR TRIM(COALESCE(sm.batchno, '')) = @batchno::text)\r\n                  AND (@warehousecode::text IS NULL OR sm.warehousecode::text = @warehousecode::text)\r\n                GROUP BY COALESCE(NULLIF(sm.warehousecode::text, ''), '0'), COALESCE(NULLIF(wm.warehousename, ''), 'Main Store');";
		List<(string warehouse_code, string warehouse_name, decimal init_opening, decimal current_stock)> storeStockRows = (await db.QueryAsync<(string, string, decimal, decimal)>(storeStockSql, p)).ToList();
		Dictionary<string, decimal> storeDeltaSinceFrom = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
		if (fromUtc.HasValue & isAllSalesType)
		{
			string storeDeltaSql = "\r\n                    SELECT warehouse_code, SUM(delta)::numeric AS net_delta FROM (\r\n                        SELECT COALESCE(NULLIF(pd.warehousecode::text, ''), '0') AS warehouse_code,\r\n                               SUM(COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1))) AS delta\r\n                        FROM public.purchase_detail pd\r\n                        JOIN public.purchase_master pm ON pm.purchasecode = pd.purchasecode AND pm.tenantcode::text = pd.tenantcode::text\r\n                        WHERE pd.itemcode = @itemcode\r\n                          AND (pd.tenantcode::text = @tenantcode::text OR TRIM(pd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM pd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                          AND COALESCE(pm.deleted, false) = false\r\n                          AND (@batchno::text IS NULL OR TRIM(COALESCE(pd.batchno, '')) = @batchno::text)\r\n                          AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @fromdate::timestamp\r\n                        GROUP BY 1\r\n                        UNION ALL\r\n                        SELECT COALESCE(NULLIF(prm.warehousecode::text, ''), '0') AS warehouse_code,\r\n                               -SUM(COALESCE(prm.totalqty, prm.returnqty, 0)) AS delta\r\n                        FROM public.purchase_return_master prm\r\n                        WHERE prm.itemcode = @itemcode\r\n                          AND (prm.tenantcode::text = @tenantcode::text OR TRIM(prm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM prm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                          AND COALESCE(prm.deleted, false) = false\r\n                          AND (@batchno::text IS NULL OR TRIM(COALESCE(prm.batchno, '')) = @batchno::text)\r\n                          AND prm.createddate >= @fromdate::timestamp\r\n                        GROUP BY 1\r\n                        UNION ALL\r\n                        SELECT COALESCE(NULLIF(srm.warehousecode::text, ''), NULLIF(sm.warehousecode::text, ''), '0') AS warehouse_code,\r\n                               SUM(COALESCE(srm.totalqty, srm.returnqty, 0)) AS delta\r\n                        FROM public.sales_return_master srm\r\n                        LEFT JOIN public.sales_master sm ON sm.salescode = srm.salescode AND sm.tenantcode::text = srm.tenantcode::text\r\n                        WHERE srm.itemcode = @itemcode\r\n                          AND (srm.tenantcode::text = @tenantcode::text OR TRIM(srm.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM srm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                          AND COALESCE(srm.deleted, false) = false\r\n                          AND (@batchno::text IS NULL OR TRIM(COALESCE(srm.batchno, '')) = @batchno::text)\r\n                          AND COALESCE(srm.createddate, sm.billdate, sm.createddate) >= @fromdate::timestamp\r\n                        GROUP BY 1\r\n                        UNION ALL\r\n                        SELECT COALESCE(NULLIF(sd.warehousecode::text, ''), NULLIF(sm.warehousecode::text, ''), NULLIF(sm.warehousefield::text, ''), '0') AS warehouse_code,\r\n                               -SUM(COALESCE(sd.quantity, 0)) AS delta\r\n                        FROM public.sales_detail sd\r\n                        JOIN public.sales_master sm ON sm.salescode = sd.salescode AND sm.tenantcode::text = sd.tenantcode::text\r\n                        WHERE sd.itemcode = @itemcode\r\n                          AND (sd.tenantcode::text = @tenantcode::text OR TRIM(sd.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                          AND COALESCE(sm.deleted, false) = false\r\n                          AND (@batchno::text IS NULL OR TRIM(COALESCE(sd.batchno, '')) = @batchno::text)\r\n                          AND COALESCE(sm.billdate, sm.invoicedate, sm.createddate) >= @fromdate::timestamp\r\n                        GROUP BY 1\r\n                        UNION ALL\r\n                        SELECT COALESCE(NULLIF(sal.warehousecode::text, ''), '0') AS warehouse_code,\r\n                               SUM(COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0)) AS delta\r\n                        FROM public.stock_adjustment_log sal\r\n                        WHERE sal.itemcode = @itemcode\r\n                          AND (sal.tenantcode::text = @tenantcode::text OR TRIM(sal.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM sal.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                          AND COALESCE(sal.deleted, false) = false\r\n                          AND (@batchno::text IS NULL OR TRIM(COALESCE(sal.batchno, '')) = @batchno::text)\r\n                          AND COALESCE(sal.adjustmentdate, sal.createddate) >= @fromdate::timestamp\r\n                        GROUP BY 1\r\n                        UNION ALL\r\n                        SELECT COALESCE(NULLIF(stm.fromwarehousecode::text, ''), '0') AS warehouse_code,\r\n                               -SUM(COALESCE(std.transferqty, 0)) AS delta\r\n                        FROM public.stock_transfer_detail std\r\n                        JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode::text = std.tenantcode::text\r\n                        WHERE std.itemcode = @itemcode\r\n                          AND (std.tenantcode::text = @tenantcode::text OR TRIM(std.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM std.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                          AND UPPER(COALESCE(stm.status, '')) IN ('IN_TRANSIT', 'RECEIVED', 'COMPLETED', 'DISPATCHED', 'APPROVED')\r\n                          AND (@batchno::text IS NULL OR TRIM(COALESCE(std.batchno, '')) = @batchno::text)\r\n                          AND COALESCE(stm.transferdate, stm.createddate) >= @fromdate::timestamp\r\n                        GROUP BY 1\r\n                        UNION ALL\r\n                        SELECT COALESCE(NULLIF(stm.towarehousecode::text, ''), '0') AS warehouse_code,\r\n                               SUM(COALESCE(std.transferqty, 0)) AS delta\r\n                        FROM public.stock_transfer_detail std\r\n                        JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode::text = std.tenantcode::text\r\n                        WHERE std.itemcode = @itemcode\r\n                          AND (std.tenantcode::text = @tenantcode::text OR TRIM(std.tenantcode::text) = TRIM(@tenantcode::text) OR TRIM(LEADING '0' FROM std.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                          AND UPPER(COALESCE(stm.status, '')) IN ('RECEIVED', 'COMPLETED')\r\n                          AND (@batchno::text IS NULL OR TRIM(COALESCE(std.batchno, '')) = @batchno::text)\r\n                          AND COALESCE(stm.transferdate, stm.createddate) >= @fromdate::timestamp\r\n                        GROUP BY 1\r\n                    ) d\r\n                    GROUP BY warehouse_code;";
			foreach (var d in await db.QueryAsync<(string, decimal)>(storeDeltaSql, p))
			{
				storeDeltaSinceFrom[d.Item1] = d.Item2;
			}
		}
		List<ItemSalesStoreSectionDto> storeSections = new List<ItemSalesStoreSectionDto>();
		List<string> allStoreKeys = storeStockRows.Select(((string warehouse_code, string warehouse_name, decimal init_opening, decimal current_stock) s) => s.warehouse_code).Concat(transactions.Select((ItemSalesReportRowDto t) => string.IsNullOrWhiteSpace(t.warehouse_code) ? "0" : t.warehouse_code)).Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		foreach (string whKey in allStoreKeys)
		{
			(string warehouse_code, string warehouse_name, decimal init_opening, decimal current_stock) stockInfo = storeStockRows.FirstOrDefault(((string warehouse_code, string warehouse_name, decimal init_opening, decimal current_stock) s) => string.Equals(s.warehouse_code, whKey, StringComparison.OrdinalIgnoreCase));
			List<ItemSalesReportRowDto> whTx = (from t in transactions
				where string.Equals(string.IsNullOrWhiteSpace(t.warehouse_code) ? "0" : t.warehouse_code, whKey, StringComparison.OrdinalIgnoreCase)
				orderby t.trans_date, t.bill_no
				select t).ToList();
			string whName = ((!string.IsNullOrWhiteSpace(stockInfo.warehouse_name)) ? stockInfo.warehouse_name : (whTx.FirstOrDefault()?.warehouse_name ?? "Main Store"));
			decimal whOpening = ((fromUtc.HasValue & isAllSalesType) ? (stockInfo.current_stock - (storeDeltaSinceFrom.TryGetValue(whKey, out var dl) ? dl : 0m)) : stockInfo.init_opening);
			decimal whRun = whOpening;
			decimal whRecv = 0m;
			decimal whIss = 0m;
			decimal whSalesAmt = 0m;
			List<ItemSalesReportRowDto> clonedTx = new List<ItemSalesReportRowDto>();
			foreach (ItemSalesReportRowDto row in whTx)
			{
				whRun += row.receive_qty - row.issue_qty;
				whRecv += row.receive_qty;
				whIss += row.issue_qty;
				if (row.transaction_type == "SALES" || row.transaction_type == "SALES RETURN")
				{
					whSalesAmt += row.total_amount;
				}
				clonedTx.Add(new ItemSalesReportRowDto
				{
					trans_date = row.trans_date,
					bill_no = row.bill_no,
					transaction_type = row.transaction_type,
					movement_type = row.movement_type,
					particulars = row.particulars,
					patient_id = row.patient_id,
					patient_name = row.patient_name,
					mobile_no = row.mobile_no,
					doctor_name = row.doctor_name,
					sales_type = row.sales_type,
					batch_no = row.batch_no,
					expiry_date = row.expiry_date,
					receive_qty = row.receive_qty,
					issue_qty = row.issue_qty,
					balance_qty = whRun,
					rate = row.rate,
					total_amount = row.total_amount,
					warehouse_code = whKey,
					warehouse_name = whName
				});
			}
			if (whTx.Count > 0 || whOpening != 0m || stockInfo.current_stock != 0m)
			{
				storeSections.Add(new ItemSalesStoreSectionDto
				{
					warehouse_code = whKey,
					warehouse_name = whName,
					opening_balance = whOpening,
					total_received = whRecv,
					total_issued = whIss,
					closing_balance = whRun,
					total_sales_amount = whSalesAmt,
					current_stock = stockInfo.current_stock,
					transactions = clonedTx
				});
			}
		}
		storeSections = storeSections.OrderBy((ItemSalesStoreSectionDto s) => s.warehouse_name).ToList();
		decimal runningBalance = openingBalance;
		decimal totalReceived = 0m;
		decimal totalIssued = 0m;
		decimal totalSalesAmount = 0m;
		foreach (ItemSalesReportRowDto row2 in transactions)
		{
			decimal num = (row2.balance_qty = runningBalance + row2.receive_qty - row2.issue_qty);
			runningBalance = num;
			totalReceived += row2.receive_qty;
			totalIssued += row2.issue_qty;
			if (row2.transaction_type == "SALES" || row2.transaction_type == "SALES RETURN")
			{
				totalSalesAmount += row2.total_amount;
			}
		}
		return new ItemSalesReportResponse
		{
			Item = item,
			Summary = new ItemSalesReportSummary
			{
				opening_balance = openingBalance,
				total_received = totalReceived,
				total_issued = totalIssued,
				closing_balance = runningBalance,
				total_sales_amount = totalSalesAmount
			},
			Transactions = transactions,
			StoreWise = storeSections
		};
	}

	public async Task<string?> GetItemPatientSalesReportPDF(long itemcode, DateTime? fromdate, DateTime? todate, string? batchno, string? salestype, long? warehousecode, string tenant_code)
	{
		try
		{
			ItemSalesReportResponse data = await GetItemPatientSalesReport(itemcode, fromdate, todate, batchno, salestype, warehousecode, tenant_code);
			if (data == null)
			{
				return null;
			}
			warehouse_master warehouse = new warehouse_master();
			if (warehousecode.HasValue && warehousecode.Value > 0)
			{
				using IDbConnection dbInv = new NpgsqlConnection(_config.GetConnectionString("inventory_conn"));
				string sqlWh = "SELECT * FROM public.warehouse_master WHERE warehousecode = @warehousecode LIMIT 1";
				warehouse = (await dbInv.QueryFirstOrDefaultAsync<warehouse_master>(sqlWh, new { warehousecode })) ?? new warehouse_master();
			}
			object companyInfo = null;
			byte[] logoImage = null;
			using (IDbConnection db = new NpgsqlConnection(_conn))
			{
				string sqlCompany = "SELECT * FROM mastertenant.tenants WHERE (tenant_code::text = @tenant_code::text OR TRIM(tenant_code::text) = TRIM(@tenant_code::text) OR TRIM(LEADING '0' FROM tenant_code::text) = TRIM(LEADING '0' FROM @tenant_code::text)) LIMIT 1";
				companyInfo = await db.QueryFirstOrDefaultAsync(sqlCompany, new { tenant_code });
				try
				{
					string sqlLogo = "SELECT file_data FROM mastertenant.upload_file WHERE (tenant_code::text = @tenant_code::text OR TRIM(tenant_code::text) = TRIM(@tenant_code::text) OR TRIM(LEADING '0' FROM tenant_code::text) = TRIM(LEADING '0' FROM @tenant_code::text)) AND is_deleted = false ORDER BY id DESC LIMIT 1";
					logoImage = await db.QueryFirstOrDefaultAsync<byte[]>(sqlLogo, new { tenant_code });
				}
				catch
				{
				}
			}
			int sno = 1;
			ItemPatientSalesReportPdfModel reportModel = new ItemPatientSalesReportPdfModel
			{
				Header = new ItemSalesReportHeaderInfo
				{
					CompanyName = ((dynamic)companyInfo)?.legal_name,
					BranchName = (warehouse.warehousename ?? ((dynamic)companyInfo)?.legal_name),
					CompanyAddress = ((dynamic)companyInfo)?.address_line1,
					CompanyContactNo = ((dynamic)companyInfo)?.contact_number,
					CompanyEmail = ((dynamic)companyInfo)?.contact_email,
					LogoImage = logoImage,
					PharmacyName = ((dynamic)companyInfo)?.legal_name,
					LicenseNo = warehouse.pharmacyregistrationno,
					PharmacyRCNo = warehouse.pharmacyregistrationno,
					GSTNo = warehouse.gstno,
					MSMENo = warehouse.msmeno,
					Address = ((dynamic)companyInfo)?.address_line1,
					Branch = warehouse.warehousename,
					WarehouseCode = warehouse.warehousecode,
					PeriodFrom = (fromdate ?? DateTime.Today.AddMonths(-1)),
					PeriodTo = (todate ?? DateTime.Today),
					GeneratedDate = DateTime.Now,
					ItemCode = data.Item.itemcode,
					ItemName = data.Item.itemname,
					DrugName = data.Item.drugname,
					Packaging = data.Item.packaging,
					PackSize = data.Item.packsize,
					Mrp = data.Item.mrp,
					SalesRate = data.Item.salesrate,
					PurchaseRate = data.Item.purchaserate,
					CurrentStock = data.Item.currentstock,
					GstPercentage = data.Item.gstpercentage
				},
				Summary = new ItemSalesReportSummaryInfo
				{
					OpeningBalance = data.Summary.opening_balance,
					TotalReceived = data.Summary.total_received,
					TotalIssued = data.Summary.total_issued,
					ClosingBalance = data.Summary.closing_balance,
					TotalSalesAmount = data.Summary.total_sales_amount
				},
				Transactions = data.Transactions.Select((ItemSalesReportRowDto t) => new ItemSalesReportRowInfo
				{
					SNo = sno++,
					TransDate = t.trans_date,
					BillNo = t.bill_no,
					TransactionType = t.transaction_type,
					MovementType = t.movement_type,
					Particulars = t.particulars,
					PatientId = t.patient_id,
					PatientName = t.patient_name,
					MobileNo = t.mobile_no,
					DoctorName = t.doctor_name,
					SalesType = t.sales_type,
					BatchNo = t.batch_no,
					ExpiryDate = t.expiry_date,
					ReceiveQty = t.receive_qty,
					IssueQty = t.issue_qty,
					BalanceQty = t.balance_qty,
					Rate = t.rate,
					TotalAmount = t.total_amount,
					WarehouseCode = t.warehouse_code,
					WarehouseName = t.warehouse_name
				}).ToList(),
				StoreWise = data.StoreWise.Select((ItemSalesStoreSectionDto s) =>
				{
					int sNo = 1;
					return new ItemSalesStoreSectionInfo
					{
						WarehouseCode = s.warehouse_code,
						WarehouseName = s.warehouse_name,
						OpeningBalance = s.opening_balance,
						TotalReceived = s.total_received,
						TotalIssued = s.total_issued,
						ClosingBalance = s.closing_balance,
						TotalSalesAmount = s.total_sales_amount,
						CurrentStock = s.current_stock,
						Transactions = s.transactions.Select((ItemSalesReportRowDto t) => new ItemSalesReportRowInfo
						{
							SNo = sNo++,
							TransDate = t.trans_date,
							BillNo = t.bill_no,
							TransactionType = t.transaction_type,
							MovementType = t.movement_type,
							Particulars = t.particulars,
							PatientId = t.patient_id,
							PatientName = t.patient_name,
							MobileNo = t.mobile_no,
							DoctorName = t.doctor_name,
							SalesType = t.sales_type,
							BatchNo = t.batch_no,
							ExpiryDate = t.expiry_date,
							ReceiveQty = t.receive_qty,
							IssueQty = t.issue_qty,
							BalanceQty = t.balance_qty,
							Rate = t.rate,
							TotalAmount = t.total_amount,
							WarehouseCode = t.warehouse_code,
							WarehouseName = t.warehouse_name
						}).ToList()
					};
				}).ToList()
			};
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			string json = JsonSerializer.Serialize(reportModel);
			StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
			HttpResponseMessage response = await client.PostAsync("/api/ItemPatientSalesReport/getitempatientsalesreport", content);
			if (!response.IsSuccessStatusCode)
			{
				string error = await response.Content.ReadAsStringAsync();
				throw new Exception($"Report server error {response.StatusCode}: {error}");
			}
			return (await response.Content.ReadAsStringAsync()).Trim('"');
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("GetItemPatientSalesReportPDF Exception: " + ex3.Message);
			throw;
		}
	}

	public async Task<string> GetAccountClosureReportPDF(DateTime fromdate, DateTime todate, string tenant_code, string? dept = "all", int? branchcode = null, bool? isletterhead = false)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			DateTime fromDateOnly = fromdate.Date;
			DateTime toDateOnly = todate.Date.AddDays(1.0).AddTicks(-1L);
			dynamic companyInfo = await db.QueryFirstOrDefaultAsync<object>("SELECT t.legal_name, bm.name AS branch_name,\r\n                             CONCAT_WS(', ', NULLIF(t.address_line1, ''), NULLIF(t.address_line2, ''), NULLIF(t.city, ''), NULLIF(t.state, ''), NULLIF(t.pincode, '')) AS address,\r\n                             t.contact_number, t.contact_email, t.logo_url\r\n                      FROM mastertenant.tenants t\r\n                      LEFT JOIN mastertenant.branch_master bm ON bm.tenant_code = t.tenant_code AND (bm.bh_code = @branchcode OR @branchcode IS NULL)\r\n                      WHERE t.tenant_code = @tenant_code LIMIT 1", new { tenant_code, branchcode });
			byte[] logoBytes = null;
			if (!string.IsNullOrWhiteSpace((string)companyInfo?.logo_url))
			{
				try
				{
					string lUrl = companyInfo.logo_url;
					if (File.Exists(lUrl))
					{
						logoBytes = await File.ReadAllBytesAsync(lUrl);
					}
				}
				catch
				{
				}
			}
			AccountClosureReportRequest reportModel = new AccountClosureReportRequest
			{
				tenant_code = tenant_code,
				fromdate = fromdate,
				todate = todate,
				dept = (dept ?? "all"),
				branchcode = branchcode,
				BranchName = companyInfo?.branch_name,
				CompanyName = companyInfo?.legal_name,
				CompanyAddress = companyInfo?.address,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email,
				LogoImage = logoBytes
			};
			object opStats = await db.QueryFirstOrDefaultAsync<object>("SELECT \r\n                        COUNT(*)::int AS op_total,\r\n                        COUNT(CASE WHEN LOWER(COALESCE(visit_type, '')) = 'new' THEN 1 END)::int AS op_new,\r\n                        COUNT(CASE WHEN LOWER(COALESCE(visit_type, '')) != 'new' THEN 1 END)::int AS op_revisit\r\n                      FROM op_registration\r\n                      WHERE (tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND visit_date >= @fromDateOnly::date AND visit_date <= @toDateOnly::date\r\n                        AND COALESCE(isdeleted, false) = false", new { tenant_code, fromDateOnly, toDateOnly });
			object ipStats = await db.QueryFirstOrDefaultAsync<object>("SELECT \r\n                        COUNT(*)::int AS ip_admit,\r\n                        COUNT(CASE WHEN dischargedate IS NOT NULL AND dischargedate >= @fromdate AND dischargedate <= @todate THEN 1 END)::int AS ip_discharges,\r\n                        COUNT(CASE WHEN admitdate <= @todate AND (dischargedate IS NULL OR dischargedate > @todate) THEN 1 END)::int AS ip_active\r\n                      FROM ip_registration\r\n                      WHERE (tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND admitdate >= @fromdate AND admitdate <= @todate\r\n                        AND COALESCE(isdeleted, false) = false", new { tenant_code, fromdate, todate });
			object hospCharges = await db.QueryFirstOrDefaultAsync<object>("SELECT \r\n                        COALESCE(SUM(CASE WHEN entrytype IN ('TOKEN', 'REGISTRATION') THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS token_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype = 'CONSULTATION' THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS consult_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype = 'SERVICE' THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS service_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype = 'DRESSING' THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS dressing_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype = 'OBSERVATION' THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS observe_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype = 'ROOMRENT' THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS room_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype IN ('IP_SERVICE', 'NURSING') THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS nursing_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype LIKE 'OT_%' THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS procedure_amt,\r\n                        COALESCE(SUM(CASE WHEN entrytype NOT IN ('TOKEN', 'REGISTRATION', 'CONSULTATION', 'SERVICE', 'DRESSING', 'OBSERVATION', 'ROOMRENT', 'IP_SERVICE', 'NURSING') AND entrytype NOT LIKE 'OT_%' THEN COALESCE(amount, 0) ELSE 0 END), 0)::float8 AS other_amt,\r\n                        COALESCE(SUM(COALESCE(amount, 0)), 0)::float8 AS gross_amt,\r\n                        COALESCE(SUM(COALESCE(discount, 0) + COALESCE(charityamount, 0)), 0)::float8 AS conc_amt,\r\n                        COALESCE(SUM(CASE WHEN billedstatus = true THEN COALESCE(billedamount, amount, 0) ELSE 0 END), 0)::float8 AS collected_on_bill\r\n                      FROM unbilledcharges\r\n                      WHERE (tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND chargedate >= @fromdate AND chargedate <= @todate", new { tenant_code, fromdate, todate });
			object hospReceipts = await db.QueryFirstOrDefaultAsync<object>("SELECT \r\n                        COALESCE(SUM(CASE WHEN receipttype IN ('ADVANCE', 'Patient Advance') THEN COALESCE(amountpaid, 0) ELSE 0 END), 0)::float8 AS adv_collected,\r\n                        COALESCE(SUM(COALESCE(amountadjusted, 0)), 0)::float8 AS adv_adjusted,\r\n                        COALESCE(SUM(CASE WHEN receipttype IN ('ADVANCE_REFUND', 'Patient Refund', 'ADVANCE_REVERT') THEN COALESCE(amountpaid, 0) ELSE 0 END), 0)::float8 AS refunds,\r\n                        COALESCE(SUM(CASE WHEN receipttype IN ('DUE', 'Patient Bill Payment') THEN COALESCE(amountpaid, 0) ELSE 0 END), 0)::float8 AS due_collected\r\n                      FROM receipt_master\r\n                      WHERE (tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND receiptdate >= @fromdate AND receiptdate <= @todate\r\n                        AND COALESCE(isdeleted, false) = false", new { tenant_code, fromdate, todate });
			HospitalClosureDto hosp = reportModel.Hospital;
			hosp.OpVisitsCount = (int)(((dynamic)opStats)?.op_total ?? ((object)0));
			hosp.OpNewCount = (int)(((dynamic)opStats)?.op_new ?? ((object)0));
			hosp.OpRevisitCount = (int)(((dynamic)opStats)?.op_revisit ?? ((object)0));
			hosp.IpAdmissionsCount = (int)(((dynamic)ipStats)?.ip_admit ?? ((object)0));
			hosp.IpDischargesCount = (int)(((dynamic)ipStats)?.ip_discharges ?? ((object)0));
			hosp.IpActiveCount = (int)(((dynamic)ipStats)?.ip_active ?? ((object)0));
			hosp.OpTokenBilled = (double)(((dynamic)hospCharges)?.token_amt ?? ((object)0));
			hosp.OpConsultationBilled = (double)(((dynamic)hospCharges)?.consult_amt ?? ((object)0));
			hosp.OpServiceBilled = (double)(((dynamic)hospCharges)?.service_amt ?? ((object)0));
			hosp.OpDressingBilled = (double)(((dynamic)hospCharges)?.dressing_amt ?? ((object)0));
			hosp.OpObservationBilled = (double)(((dynamic)hospCharges)?.observe_amt ?? ((object)0));
			hosp.IpRoomBedBilled = (double)(((dynamic)hospCharges)?.room_amt ?? ((object)0));
			hosp.IpNursingBilled = (double)(((dynamic)hospCharges)?.nursing_amt ?? ((object)0));
			hosp.IpProcedureBilled = (double)(((dynamic)hospCharges)?.procedure_amt ?? ((object)0));
			hosp.IpOtherBilled = (double)(((dynamic)hospCharges)?.other_amt ?? ((object)0));
			hosp.GrossBilledAmount = (double)(((dynamic)hospCharges)?.gross_amt ?? ((object)0));
			hosp.ConcessionsAmount = (double)(((dynamic)hospCharges)?.conc_amt ?? ((object)0));
			hosp.NetBilledAmount = Math.Max(0.0, hosp.GrossBilledAmount - hosp.ConcessionsAmount);
			hosp.CollectedOnBill = (double)(((dynamic)hospCharges)?.collected_on_bill ?? ((object)0));
			hosp.AdvancesCollected = (double)(((dynamic)hospReceipts)?.adv_collected ?? ((object)0));
			hosp.AdvancesAdjusted = (double)(((dynamic)hospReceipts)?.adv_adjusted ?? ((object)0));
			hosp.DueCollected = (double)(((dynamic)hospReceipts)?.due_collected ?? ((object)0));
			hosp.RefundsGiven = (double)(((dynamic)hospReceipts)?.refunds ?? ((object)0));
			hosp.NetCollection = hosp.CollectedOnBill + hosp.AdvancesCollected + hosp.DueCollected - hosp.RefundsGiven;
			hosp.PendingDue = Math.Max(0.0, hosp.NetBilledAmount - hosp.CollectedOnBill);
			object labStats = await db.QueryFirstOrDefaultAsync<object>("SELECT \r\n                        COUNT(*)::int AS req_count,\r\n                        COUNT(DISTINCT custid)::int AS pat_count,\r\n                        COALESCE(SUM(COALESCE(requestamount, totalamount, 0)), 0)::float8 AS gross_amt,\r\n                        COALESCE(SUM(COALESCE(discountamount, 0) + COALESCE(specialdiscount, 0)), 0)::float8 AS conc_amt,\r\n                        COALESCE(SUM(COALESCE(totalamount, 0)), 0)::float8 AS net_amt,\r\n                        COALESCE(SUM(COALESCE(paidamount, 0)), 0)::float8 AS paid_amt,\r\n                        COALESCE(SUM(GREATEST(0, COALESCE(totalamount, 0) - COALESCE(paidamount, 0))), 0)::float8 AS due_amt\r\n                      FROM lab_request_master\r\n                      WHERE (tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND requestdatetime >= @fromdate AND requestdatetime <= @todate\r\n                        AND COALESCE(deleted, false) = false\r\n                        AND (bill_category IS NULL OR bill_category != 'HMS')", new { tenant_code, fromdate, todate });
			int testCount = await db.ExecuteScalarAsync<int>("SELECT COUNT(lrd.requestdetailsguid)::int\r\n                      FROM lab_request_details lrd\r\n                      JOIN lab_request_master lrm ON lrm.requestguid = lrd.requestguid\r\n                      WHERE (lrm.tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND lrm.requestdatetime >= @fromdate AND lrm.requestdatetime <= @todate\r\n                        AND COALESCE(lrm.deleted, false) = false\r\n                        AND (lrm.bill_category IS NULL OR lrm.bill_category != 'HMS')", new { tenant_code, fromdate, todate });
			LabClosureDto lab = reportModel.Lab;
			lab.TotalRequestsCount = (int)(((dynamic)labStats)?.req_count ?? ((object)0));
			lab.TotalPatientsCount = (int)(((dynamic)labStats)?.pat_count ?? ((object)0));
			lab.TotalTestsCount = testCount;
			lab.GrossBilledAmount = (double)(((dynamic)labStats)?.gross_amt ?? ((object)0));
			lab.ConcessionsAmount = (double)(((dynamic)labStats)?.conc_amt ?? ((object)0));
			lab.NetBilledAmount = (double)(((dynamic)labStats)?.net_amt ?? ((object)0));
			lab.CollectedOnBill = (double)(((dynamic)labStats)?.paid_amt ?? ((object)0));
			lab.DueCreated = (double)(((dynamic)labStats)?.due_amt ?? ((object)0));
			lab.DueCollected = 0.0;
			lab.RefundsGiven = 0.0;
			lab.NetCollection = lab.CollectedOnBill + lab.DueCollected - lab.RefundsGiven;
			lab.PendingDue = lab.DueCreated;
			object pharmStats = await db.QueryFirstOrDefaultAsync<object>("SELECT \r\n                        COUNT(*)::int AS inv_count,\r\n                        COALESCE(SUM(COALESCE(totalamount, is_totamt, 0)), 0)::float8 AS gross_sales,\r\n                        COALESCE(SUM(COALESCE(salesreturnamount, is_returnamt, 0)), 0)::float8 AS sales_ret,\r\n                        COALESCE(SUM(COALESCE(concamount, 0)), 0)::float8 AS conc_amt,\r\n                        COALESCE(SUM(COALESCE(paidonbill, is_totpaid, 0)), 0)::float8 AS paid_amt\r\n                      FROM item_sales_mst\r\n                      WHERE is_dt >= @fromdate AND is_dt <= @todate\r\n                        AND COALESCE(deleted, false) = false", new { fromdate, todate });
			PharmacyClosureDto pharm = reportModel.Pharmacy;
			pharm.TotalInvoicesCount = (int)(((dynamic)pharmStats)?.inv_count ?? ((object)0));
			pharm.GrossSalesAmount = (double)(((dynamic)pharmStats)?.gross_sales ?? ((object)0));
			pharm.SalesReturnAmount = (double)(((dynamic)pharmStats)?.sales_ret ?? ((object)0));
			pharm.ConcessionsAmount = (double)(((dynamic)pharmStats)?.conc_amt ?? ((object)0));
			pharm.NetSalesAmount = Math.Max(0.0, pharm.GrossSalesAmount - pharm.SalesReturnAmount - pharm.ConcessionsAmount);
			pharm.CollectedOnBill = (double)(((dynamic)pharmStats)?.paid_amt ?? ((object)0));
			pharm.DueCreated = Math.Max(0.0, pharm.NetSalesAmount - pharm.CollectedOnBill);
			pharm.DueCollected = 0.0;
			pharm.RefundsGiven = pharm.SalesReturnAmount;
			pharm.NetCollection = pharm.CollectedOnBill + pharm.DueCollected - pharm.RefundsGiven;
			pharm.PendingDue = pharm.DueCreated;
			ConsolidatedClosureSummaryDto cons = reportModel.Consolidated;
			cons.TotalFootfall = hosp.OpVisitsCount + hosp.IpAdmissionsCount + lab.TotalRequestsCount + pharm.TotalInvoicesCount;
			cons.TotalDischarges = hosp.IpDischargesCount;
			cons.TotalGrossBilled = hosp.GrossBilledAmount + lab.GrossBilledAmount + pharm.GrossSalesAmount;
			cons.TotalConcessions = hosp.ConcessionsAmount + lab.ConcessionsAmount + pharm.ConcessionsAmount;
			cons.TotalNetBilled = hosp.NetBilledAmount + lab.NetBilledAmount + pharm.NetSalesAmount;
			cons.TotalCollectedOnBill = hosp.CollectedOnBill + lab.CollectedOnBill + pharm.CollectedOnBill;
			cons.TotalAdvancesCollected = hosp.AdvancesCollected;
			cons.TotalAdvancesAdjusted = hosp.AdvancesAdjusted;
			cons.TotalDueCollected = hosp.DueCollected + lab.DueCollected + pharm.DueCollected;
			cons.TotalRefundsGiven = hosp.RefundsGiven + lab.RefundsGiven + pharm.RefundsGiven;
			cons.GrandNetCollection = hosp.NetCollection + lab.NetCollection + pharm.NetCollection;
			cons.GrandPendingDue = hosp.PendingDue + lab.PendingDue + pharm.PendingDue;
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			string json = JsonSerializer.Serialize(reportModel);
			StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
			HttpResponseMessage response = await client.PostAsync("/api/ClosureReport/getaccountclosurereport", content);
			if (!response.IsSuccessStatusCode)
			{
				string error = await response.Content.ReadAsStringAsync();
				throw new Exception($"Report server error {response.StatusCode}: {error}");
			}
			return (await response.Content.ReadAsStringAsync()).Trim('"');
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("GetAccountClosureReportPDF Exception: " + ex3.Message);
			throw;
		}
	}

	public async Task<string> GetShiftClosureReportPDF(string? cnttid, DateTime? fromdate, DateTime? todate, int? cntcode, int? bhcode, string tenant_code, bool? isletterhead = false)
	{
		try
		{
			using IDbConnection db = new NpgsqlConnection(_conn);
			object shift = await db.QueryFirstOrDefaultAsync<object>("SELECT c.*, bm.name AS counter_name, u.name AS cashier_name\r\n                      FROM counter_timing c\r\n                      LEFT JOIN billno_master bm ON bm.cntcode = c.cntcode AND (bm.tenant_code = c.tenant_code OR bm.tenant_code IS NULL)\r\n                      LEFT JOIN mastertenant.user_master u ON u.user_code = c.bhcode\r\n                      WHERE (c.cnttid = @cnttid OR @cnttid IS NULL)\r\n                        AND (c.fromdate >= @fromdate OR @fromdate IS NULL)\r\n                        AND (c.fromdate <= @todate OR @todate IS NULL)\r\n                        AND (c.cntcode = @cntcode OR @cntcode IS NULL)\r\n                        AND (c.bhcode = @bhcode OR @bhcode IS NULL)\r\n                        AND (c.tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                      ORDER BY c.fromdate DESC LIMIT 1", new { cnttid, fromdate, todate, cntcode, bhcode, tenant_code });
			string effectiveCnttid = cnttid ?? ((string)((dynamic)shift)?.cnttid) ?? "";
			DateTime shiftFrom = ((dynamic)shift)?.fromdate ?? ((object)(fromdate ?? DateTime.Today));
			DateTime shiftTo = ((dynamic)shift)?.todate ?? ((object)(todate ?? DateTime.UtcNow));
			dynamic companyInfo = await db.QueryFirstOrDefaultAsync<object>("SELECT t.legal_name, bm.name AS branch_name,\r\n                             CONCAT_WS(', ', NULLIF(t.address_line1, ''), NULLIF(t.address_line2, ''), NULLIF(t.city, ''), NULLIF(t.state, ''), NULLIF(t.pincode, '')) AS address,\r\n                             t.contact_number, t.contact_email, t.logo_url\r\n                      FROM mastertenant.tenants t\r\n                      LEFT JOIN mastertenant.branch_master bm ON bm.tenant_code = t.tenant_code AND (bm.bh_code = @bhcode OR @bhcode IS NULL)\r\n                      WHERE t.tenant_code = @tenant_code LIMIT 1", new { tenant_code, bhcode });
			byte[] logoBytes = null;
			if (!string.IsNullOrWhiteSpace((string)companyInfo?.logo_url))
			{
				try
				{
					string lUrl = companyInfo.logo_url;
					if (File.Exists(lUrl))
					{
						logoBytes = await File.ReadAllBytesAsync(lUrl);
					}
				}
				catch
				{
				}
			}
			ShiftClosureReportRequest reportModel = new ShiftClosureReportRequest
			{
				tenant_code = tenant_code,
				BranchName = companyInfo?.branch_name,
				CompanyName = companyInfo?.legal_name,
				CompanyAddress = companyInfo?.address,
				CompanyContactNo = companyInfo?.contact_number,
				CompanyEmail = companyInfo?.contact_email,
				LogoImage = logoBytes,
				cnttid = effectiveCnttid,
				CounterName = (((string)((dynamic)shift)?.counter_name) ?? "Main Cash Counter"),
				ShiftNo = (int)(((dynamic)shift)?.shiftsno ?? ((object)1)),
				ShiftMode = (((string)((dynamic)shift)?.shift_mode) ?? "VARIABLE"),
				CashierName = (((string)((dynamic)shift)?.cashier_name) ?? "Staff"),
				OpenedAt = ((dynamic)shift)?.fromdate,
				ClosedAt = ((dynamic)shift)?.todate,
				ShiftStatus = ((((dynamic)shift)?.todate == null) ? "OPEN" : "CLOSED"),
				CloseType = (((string)((dynamic)shift)?.close_type) ?? "MANUAL")
			};
			List<object> modes = (await db.QueryAsync<object>("SELECT \r\n                        COALESCE(NULLIF(pm.name, ''), NULLIF(rm.receipttype, ''), 'Cash') AS modename,\r\n                        COUNT(*)::int AS txn_count,\r\n                        SUM(COALESCE(rm.amountpaid, 0))::float8 AS total_amt\r\n                      FROM receipt_master rm\r\n                      LEFT JOIN paymode_master pm ON pm.pmcode = rm.pmcode\r\n                      WHERE (rm.cnttid = @effectiveCnttid OR (rm.receiptdate >= @shiftFrom AND rm.receiptdate <= @shiftTo))\r\n                        AND (rm.tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND COALESCE(rm.isdeleted, false) = false\r\n                        AND COALESCE(rm.isrefund, false) = false\r\n                      GROUP BY COALESCE(NULLIF(pm.name, ''), NULLIF(rm.receipttype, ''), 'Cash')", new { effectiveCnttid, shiftFrom, shiftTo, tenant_code })).ToList();
			reportModel.PaymentModes = modes.Select((dynamic m) => new PaymentModeBreakdownDto
			{
				ModeName = (string)m.modename,
				TransactionsCount = (int)m.txn_count,
				TotalAmount = (double)m.total_amt
			}).ToList();
			object txSummary = await db.QueryFirstOrDefaultAsync<object>("SELECT \r\n                        COUNT(*)::int AS bills_count,\r\n                        COALESCE(SUM(CASE WHEN COALESCE(isrefund, false) = false AND receipttype NOT IN ('ADVANCE', 'Patient Advance', 'DUE', 'Patient Bill Payment') THEN COALESCE(amountpaid, 0) ELSE 0 END), 0)::float8 AS direct_bills,\r\n                        COALESCE(SUM(CASE WHEN receipttype IN ('ADVANCE', 'Patient Advance') THEN COALESCE(amountpaid, 0) ELSE 0 END), 0)::float8 AS adv_amt,\r\n                        COALESCE(SUM(CASE WHEN receipttype IN ('DUE', 'Patient Bill Payment') THEN COALESCE(amountpaid, 0) ELSE 0 END), 0)::float8 AS due_amt,\r\n                        COALESCE(SUM(CASE WHEN COALESCE(isrefund, false) = true OR receipttype IN ('ADVANCE_REFUND', 'Patient Refund', 'ADVANCE_REVERT') THEN COALESCE(amountpaid, 0) ELSE 0 END), 0)::float8 AS refund_amt\r\n                      FROM receipt_master\r\n                      WHERE (cnttid = @effectiveCnttid OR (receiptdate >= @shiftFrom AND receiptdate <= @shiftTo))\r\n                        AND (tenant_code = @tenant_code OR @tenant_code IS NULL OR @tenant_code = '')\r\n                        AND COALESCE(isdeleted, false) = false", new { effectiveCnttid, shiftFrom, shiftTo, tenant_code });
			reportModel.TotalBillsCount = (int)(((dynamic)txSummary)?.bills_count ?? ((object)0));
			reportModel.DirectBillCollections = (double)(((dynamic)txSummary)?.direct_bills ?? ((object)0));
			reportModel.AdvanceCollections = (double)(((dynamic)txSummary)?.adv_amt ?? ((object)0));
			reportModel.DueCollections = (double)(((dynamic)txSummary)?.due_amt ?? ((object)0));
			reportModel.RefundsIssued = (double)(((dynamic)txSummary)?.refund_amt ?? ((object)0));
			reportModel.NetCounterCollection = reportModel.DirectBillCollections + reportModel.AdvanceCollections + reportModel.DueCollections - reportModel.RefundsIssued;
			List<object> denomsList = (await db.QueryAsync<object>("SELECT \r\n                        COALESCE(NULLIF(regexp_replace(cm.name, '\\D', '', 'g'), '')::int, 0) AS denom_val,\r\n                        COALESCE(SUM(sd.crcount), 0)::int AS denom_count\r\n                      FROM shiftdenomination sd\r\n                      LEFT JOIN currency_master cm ON cm.crcode = sd.crcode\r\n                      WHERE sd.cnttid = @effectiveCnttid\r\n                      GROUP BY cm.name\r\n                      ORDER BY denom_val DESC", new { effectiveCnttid })).ToList();
			reportModel.Denominations = denomsList.Select((dynamic d) => new DenominationItemDto
			{
				DenominationValue = (int)d.denom_val,
				Count = (int)d.denom_count
			}).ToList();
			double cashModeCollected = reportModel.PaymentModes.Where((PaymentModeBreakdownDto p) => p.ModeName.Contains("Cash", StringComparison.OrdinalIgnoreCase)).Sum((PaymentModeBreakdownDto p) => p.TotalAmount);
			reportModel.OpeningFloatAmount = 0.0;
			reportModel.CountedPhysicalCash = reportModel.Denominations.Sum((DenominationItemDto d) => d.TotalAmount);
			reportModel.ExpectedCashAmount = reportModel.OpeningFloatAmount + cashModeCollected - reportModel.RefundsIssued;
			if (reportModel.CountedPhysicalCash == 0.0 && cashModeCollected > 0.0)
			{
				reportModel.CountedPhysicalCash = reportModel.ExpectedCashAmount;
			}
			reportModel.CashVarianceAmount = reportModel.CountedPhysicalCash - reportModel.ExpectedCashAmount;
			ShiftClosureReportRequest shiftClosureReportRequest = reportModel;
			string varianceStatus;
			if (reportModel.CashVarianceAmount != 0.0)
			{
				varianceStatus = ((reportModel.CashVarianceAmount < 0.0) ? "SHORTAGE" : "EXCESS");
			}
			else
			{
				varianceStatus = "BALANCED";
			}
			shiftClosureReportRequest.VarianceStatus = varianceStatus;
			HttpClient client = _httpClientFactory.CreateClient("ReportServer");
			string json = JsonSerializer.Serialize(reportModel);
			StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
			HttpResponseMessage response = await client.PostAsync("/api/ClosureReport/getshiftclosurereport", content);
			if (!response.IsSuccessStatusCode)
			{
				string error = await response.Content.ReadAsStringAsync();
				throw new Exception($"Report server error {response.StatusCode}: {error}");
			}
			return (await response.Content.ReadAsStringAsync()).Trim('"');
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Exception ex3 = ex2;
			Console.WriteLine("GetShiftClosureReportPDF Exception: " + ex3.Message);
			throw;
		}
	}

	private static string GetPurchaseDateExpression(string? datefiltertype)
	{
		if (string.Equals(datefiltertype, "invoicedate", StringComparison.OrdinalIgnoreCase) || string.Equals(datefiltertype, "purchase", StringComparison.OrdinalIgnoreCase) || string.Equals(datefiltertype, "vendor", StringComparison.OrdinalIgnoreCase))
		{
			return "COALESCE(pm.invoicedate::timestamp, pm.billdate::timestamp, pm.createddate::timestamp)";
		}
		return "COALESCE(pm.billdate::timestamp, pm.createddate::timestamp)";
	}

	private async Task<(dynamic? companyInfo, byte[]? logoImage)> GetTenantCompanyAndLogoAsync(string tenant_code)
	{
		using IDbConnection db = new NpgsqlConnection(_conn);
		dynamic companyInfo = await db.QueryFirstOrDefaultAsync<object>("\r\n                SELECT legal_name, address_line1, contact_number, contact_email, logo_url\r\n                FROM mastertenant.tenants\r\n                WHERE tenant_code = @tenant_code;", new { tenant_code });
		byte[] logoImage = null;
		if (companyInfo != null && !string.IsNullOrEmpty((string)companyInfo.logo_url))
		{
			try
			{
				(byte[] Data, string ContentType, string FileName)? logoRes = await _s3Service.DownloadAsync((string)companyInfo.logo_url);
				if (logoRes.HasValue)
				{
					logoImage = logoRes.Value.Data;
				}
			}
			catch
			{
			}
		}
		return (companyInfo: companyInfo, logoImage: logoImage);
	}

	private async Task<string> PostReportToServerAsync(string endpoint, object payload)
	{
		HttpClient client = _httpClientFactory.CreateClient("ReportServer");
		string json = JsonSerializer.Serialize(payload);
		StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
		HttpResponseMessage response = await client.PostAsync(endpoint, content);
		if (!response.IsSuccessStatusCode)
		{
			string error = await response.Content.ReadAsStringAsync();
			throw new Exception($"Report server error {response.StatusCode}: {error}");
		}
		return (await response.Content.ReadAsStringAsync()).Trim('"');
	}

	public async Task<List<PurchaseStatementModel>> GetPurchaseStatementDataAsync(DateTime fromdate, DateTime todate, string tenant_code, long? vendorcode = null, string? vendorname = null, bool detailed = false, string? datefiltertype = "billdate")
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn") ?? "";
		string dateExpr = GetPurchaseDateExpression(datefiltertype);
		using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);
		string sqlMaster = $"\r\n                SELECT\r\n                    pm.purchasecode,\r\n                    pm.billno,\r\n                    pm.billdate::timestamp AS billdate,\r\n                    pm.invoiceno,\r\n                    pm.invoicedate::timestamp AS invoicedate,\r\n                    pm.vendorcode,\r\n                    COALESCE(vm.vendorname, 'Supplier') AS vendorname,\r\n                    COALESCE(vm.phonenumber, '') AS vendorphone,\r\n                    COALESCE(vm.gstnumber, '') AS vendorgst,\r\n                    COALESCE(pm.grossamount, 0) AS grossamount,\r\n                    COALESCE(pm.overalldiscount, 0) AS overalldiscount,\r\n                    COALESCE(pm.discountamount, 0) AS discountamount,\r\n                    COALESCE(pd_agg.itemdiscountamount, 0) AS itemdiscountamount,\r\n                    CASE\r\n                        WHEN COALESCE(pm.discountamount, 0) > 0 THEN pm.discountamount\r\n                        ELSE COALESCE(pd_agg.itemdiscountamount, 0)\r\n                    END AS totaldiscount,\r\n                    COALESCE(pm.taxamount, 0) AS taxamount,\r\n                    COALESCE(pm.netamount, 0) AS netamount,\r\n                    pm.paymentmode,\r\n                    pm.paymentstatus\r\n                FROM public.purchase_master pm\r\n                LEFT JOIN public.vendor_master vm\r\n                       ON vm.vendorcode = pm.vendorcode\r\n                      AND vm.tenantcode = pm.tenantcode\r\n                LEFT JOIN (\r\n                    SELECT\r\n                        pd.purchasecode,\r\n                        pd.tenantcode,\r\n                        COALESCE(SUM(COALESCE(pd.discountamount, 0)), 0) AS itemdiscountamount\r\n                    FROM public.purchase_detail pd\r\n                    WHERE pd.tenantcode = @tenant_code\r\n                    GROUP BY pd.purchasecode, pd.tenantcode\r\n                ) pd_agg\r\n                       ON pd_agg.purchasecode = pm.purchasecode\r\n                      AND pd_agg.tenantcode = pm.tenantcode\r\n                WHERE COALESCE(pm.deleted, false) = false\r\n                  AND COALESCE(pm.isdraft, false) = false\r\n                  AND pm.tenantcode = @tenant_code\r\n                  AND {dateExpr} >= @fromdate\r\n                  AND {dateExpr} < @todate + INTERVAL '1 day'\r\n                  AND (@vendorcode::bigint IS NULL OR pm.vendorcode = @vendorcode::bigint)\r\n                  AND (\r\n                        @vendorname::text IS NULL\r\n                     OR TRIM(@vendorname::text) = ''\r\n                     OR LOWER(COALESCE(vm.vendorname, '')) LIKE '%' || LOWER(TRIM(@vendorname::text)) || '%'\r\n                     OR LOWER(COALESCE(vm.shortname, '')) LIKE '%' || LOWER(TRIM(@vendorname::text)) || '%'\r\n                     OR pm.vendorcode::text = TRIM(@vendorname::text)\r\n                  )\r\n                ORDER BY {dateExpr} ASC, pm.purchasecode ASC;";
		List<PurchaseStatementModel> rows = (await dbInv.QueryAsync<PurchaseStatementModel>(sqlMaster, new
		{
			fromdate = fromdate.Date,
			todate = todate.Date,
			tenant_code = tenant_code,
			vendorcode = vendorcode,
			vendorname = vendorname
		})).ToList();
		if (detailed && rows.Count > 0)
		{
			long[] purchaseCodes = rows.Select((PurchaseStatementModel r) => r.purchasecode).Distinct().ToArray();
			List<PurchaseStatementItemModel> detailRows = (await dbInv.QueryAsync<PurchaseStatementItemModel>("\r\n                    SELECT\r\n                        pd.purchasedetailcode,\r\n                        pd.purchasecode,\r\n                        pd.itemcode,\r\n                        COALESCE(im.itemname, 'Item #' || pd.itemcode::text) AS itemname,\r\n                        COALESCE(um.name, '') AS uomname,\r\n                        pd.batchno,\r\n                        pd.expirydate::timestamp AS expirydate,\r\n                        COALESCE(pd.quantity, 0) AS quantity,\r\n                        COALESCE(pd.freequantity, 0) AS freequantity,\r\n                        COALESCE(pd.rate, 0) AS rate,\r\n                        COALESCE(pd.mrp, 0) AS mrp,\r\n                        COALESCE(pd.discountpercentage, 0) AS discountpercentage,\r\n                        COALESCE(pd.discountamount, 0) AS discountamount,\r\n                        COALESCE(pd.taxpercentage, 0) AS taxpercentage,\r\n                        COALESCE(pd.taxamount, 0) AS taxamount,\r\n                        COALESCE(pd.amount, 0) AS amount,\r\n                        COALESCE(pd.totalamount, 0) AS totalamount\r\n                    FROM public.purchase_detail pd\r\n                    LEFT JOIN public.item_master im\r\n                           ON im.itemcode = pd.itemcode\r\n                          AND im.tenantcode = pd.tenantcode\r\n                    LEFT JOIN public.uom_master um\r\n                           ON um.ucode = COALESCE(pd.uomcode, im.uomcode)\r\n                    WHERE (pd.tenantcode = @tenant_code OR pd.tenantcode IS NULL)\r\n                      AND pd.purchasecode = ANY(@purchaseCodes)\r\n                    ORDER BY pd.purchasecode ASC, pd.purchasedetailcode ASC;", new { tenant_code, purchaseCodes })).ToList();
			Dictionary<long, List<PurchaseStatementItemModel>> detailMap = (from d in detailRows
				group d by d.purchasecode).ToDictionary((IGrouping<long, PurchaseStatementItemModel> g) => g.Key, (IGrouping<long, PurchaseStatementItemModel> g) => g.ToList());
			foreach (PurchaseStatementModel row in rows)
			{
				if (detailMap.TryGetValue(row.purchasecode, out var items))
				{
					row.items = items;
				}
				items = null;
			}
		}
		return rows;
	}

	public async Task<string?> PurchaseStatementPDF(DateTime fromdate, DateTime todate, string tenant_code, long? vendorcode = null, string? vendorname = null, bool detailed = false, string? datefiltertype = "billdate")
	{
		List<PurchaseStatementModel> statements = await GetPurchaseStatementDataAsync(fromdate, todate, tenant_code, vendorcode, vendorname, detailed, datefiltertype);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		PurchaseStatementRequest payload = new PurchaseStatementRequest
		{
			statements = statements,
			LogoImage = logoImage,
			CompanyName = ((dynamic)companyInfo)?.legal_name,
			CompanyAddress = ((dynamic)companyInfo)?.address_line1,
			CompanyContactNo = ((dynamic)companyInfo)?.contact_number,
			CompanyEmail = ((dynamic)companyInfo)?.contact_email,
			fromdate = fromdate,
			todate = todate,
			vendorcode = vendorcode,
			vendorname = vendorname,
			detailed = detailed,
			datefiltertype = datefiltertype,
			tenant_code = tenant_code
		};
		return await PostReportToServerAsync("/api/summary/purchase-statement", payload);
	}

	public async Task<List<PurchaseSummaryModel>> GetPurchaseSummaryDataAsync(DateTime fromdate, DateTime todate, string tenant_code, string? periodtype = "date-wise", long? vendorcode = null, string? vendorname = null, bool detailed = false, string? datefiltertype = "billdate")
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn") ?? "";
		string dateExpr = GetPurchaseDateExpression(datefiltertype);
		_ = "DATE(" + dateExpr + ")";
		if (string.Equals(periodtype, "month-wise", StringComparison.OrdinalIgnoreCase))
		{
			_ = "DATE_TRUNC('month', " + dateExpr + ")";
		}
		else if (string.Equals(periodtype, "year-wise", StringComparison.OrdinalIgnoreCase))
		{
			_ = "DATE_TRUNC('year', " + dateExpr + ")";
		}
		using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);
		string sqlSummary = $"\r\n                SELECT\r\n                    pm.vendorcode,\r\n                    COALESCE(vm.vendorname, 'Supplier') AS vendorname,\r\n                    COUNT(DISTINCT pm.purchasecode) AS billed,\r\n                    COALESCE(SUM(COALESCE(pm.grossamount, 0)), 0) AS grossamount,\r\n                    COALESCE(SUM(\r\n                        CASE\r\n                            WHEN COALESCE(pm.discountamount, 0) > 0 THEN pm.discountamount\r\n                            ELSE COALESCE(pd_agg.itemdiscountamount, 0)\r\n                        END\r\n                    ), 0) AS discount,\r\n                    COALESCE(SUM(COALESCE(pm.taxamount, 0)), 0) AS taxamount,\r\n                    COALESCE(SUM(\r\n                        CASE\r\n                            WHEN LOWER(COALESCE(pm.paymentstatus, '')) = 'paid' THEN COALESCE(pm.netamount, 0)\r\n                            ELSE 0\r\n                        END\r\n                    ), 0) AS paidamount,\r\n                    COALESCE(SUM(\r\n                        CASE\r\n                            WHEN LOWER(COALESCE(pm.paymentstatus, '')) = 'paid' THEN 0\r\n                            ELSE COALESCE(pm.netamount, 0)\r\n                        END\r\n                    ), 0) AS balanceamount,\r\n                    COALESCE(SUM(COALESCE(pm.netamount, 0)), 0) AS netamount\r\n                FROM public.purchase_master pm\r\n                LEFT JOIN public.vendor_master vm\r\n                       ON vm.vendorcode = pm.vendorcode\r\n                      AND vm.tenantcode = pm.tenantcode\r\n                LEFT JOIN (\r\n                    SELECT\r\n                        pd.purchasecode,\r\n                        pd.tenantcode,\r\n                        COALESCE(SUM(COALESCE(pd.discountamount, 0)), 0) AS itemdiscountamount\r\n                    FROM public.purchase_detail pd\r\n                    WHERE pd.tenantcode = @tenant_code\r\n                    GROUP BY pd.purchasecode, pd.tenantcode\r\n                ) pd_agg\r\n                       ON pd_agg.purchasecode = pm.purchasecode\r\n                      AND pd_agg.tenantcode = pm.tenantcode\r\n                WHERE COALESCE(pm.deleted, false) = false\r\n                  AND COALESCE(pm.isdraft, false) = false\r\n                  AND pm.tenantcode = @tenant_code\r\n                  AND {dateExpr} >= @fromdate\r\n                  AND {dateExpr} < @todate + INTERVAL '1 day'\r\n                  AND (@vendorcode::bigint IS NULL OR pm.vendorcode = @vendorcode::bigint)\r\n                  AND (\r\n                        @vendorname::text IS NULL\r\n                     OR TRIM(@vendorname::text) = ''\r\n                     OR LOWER(COALESCE(vm.vendorname, '')) LIKE '%' || LOWER(TRIM(@vendorname::text)) || '%'\r\n                     OR LOWER(COALESCE(vm.shortname, '')) LIKE '%' || LOWER(TRIM(@vendorname::text)) || '%'\r\n                     OR pm.vendorcode::text = TRIM(@vendorname::text)\r\n                  )\r\n                GROUP BY pm.vendorcode, COALESCE(vm.vendorname, 'Supplier')\r\n                ORDER BY vendorname ASC;";
		return (await dbInv.QueryAsync<PurchaseSummaryModel>(sqlSummary, new
		{
			fromdate = fromdate.Date,
			todate = todate.Date,
			tenant_code = tenant_code,
			vendorcode = vendorcode,
			vendorname = vendorname
		})).ToList();
	}

	public async Task<string?> PurchaseSummaryPDF(DateTime fromdate, DateTime todate, string tenant_code, string? periodtype = "date-wise", long? vendorcode = null, string? vendorname = null, bool detailed = false, string? datefiltertype = "billdate")
	{
		List<PurchaseSummaryModel> summary = await GetPurchaseSummaryDataAsync(fromdate, todate, tenant_code, periodtype, vendorcode, vendorname, detailed, datefiltertype);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		PurchaseSummaryRequest payload = new PurchaseSummaryRequest
		{
			summary = summary,
			LogoImage = logoImage,
			CompanyName = ((dynamic)companyInfo)?.legal_name,
			CompanyAddress = ((dynamic)companyInfo)?.address_line1,
			CompanyContactNo = ((dynamic)companyInfo)?.contact_number,
			CompanyEmail = ((dynamic)companyInfo)?.contact_email,
			fromdate = fromdate,
			todate = todate,
			periodtype = periodtype,
			vendorcode = vendorcode,
			vendorname = vendorname,
			detailed = detailed,
			datefiltertype = datefiltertype,
			tenant_code = tenant_code
		};
		return await PostReportToServerAsync("/api/summary/purchase-summary", payload);
	}

	public async Task<List<SupplierPurchaseGroupModel>> GetSupplierPurchaseReportDataAsync(DateTime fromdate, DateTime todate, string tenant_code, long? vendorcode = null, string? vendorname = null, bool detailed = false, string? datefiltertype = "billdate")
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn") ?? "";
		string dateExpr = GetPurchaseDateExpression(datefiltertype);
		using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);
		string sqlBills = $"\r\n                SELECT\r\n                    pm.purchasecode,\r\n                    pm.billno AS grnno,\r\n                    pm.billdate::timestamp AS grndate,\r\n                    pm.invoiceno,\r\n                    pm.invoicedate::timestamp AS invoicedate,\r\n                    pm.vendorcode,\r\n                    COALESCE(vm.vendorname, 'Supplier') AS vendorname,\r\n                    COALESCE(vm.phonenumber, '') AS vendorphone,\r\n                    COALESCE(vm.gstnumber, '') AS vendorgst,\r\n                    COALESCE(pm.netamount, 0) AS totalamount,\r\n                    CASE\r\n                        WHEN COALESCE(pm.discountamount, 0) > 0 THEN pm.discountamount\r\n                        ELSE COALESCE(pd_agg.itemdiscountamount, 0)\r\n                    END AS discount,\r\n                    CASE\r\n                        WHEN LOWER(COALESCE(pm.paymentstatus, '')) = 'paid' THEN COALESCE(pm.netamount, 0)\r\n                        ELSE 0\r\n                    END AS paidamount,\r\n                    CASE\r\n                        WHEN LOWER(COALESCE(pm.paymentstatus, '')) = 'paid' THEN 0\r\n                        ELSE COALESCE(pm.netamount, 0)\r\n                    END AS balanceamount,\r\n                    LOWER(COALESCE(pm.paymentstatus, '')) = 'paid' AS ispaid\r\n                FROM public.purchase_master pm\r\n                LEFT JOIN public.vendor_master vm\r\n                       ON vm.vendorcode = pm.vendorcode\r\n                      AND vm.tenantcode = pm.tenantcode\r\n                LEFT JOIN (\r\n                    SELECT\r\n                        pd.purchasecode,\r\n                        pd.tenantcode,\r\n                        COALESCE(SUM(COALESCE(pd.discountamount, 0)), 0) AS itemdiscountamount\r\n                    FROM public.purchase_detail pd\r\n                    WHERE pd.tenantcode = @tenant_code\r\n                    GROUP BY pd.purchasecode, pd.tenantcode\r\n                ) pd_agg\r\n                       ON pd_agg.purchasecode = pm.purchasecode\r\n                      AND pd_agg.tenantcode = pm.tenantcode\r\n                WHERE COALESCE(pm.deleted, false) = false\r\n                  AND COALESCE(pm.isdraft, false) = false\r\n                  AND pm.tenantcode = @tenant_code\r\n                  AND {dateExpr} >= @fromdate\r\n                  AND {dateExpr} < @todate + INTERVAL '1 day'\r\n                  AND (@vendorcode::bigint IS NULL OR pm.vendorcode = @vendorcode::bigint)\r\n                  AND (\r\n                        @vendorname::text IS NULL\r\n                     OR TRIM(@vendorname::text) = ''\r\n                     OR LOWER(COALESCE(vm.vendorname, '')) LIKE '%' || LOWER(TRIM(@vendorname::text)) || '%'\r\n                     OR LOWER(COALESCE(vm.shortname, '')) LIKE '%' || LOWER(TRIM(@vendorname::text)) || '%'\r\n                     OR pm.vendorcode::text = TRIM(@vendorname::text)\r\n                  )\r\n                ORDER BY vendorname ASC, {dateExpr} ASC, pm.purchasecode ASC;";
		List<object> rawBills = (await dbInv.QueryAsync<object>(sqlBills, new
		{
			fromdate = fromdate.Date,
			todate = todate.Date,
			tenant_code = tenant_code,
			vendorcode = vendorcode,
			vendorname = vendorname
		})).ToList();
		Dictionary<long, SupplierPurchaseBillRow> billMap = new Dictionary<long, SupplierPurchaseBillRow>();
		Dictionary<(long? vendorcode, string vendorname), SupplierPurchaseGroupModel> groupDict = new Dictionary<(long?, string), SupplierPurchaseGroupModel>();
		foreach (dynamic r in rawBills)
		{
			long? vCode = r.vendorcode;
			string vName = (string)(r.vendorname ?? "Supplier");
			(long? vCode, string vName) key = (vCode: vCode, vName: vName);
			if (!groupDict.TryGetValue(key, out SupplierPurchaseGroupModel group))
			{
				group = (groupDict[key] = new SupplierPurchaseGroupModel
				{
					vendorcode = vCode,
					vendorname = vName,
					vendorphone = (string)r.vendorphone,
					vendorgst = (string)r.vendorgst
				});
			}
			SupplierPurchaseBillRow bill = new SupplierPurchaseBillRow
			{
				purchasecode = (long)r.purchasecode,
				grnno = (string)r.grnno,
				grndate = (DateTime?)r.grndate,
				invoiceno = (string)r.invoiceno,
				invoicedate = (DateTime?)r.invoicedate,
				totalamount = (decimal)r.totalamount,
				discount = (decimal)r.discount,
				paidamount = (decimal)r.paidamount,
				balanceamount = (decimal)r.balanceamount
			};
			group.bills.Add(bill);
			billMap[bill.purchasecode] = bill;
			group = null;
		}
		if (detailed && billMap.Count > 0)
		{
			long[] purchaseCodes = billMap.Keys.ToArray();
			List<object> rawItems = (await dbInv.QueryAsync<object>("\r\n                    SELECT\r\n                        pd.purchasecode,\r\n                        pd.itemcode,\r\n                        COALESCE(im.itemname, 'Item #' || pd.itemcode::text) AS itemname,\r\n                        pd.batchno,\r\n                        pd.expirydate::timestamp AS expirydate,\r\n                        COALESCE(pd.totalamount, pd.amount, 0) AS amount,\r\n                        COALESCE(pd.discountamount, 0) AS discount,\r\n                        CASE\r\n                            WHEN LOWER(COALESCE(pm.paymentstatus, '')) = 'paid' THEN COALESCE(pd.totalamount, pd.amount, 0)\r\n                            ELSE 0\r\n                        END AS paidamount,\r\n                        CASE\r\n                            WHEN LOWER(COALESCE(pm.paymentstatus, '')) = 'paid' THEN 0\r\n                            ELSE COALESCE(pd.totalamount, pd.amount, 0)\r\n                        END AS balanceamount\r\n                    FROM public.purchase_detail pd\r\n                    JOIN public.purchase_master pm\r\n                      ON pm.purchasecode = pd.purchasecode\r\n                     AND pm.tenantcode = pd.tenantcode\r\n                    LEFT JOIN public.item_master im\r\n                           ON im.itemcode = pd.itemcode\r\n                          AND im.tenantcode = pd.tenantcode\r\n                    WHERE (pd.tenantcode = @tenant_code OR pd.tenantcode IS NULL)\r\n                      AND pd.purchasecode = ANY(@purchaseCodes)\r\n                    ORDER BY pd.purchasecode ASC, pd.purchasedetailcode ASC;", new { tenant_code, purchaseCodes })).ToList();
			foreach (dynamic it in rawItems)
			{
				long pCode = (long)it.purchasecode;
				if (billMap.TryGetValue(pCode, out SupplierPurchaseBillRow bill2))
				{
					bill2.items.Add(new SupplierPurchaseItemRow
					{
						itemcode = (long)it.itemcode,
						itemname = (string)it.itemname,
						batchno = (string)it.batchno,
						expirydate = (DateTime?)it.expirydate,
						amount = (decimal)it.amount,
						discount = (decimal)it.discount,
						paidamount = (decimal)it.paidamount,
						balanceamount = (decimal)it.balanceamount
					});
				}
				bill2 = null;
			}
		}
		return groupDict.Values.ToList();
	}

	public async Task<string?> SupplierPurchaseReportPDF(DateTime fromdate, DateTime todate, string tenant_code, long? vendorcode = null, string? vendorname = null, bool detailed = false, string? datefiltertype = "billdate")
	{
		List<SupplierPurchaseGroupModel> suppliers = await GetSupplierPurchaseReportDataAsync(fromdate, todate, tenant_code, vendorcode, vendorname, detailed, datefiltertype);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		SupplierPurchaseReportRequest payload = new SupplierPurchaseReportRequest
		{
			suppliers = suppliers,
			LogoImage = logoImage,
			CompanyName = ((dynamic)companyInfo)?.legal_name,
			CompanyAddress = ((dynamic)companyInfo)?.address_line1,
			CompanyContactNo = ((dynamic)companyInfo)?.contact_number,
			CompanyEmail = ((dynamic)companyInfo)?.contact_email,
			fromdate = fromdate,
			todate = todate,
			vendorcode = vendorcode,
			vendorname = vendorname,
			detailed = detailed,
			datefiltertype = datefiltertype,
			tenant_code = tenant_code
		};
		return await PostReportToServerAsync("/api/summary/supplier-purchase-report", payload);
	}

	public async Task<ScheduleRegisterReportResponse?> GetScheduleRegisterReportAsync(long scheduleid, DateTime? fromdate, DateTime? todate, long? warehousecode, string tenantcode)
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn");
		using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);
		schedule_master schedule = await dbInv.QueryFirstOrDefaultAsync<schedule_master>("\r\n                SELECT scheduleid, schedulename, schedulecode, description\r\n                FROM public.schedule_master\r\n                WHERE scheduleid = @scheduleid\r\n                  AND (tenantcode::text = @tenantcode::text\r\n                       OR TRIM(tenantcode::text) = TRIM(@tenantcode::text)\r\n                       OR TRIM(LEADING '0' FROM tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                  AND COALESCE(isdeleted, false) = false\r\n                LIMIT 1;", new { scheduleid, tenantcode });
		if (schedule == null)
		{
			return null;
		}
		DateTime? fromUtc = fromdate?.Date;
		DateTime? toUtc = todate?.Date.AddDays(1.0).AddSeconds(-1.0);
		string whCodeStr = ((warehousecode.HasValue && warehousecode.Value > 0) ? warehousecode.Value.ToString() : null);
		List<object> rawRows = (await dbInv.QueryAsync<object>("\r\n                SELECT\r\n                    COALESCE(sm.billdate, sm.invoicedate, sm.createddate) AS date_of_supply,\r\n                    COALESCE(NULLIF(TRIM(sm.billno), ''), NULLIF(TRIM(sm.invoiceno), ''), sm.salescode::text) AS bill_no,\r\n                    im.itemcode,\r\n                    COALESCE(NULLIF(TRIM(im.itemname), ''), NULLIF(TRIM(im.drugname), ''), 'Item') AS item_name,\r\n                    COALESCE(NULLIF(TRIM(im.drugname), ''), '') AS drug_name,\r\n                    COALESCE(NULLIF(TRIM(im.packaging), ''), '') AS packaging,\r\n                    COALESCE(NULLIF(TRIM(sd.batchno), ''), '-') AS batch_no,\r\n                    sd.expirydate AS expiry_date,\r\n                    COALESCE(sd.quantity, 0)::numeric AS quantity,\r\n                    COALESCE(NULLIF(TRIM(um.name), ''), NULLIF(TRIM(um.shortname), ''), '') AS uom,\r\n                    COALESCE(NULLIF(TRIM(sm.patientname), ''), 'Cash Customer') AS patient_name,\r\n                    COALESCE(NULLIF(TRIM(sm.mobileno), ''), '') AS patient_mobile,\r\n                    COALESCE(NULLIF(TRIM(sm.consultant), ''), '') AS doctor_name,\r\n                    COALESCE(\r\n                        NULLIF(NULLIF(TRIM(sd.warehousecode::text), ''), '0'),\r\n                        NULLIF(NULLIF(TRIM(sm.warehousecode::text), ''), '0'),\r\n                        CASE WHEN TRIM(COALESCE(sm.warehousefield::text, '')) ~ '^[0-9]+$' THEN TRIM(sm.warehousefield::text) ELSE NULL END\r\n                    ) AS warehousecode,\r\n                    COALESCE(NULLIF(TRIM(wm.warehousename), ''), NULLIF(TRIM(sm.warehousefield::text), ''), '') AS warehousename\r\n                FROM public.sales_detail sd\r\n                INNER JOIN public.sales_master sm\r\n                    ON sm.salescode = sd.salescode\r\n                   AND (sm.tenantcode::text = sd.tenantcode::text\r\n                        OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM sd.tenantcode::text))\r\n                INNER JOIN public.item_master im\r\n                    ON im.itemcode = sd.itemcode\r\n                   AND (im.tenantcode::text = sd.tenantcode::text\r\n                        OR TRIM(LEADING '0' FROM im.tenantcode::text) = TRIM(LEADING '0' FROM sd.tenantcode::text))\r\n                LEFT JOIN public.uom_master um\r\n                    ON um.ucode::text = COALESCE(NULLIF(NULLIF(TRIM(sd.uomcode::text), ''), '0'), NULLIF(NULLIF(TRIM(im.uomcode::text), ''), '0'))\r\n                LEFT JOIN public.warehouse_master wm\r\n                    ON wm.warehousecode::text = COALESCE(\r\n                           NULLIF(NULLIF(TRIM(sd.warehousecode::text), ''), '0'),\r\n                           NULLIF(NULLIF(TRIM(sm.warehousecode::text), ''), '0'),\r\n                           CASE WHEN TRIM(COALESCE(sm.warehousefield::text, '')) ~ '^[0-9]+$' THEN TRIM(sm.warehousefield::text) ELSE NULL END\r\n                       )\r\n                   AND COALESCE(wm.isdeleted, false) = false\r\n                WHERE im.scheduleid = @scheduleid\r\n                  AND COALESCE(im.deleted, false) = false\r\n                  AND COALESCE(sm.deleted, false) = false\r\n                  AND (sd.tenantcode::text = @tenantcode::text\r\n                       OR TRIM(sd.tenantcode::text) = TRIM(@tenantcode::text)\r\n                       OR TRIM(LEADING '0' FROM sd.tenantcode::text) = TRIM(LEADING '0' FROM @tenantcode::text))\r\n                  AND (@whCodeStr::text IS NULL\r\n                       OR sm.warehousefield::text = @whCodeStr::text\r\n                       OR sm.warehousecode::text = @whCodeStr::text\r\n                       OR sd.warehousecode::text = @whCodeStr::text)\r\n                  AND (@fromdate::timestamp IS NULL OR COALESCE(sm.billdate, sm.invoicedate, sm.createddate) >= @fromdate::timestamp)\r\n                  AND (@todate::timestamp IS NULL OR COALESCE(sm.billdate, sm.invoicedate, sm.createddate) <= @todate::timestamp)\r\n                ORDER BY COALESCE(sm.billdate, sm.invoicedate, sm.createddate) ASC, sm.salescode ASC, sd.salesdetailcode ASC;", new
		{
			scheduleid = scheduleid,
			tenantcode = tenantcode,
			whCodeStr = whCodeStr,
			fromdate = fromUtc,
			todate = toUtc
		})).ToList();
		List<ScheduleRegisterRow> rows = new List<ScheduleRegisterRow>();
		int sl = 1;
		long parsedWh = default;
		foreach (dynamic r in rawRows)
		{
			DateTime supplyDate = ((r.date_of_supply != null) ? ((DateTime)r.date_of_supply) : DateTime.MinValue);
			decimal qty = ((r.quantity != null) ? ((decimal)r.quantity) : 0m);
			string uom = (string)(r.uom ?? "");
			string itemName = (string)(r.item_name ?? "Item");
			string packaging = (string)(r.packaging ?? "");
			string drugDisplay = ((!string.IsNullOrWhiteSpace(packaging) && !itemName.Contains(packaging, StringComparison.OrdinalIgnoreCase)) ? (itemName + " (" + packaging + ")") : itemName);
			DateTime? expDate = ((r.expiry_date != null) ? ((DateTime?)r.expiry_date) : ((DateTime?)null));
			rows.Add(new ScheduleRegisterRow
			{
				sl_no = sl++,
				date_of_supply = supplyDate,
				date_of_supply_text = ((supplyDate != DateTime.MinValue) ? supplyDate.ToString("dd-MM-yyyy") : ""),
				bill_no = (string)(r.bill_no ?? ""),
				itemcode = (long)r.itemcode,
				drug_name_and_strength = drugDisplay,
				batch_no = (string)(r.batch_no ?? "-"),
				expiry_date = expDate,
				expiry_date_text = ((expDate.HasValue && expDate.Value != DateTime.MinValue) ? expDate.Value.ToString("MM-yy") : ""),
				quantity = qty,
				uom = uom,
				quantity_supplied = (string.IsNullOrWhiteSpace(uom) ? $"{qty:0.##}" : $"{qty:0.##} {uom}"),
				patient_name = (string)(r.patient_name ?? ""),
				patient_mobile = (string)(r.patient_mobile ?? ""),
				doctor_name = (string)(r.doctor_name ?? ""),
				warehousecode = ((long.TryParse(r.warehousecode?.ToString(), out parsedWh)) ? new long?(parsedWh) : ((long?)null)),
				warehousename = (string)(r.warehousename ?? "")
			});
		}
		string monthAndYear;
		if (fromdate.HasValue && todate.HasValue)
		{
			monthAndYear = ((fromdate.Value.Year == todate.Value.Year && fromdate.Value.Month == todate.Value.Month) ? fromdate.Value.ToString("MMMM yyyy") : $"{fromdate.Value:dd-MM-yyyy} to {todate.Value:dd-MM-yyyy}");
		}
		else
		{
			monthAndYear = (fromdate.HasValue ? fromdate.Value.ToString("MMMM yyyy") : DateTime.Now.ToString("MMMM yyyy"));
		}
		return new ScheduleRegisterReportResponse
		{
			Header = new ScheduleRegisterHeader
			{
				scheduleid = schedule.scheduleid,
				schedulename = schedule.schedulename,
				schedulecode = schedule.schedulecode,
				month_and_year = monthAndYear,
				fromdate = fromdate,
				todate = todate
			},
			Rows = rows,
			TotalCount = rows.Count,
			TotalQuantity = rows.Sum((ScheduleRegisterRow x) => x.quantity)
		};
	}

	public async Task<string?> ScheduleRegisterReportPDF(long scheduleid, DateTime? fromdate, DateTime? todate, long? warehousecode, string tenantcode, string? orientation = "landscape")
	{
		ScheduleRegisterReportResponse data = await GetScheduleRegisterReportAsync(scheduleid, fromdate, todate, warehousecode, tenantcode);
		if (data == null)
		{
			return null;
		}
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenantcode);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		string branchName = data.Rows.Select((ScheduleRegisterRow r) => r.warehousename).FirstOrDefault((string w) => !string.IsNullOrWhiteSpace(w));
		var payload = new
		{
			LogoImage = logoImage,
			CompanyName = (string)((dynamic)companyInfo)?.legal_name,
			BranchName = branchName,
			CompanyAddress = (string)((dynamic)companyInfo)?.address_line1,
			CompanyContactNo = (string)((dynamic)companyInfo)?.contact_number,
			CompanyEmail = (string)((dynamic)companyInfo)?.contact_email,
			tenant_code = tenantcode,
			Orientation = (string.IsNullOrWhiteSpace(orientation) ? "landscape" : orientation.Trim()),
			Header = data.Header,
			Rows = data.Rows,
			TotalCount = data.TotalCount,
			TotalQuantity = data.TotalQuantity
		};
		return await PostReportToServerAsync("/api/ScheduleReport/getschedulereport", payload);
	}

	public async Task<DepartmentGroupCollectionReportResponse> GetDepartmentGroupCollectionDataAsync(DateTime fromdate, DateTime todate, string tenant_code, decimal? dptcode = null, decimal? gcode = null, string? reportmode = "both")
	{
		string mode = (reportmode ?? "both").Trim().ToLowerInvariant();
		if (mode != "bill" && mode != "due")
		{
			mode = "both";
		}
		if (dptcode.HasValue && dptcode.Value <= 0m)
		{
			dptcode = null;
		}
		if (gcode.HasValue && gcode.Value <= 0m)
		{
			gcode = null;
		}
		DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
		DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
		using IDbConnection db = new NpgsqlConnection(_conn);
		DynamicParameters p = new DynamicParameters();
		p.Add("tenant_code", tenant_code, DbType.String);
		p.Add("fromUtc", fromUtc, DbType.DateTime);
		p.Add("toUtc", toUtc, DbType.DateTime);
		p.Add("dptcode", dptcode, DbType.Decimal);
		p.Add("gcode", gcode, DbType.Decimal);
		Dictionary<(decimal dpt, decimal grp), DepartmentGroupSectionDto> groupMap = new Dictionary<(decimal, decimal), DepartmentGroupSectionDto>();
		if (mode == "bill" || mode == "both")
		{
			List<object> billRows = (await db.QueryAsync<object>("\r\n                WITH filtered_bills AS MATERIALIZED (\r\n                    SELECT lrm.requestguid,\r\n                           lrm.requestguid::text AS requestguid_text,\r\n                           lrm.requestsnoprint,\r\n                           lrm.requestsno,\r\n                           lrm.requestdatetime,\r\n                           lrm.name,\r\n                           lrm.ageyears,\r\n                           lrm.agemonths,\r\n                           lrm.gender,\r\n                           lrm.address,\r\n                           lrm.mobileno,\r\n                           lrm.custid,\r\n                           lrm.discountamount,\r\n                           lrm.specialdiscount,\r\n                           lrm.ourdiscount,\r\n                           lrm.totalamount,\r\n                           lrm.paidamount,\r\n                           lrm.tenant_code\r\n                    FROM lab_request_master lrm\r\n                    WHERE lrm.tenant_code = @tenant_code\r\n                      AND COALESCE(lrm.isdeleted, false) = false\r\n                      AND COALESCE(lrm.deleted, false) = false\r\n                      AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))\r\n                      AND lrm.requestdatetime >= @fromUtc\r\n                      AND lrm.requestdatetime < @toUtc\r\n                      AND (\r\n                          (@dptcode IS NULL AND @gcode IS NULL)\r\n                          OR EXISTS (\r\n                              SELECT 1\r\n                              FROM lab_request_details lrd2\r\n                              LEFT JOIN test_master tm2 ON tm2.tcode = lrd2.tcode AND tm2.tenant_code = lrm.tenant_code AND COALESCE(tm2.deleted, false) = false\r\n                              LEFT JOIN group_master gm2 ON gm2.gcode = tm2.gcode AND gm2.tenant_code = lrm.tenant_code AND COALESCE(gm2.deleted, false) = false\r\n                              WHERE lrd2.requestguid = lrm.requestguid\r\n                                AND lrd2.tenant_code = lrm.tenant_code\r\n                                AND COALESCE(lrd2.isdeleted, false) = false\r\n                                AND (@dptcode IS NULL OR COALESCE(gm2.dptcode, gm2.departmentcode, 0) = @dptcode)\r\n                                AND (@gcode IS NULL OR COALESCE(gm2.gcode, 0) = @gcode)\r\n                          )\r\n                      )\r\n                ),\r\n                future_payments AS (\r\n                    SELECT bcb.request_guid,\r\n                           COALESCE(SUM(bcb.collectedamount), 0)::numeric AS future_paid\r\n                    FROM balancecollectionby bcb\r\n                    WHERE bcb.tenant_code = @tenant_code\r\n                      AND COALESCE(bcb.deleted, false) = false\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) >= @toUtc\r\n                      AND bcb.request_guid IN (SELECT requestguid_text FROM filtered_bills)\r\n                    GROUP BY bcb.request_guid\r\n                ),\r\n                bill_lines AS (\r\n                    SELECT lrm.requestguid_text AS requestguid,\r\n                           COALESCE(NULLIF(TRIM(lrm.requestsnoprint), ''), NULLIF(TRIM(lrm.requestsno::text), ''), lrm.requestguid_text) AS bill_no,\r\n                           lrm.requestdatetime AS bill_date,\r\n                           COALESCE(NULLIF(TRIM(lrm.name), ''), '') AS patient_name,\r\n                           TRIM(CONCAT(\r\n                               CASE WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0'\r\n                                    THEN CONCAT(TRIM(lrm.ageyears), 'Y',\r\n                                         CASE WHEN NULLIF(TRIM(COALESCE(lrm.agemonths, '')), '') IS NOT NULL AND TRIM(lrm.agemonths) != '0'\r\n                                              THEN CONCAT(' ', TRIM(lrm.agemonths), 'M') ELSE '' END)\r\n                                    ELSE '' END,\r\n                               CASE WHEN COALESCE(NULLIF(TRIM(lrm.gender), ''), NULLIF(TRIM(cm.gender), ''), '') != ''\r\n                                    THEN CONCAT(\r\n                                        CASE WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0' THEN ' / ' ELSE '' END,\r\n                                        COALESCE(NULLIF(TRIM(lrm.gender), ''), NULLIF(TRIM(cm.gender), ''), '')\r\n                                    )\r\n                                    ELSE '' END\r\n                           )) AS age_gender,\r\n                           COALESCE(\r\n                               NULLIF(TRIM(lrm.address), ''),\r\n                               NULLIF(CONCAT_WS(', ',\r\n                                   NULLIF(TRIM(cm.street), ''),\r\n                                   NULLIF(TRIM(cm.area), ''),\r\n                                   NULLIF(TRIM(cm.city), ''),\r\n                                   NULLIF(TRIM(cm.state), ''),\r\n                                   NULLIF(TRIM(cm.zipcode), '')\r\n                               ), ''),\r\n                               ''\r\n                           ) AS address,\r\n                           COALESCE(NULLIF(TRIM(lrm.mobileno), ''), NULLIF(TRIM(cm.mobile), ''), '') AS mobile_no,\r\n                           (COALESCE(lrm.discountamount,0) + COALESCE(lrm.specialdiscount,0) + COALESCE(lrm.ourdiscount,0))::numeric AS bill_discount,\r\n                           COALESCE(lrm.totalamount,0)::numeric AS bill_total,\r\n                           GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - COALESCE(fp.future_paid,0))::numeric AS bill_paid,\r\n                           COALESCE(dm.dptcode, 0)::numeric AS dptcode,\r\n                           COALESCE(NULLIF(TRIM(dm.name), ''), 'OTHER SERVICES') AS department_name,\r\n                           COALESCE(gm.gcode, 0)::numeric AS gcode,\r\n                           COALESCE(NULLIF(TRIM(gm.name), ''), NULLIF(UPPER(lrd.chargetype), ''), 'GENERAL') AS group_name,\r\n                           COALESCE(NULLIF(TRIM(tm.name), ''), NULLIF(TRIM(lrd.item_name), ''), 'General Service') AS test_name,\r\n                           g.line_gross,\r\n                           CASE WHEN SUM(g.line_gross) OVER w > 0 THEN g.line_gross / SUM(g.line_gross) OVER w\r\n                                ELSE 1.0 / COUNT(*) OVER w END AS share\r\n                    FROM filtered_bills lrm\r\n                    JOIN lab_request_details lrd\r\n                      ON lrd.requestguid = lrm.requestguid AND lrd.tenant_code = lrm.tenant_code\r\n                     AND COALESCE(lrd.isdeleted, false) = false\r\n                    CROSS JOIN LATERAL (\r\n                        SELECT GREATEST(COALESCE(lrd.testamount,0),\r\n                                        COALESCE(lrd.newamount,0) + COALESCE(lrd.discount,0),\r\n                                        COALESCE(lrd.testrate,0) * COALESCE(lrd.qty,1))::numeric AS line_gross\r\n                    ) g\r\n                    LEFT JOIN future_payments fp ON fp.request_guid = lrm.requestguid_text\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid\r\n                    LEFT JOIN test_master tm ON tm.tcode = lrd.tcode AND tm.tenant_code = lrm.tenant_code AND COALESCE(tm.deleted, false) = false\r\n                    LEFT JOIN group_master gm ON gm.gcode = tm.gcode AND gm.tenant_code = lrm.tenant_code AND COALESCE(gm.deleted, false) = false\r\n                    LEFT JOIN department_master dm ON dm.dptcode = COALESCE(gm.dptcode, gm.departmentcode) AND dm.tenant_code = lrm.tenant_code AND COALESCE(dm.deleted, false) = false\r\n                    WINDOW w AS (PARTITION BY lrm.requestguid)\r\n                ),\r\n                bill_paymodes AS (\r\n                    SELECT bcb.request_guid,\r\n                           STRING_AGG(DISTINCT\r\n                               CASE\r\n                                   WHEN UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(bcb.collection_type),''), 'CASH')) = 'MIXED'\r\n                                        OR ((COALESCE(lrm.pmc1_amount,0) > 0.004)::int + (COALESCE(lrm.pmc2_amount,0) > 0.004)::int + (COALESCE(lrm.pmc3_amount,0) > 0.004)::int) > 1\r\n                                   THEN CONCAT_WS(', ',\r\n                                       CASE WHEN COALESCE(lrm.pmc1_amount,0) > 0.004 THEN COALESCE(NULLIF(TRIM(pm1.name),''), 'CASH') END,\r\n                                       CASE WHEN COALESCE(lrm.pmc2_amount,0) > 0.004 THEN COALESCE(NULLIF(TRIM(pm2.name),''), 'CARD') END,\r\n                                       CASE WHEN COALESCE(lrm.pmc3_amount,0) > 0.004 THEN COALESCE(NULLIF(TRIM(pm3.name),''), 'UPI') END)\r\n                                   ELSE UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(bcb.collection_type),''), 'CASH'))\r\n                               END, ', ') AS paymode_label\r\n                    FROM balancecollectionby bcb\r\n                    JOIN lab_request_master lrm ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code\r\n                    LEFT JOIN paymode_master pm ON pm.pmcode = bcb.pmcode AND pm.tenant_code = bcb.tenant_code AND COALESCE(pm.deleted, false) = false\r\n                    LEFT JOIN paymode_master pm1 ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0','')) AND COALESCE(pm1.deleted, false) = false\r\n                    LEFT JOIN paymode_master pm2 ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0','')) AND COALESCE(pm2.deleted, false) = false\r\n                    LEFT JOIN paymode_master pm3 ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0','')) AND COALESCE(pm3.deleted, false) = false\r\n                    WHERE bcb.tenant_code = @tenant_code\r\n                      AND COALESCE(bcb.deleted, false) = false\r\n                      AND COALESCE(bcb.collectedamount, 0) > 0.004\r\n                      AND UPPER(COALESCE(bcb.collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')\r\n                      AND bcb.request_guid IN (SELECT requestguid_text FROM filtered_bills)\r\n                    GROUP BY bcb.request_guid\r\n                )\r\n                SELECT bl.requestguid,\r\n                       bl.bill_no,\r\n                       bl.bill_date,\r\n                       bl.patient_name,\r\n                       bl.age_gender,\r\n                       bl.address,\r\n                       bl.mobile_no,\r\n                       bl.dptcode,\r\n                       bl.department_name,\r\n                       bl.gcode,\r\n                       bl.group_name,\r\n                       STRING_AGG(DISTINCT bl.test_name, ', ') AS test_names,\r\n                       COALESCE(MAX(bp.paymode_label), CASE WHEN MAX(bl.bill_paid) > 0 THEN 'CASH' ELSE 'DUE' END) AS paymode,\r\n                       ROUND(MAX(bl.bill_total) * SUM(bl.share), 2) AS total_amount,\r\n                       ROUND(MAX(bl.bill_discount) * SUM(bl.share), 2) AS discount_amount,\r\n                       ROUND(MAX(bl.bill_paid) * SUM(bl.share), 2) AS paid_amount,\r\n                       ROUND(GREATEST(0, MAX(bl.bill_total) - MAX(bl.bill_paid)) * SUM(bl.share), 2) AS balance_amount,\r\n                       SUM(bl.share)::numeric AS group_share\r\n                FROM bill_lines bl\r\n                LEFT JOIN bill_paymodes bp ON bp.request_guid = bl.requestguid\r\n                WHERE (@dptcode IS NULL OR bl.dptcode = @dptcode)\r\n                  AND (@gcode IS NULL OR bl.gcode = @gcode)\r\n                GROUP BY bl.requestguid, bl.bill_no, bl.bill_date, bl.patient_name, bl.age_gender, bl.address, bl.mobile_no,\r\n                         bl.dptcode, bl.department_name, bl.gcode, bl.group_name\r\n                ORDER BY bl.department_name, bl.group_name, bl.bill_date, bl.patient_name;", p, null, 120)).ToList();
			foreach (dynamic r in billRows)
			{
				DepartmentGroupSectionDto sec = GetOrCreateGroup((decimal)r.dptcode, (string)r.department_name, (decimal)r.gcode, (string)r.group_name);
				DepartmentGroupCollectionRowDto row = new DepartmentGroupCollectionRowDto
				{
					sl_no = sec.bill_rows.Count + 1,
					collection_source = "BILL",
					bill_date = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)r.bill_date),
					bill_no = (string)(r.bill_no ?? ""),
					patient_name = (string)(r.patient_name ?? ""),
					age_gender = (string)(r.age_gender ?? ""),
					address = (string)(r.address ?? ""),
					mobile_no = (string)(r.mobile_no ?? ""),
					test_names = (string)(r.test_names ?? ""),
					paymode = (string)(r.paymode ?? ""),
					total_amount = (decimal)(r.total_amount ?? ((object)0m)),
					discount_amount = (decimal)(r.discount_amount ?? ((object)0m)),
					paid_amount = (decimal)(r.paid_amount ?? ((object)0m)),
					balance_amount = (decimal)(r.balance_amount ?? ((object)0m))
				};
				sec.bill_rows.Add(row);
				sec.bill_total_amount += row.total_amount;
				sec.bill_discount_amount += row.discount_amount;
				sec.bill_paid_amount += row.paid_amount;
				sec.bill_balance_amount += row.balance_amount;
			}
			List<object> billPmRows = (await db.QueryAsync<object>("\r\n                WITH coll_base AS (\r\n                    SELECT bcb.request_guid,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(bcb.collection_type),''), 'CASH')) AS raw_paymode,\r\n                           bcb.collectedamount::numeric AS collectedamount,\r\n                           COALESCE(lrm.pmc1_amount, 0)::numeric AS pmc1_amt,\r\n                           COALESCE(lrm.pmc2_amount, 0)::numeric AS pmc2_amt,\r\n                           COALESCE(lrm.pmc3_amount, 0)::numeric AS pmc3_amt,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm1.name),''), 'CASH')) AS pmc1_name,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm2.name),''), 'CARD')) AS pmc2_name,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm3.name),''), 'UPI'))  AS pmc3_name\r\n                    FROM balancecollectionby bcb\r\n                    JOIN lab_request_master lrm ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code\r\n                    LEFT JOIN paymode_master pm ON pm.pmcode = bcb.pmcode AND pm.tenant_code = bcb.tenant_code AND COALESCE(pm.deleted,false)=false\r\n                    LEFT JOIN paymode_master pm1 ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0','')) AND COALESCE(pm1.deleted,false)=false\r\n                    LEFT JOIN paymode_master pm2 ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0','')) AND COALESCE(pm2.deleted,false)=false\r\n                    LEFT JOIN paymode_master pm3 ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0','')) AND COALESCE(pm3.deleted,false)=false\r\n                    WHERE bcb.tenant_code = @tenant_code\r\n                      AND COALESCE(bcb.deleted, false) = false\r\n                      AND COALESCE(bcb.collectedamount, 0) > 0.004\r\n                      AND UPPER(COALESCE(bcb.collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromUtc\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) < @toUtc\r\n                      AND lrm.requestdatetime >= @fromUtc\r\n                      AND lrm.requestdatetime < @toUtc\r\n                      AND COALESCE(lrm.isdeleted, false) = false\r\n                      AND COALESCE(lrm.deleted, false) = false\r\n                      AND (\r\n                          (@dptcode IS NULL AND @gcode IS NULL)\r\n                          OR EXISTS (\r\n                              SELECT 1\r\n                              FROM lab_request_details lrd2\r\n                              LEFT JOIN test_master tm2 ON tm2.tcode = lrd2.tcode AND tm2.tenant_code = lrm.tenant_code AND COALESCE(tm2.deleted, false) = false\r\n                              LEFT JOIN group_master gm2 ON gm2.gcode = tm2.gcode AND gm2.tenant_code = lrm.tenant_code AND COALESCE(gm2.deleted, false) = false\r\n                              WHERE lrd2.requestguid = lrm.requestguid\r\n                                AND lrd2.tenant_code = lrm.tenant_code\r\n                                AND COALESCE(lrd2.isdeleted, false) = false\r\n                                AND (@dptcode IS NULL OR COALESCE(gm2.dptcode, gm2.departmentcode, 0) = @dptcode)\r\n                                AND (@gcode IS NULL OR COALESCE(gm2.gcode, 0) = @gcode)\r\n                          )\r\n                      )\r\n                ),\r\n                coll AS (\r\n                    SELECT cb.request_guid,\r\n                           split.paymode,\r\n                           SUM(split.amt)::numeric AS amount\r\n                    FROM coll_base cb\r\n                    CROSS JOIN LATERAL (\r\n                        SELECT cb.pmc1_name AS paymode, cb.collectedamount * (cb.pmc1_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt\r\n                        WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc1_amt > 0.004\r\n                        UNION ALL\r\n                        SELECT cb.pmc2_name AS paymode, cb.collectedamount * (cb.pmc2_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt\r\n                        WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc2_amt > 0.004\r\n                        UNION ALL\r\n                        SELECT cb.pmc3_name AS paymode, cb.collectedamount * (cb.pmc3_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt\r\n                        WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc3_amt > 0.004\r\n                        UNION ALL\r\n                        SELECT cb.raw_paymode AS paymode, cb.collectedamount AS amt\r\n                        WHERE NOT ((cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004)\r\n                    ) split\r\n                    GROUP BY cb.request_guid, split.paymode\r\n                ),\r\n                bill_grp_share AS (\r\n                    SELECT lrm.requestguid::text AS requestguid,\r\n                           COALESCE(dm.dptcode, 0)::numeric AS dptcode,\r\n                           COALESCE(gm.gcode, 0)::numeric AS gcode,\r\n                           (CASE WHEN SUM(g.line_gross) OVER w > 0 THEN g.line_gross / SUM(g.line_gross) OVER w\r\n                                 ELSE 1.0 / COUNT(*) OVER w END)::numeric AS share\r\n                    FROM lab_request_master lrm\r\n                    JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid AND lrd.tenant_code = lrm.tenant_code AND COALESCE(lrd.isdeleted, false) = false\r\n                    CROSS JOIN LATERAL (\r\n                        SELECT GREATEST(COALESCE(lrd.testamount,0),\r\n                                        COALESCE(lrd.newamount,0) + COALESCE(lrd.discount,0),\r\n                                        COALESCE(lrd.testrate,0) * COALESCE(lrd.qty,1))::numeric AS line_gross\r\n                    ) g\r\n                    LEFT JOIN test_master tm ON tm.tcode = lrd.tcode AND tm.tenant_code = lrm.tenant_code AND COALESCE(tm.deleted, false) = false\r\n                    LEFT JOIN group_master gm ON gm.gcode = tm.gcode AND gm.tenant_code = lrm.tenant_code AND COALESCE(gm.deleted, false) = false\r\n                    LEFT JOIN department_master dm ON dm.dptcode = COALESCE(gm.dptcode, gm.departmentcode) AND dm.tenant_code = lrm.tenant_code AND COALESCE(dm.deleted, false) = false\r\n                    WHERE lrm.tenant_code = @tenant_code\r\n                      AND lrm.requestdatetime >= @fromUtc\r\n                      AND lrm.requestdatetime < @toUtc\r\n                      AND COALESCE(lrm.isdeleted, false) = false\r\n                      AND COALESCE(lrm.deleted, false) = false\r\n                    WINDOW w AS (PARTITION BY lrm.requestguid)\r\n                ),\r\n                grp_share_agg AS (\r\n                    SELECT requestguid, dptcode, gcode, SUM(share) AS share\r\n                    FROM bill_grp_share\r\n                    WHERE (@dptcode IS NULL OR dptcode = @dptcode)\r\n                      AND (@gcode IS NULL OR gcode = @gcode)\r\n                    GROUP BY requestguid, dptcode, gcode\r\n                )\r\n                SELECT gs.dptcode, gs.gcode, c.paymode, ROUND(SUM(c.amount * gs.share), 2) AS amount\r\n                FROM coll c\r\n                JOIN grp_share_agg gs ON gs.requestguid = c.request_guid\r\n                GROUP BY gs.dptcode, gs.gcode, c.paymode;", p, null, 120)).ToList();
			foreach (dynamic pm in billPmRows)
			{
				decimal dpt = (decimal)pm.dptcode;
				decimal grp = (decimal)pm.gcode;
				if (groupMap.TryGetValue((dpt, grp), out DepartmentGroupSectionDto sec2))
				{
					string pmName = (string)(pm.paymode ?? "CASH");
					decimal amt = (decimal)(pm.amount ?? ((object)0m));
					DepartmentGroupPaymodeSummaryDto existing = sec2.paymode_summary.FirstOrDefault((DepartmentGroupPaymodeSummaryDto x) => x.paymode.Equals(pmName, StringComparison.OrdinalIgnoreCase));
					if (existing == null)
					{
						sec2.paymode_summary.Add(new DepartmentGroupPaymodeSummaryDto
						{
							paymode = pmName,
							bill_amount = amt,
							total_amount = amt
						});
					}
					else
					{
						existing.bill_amount += amt;
						existing.total_amount += amt;
					}
					sec2 = null;
				}
			}
		}
		if (mode == "due" || mode == "both")
		{
			List<object> dueRows = (await db.QueryAsync<object>("\r\n                WITH due_coll AS (\r\n                    SELECT bcb.request_guid,\r\n                           MAX(COALESCE(bcb.collected_date, bcb.entereddate)) AS collected_date,\r\n                           SUM(bcb.collectedamount)::numeric AS due_paid,\r\n                           STRING_AGG(DISTINCT UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(bcb.collection_type),''), 'CASH')), ', ') AS paymode_label\r\n                    FROM balancecollectionby bcb\r\n                    JOIN lab_request_master lrm ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code\r\n                    LEFT JOIN paymode_master pm ON pm.pmcode = bcb.pmcode AND pm.tenant_code = bcb.tenant_code AND COALESCE(pm.deleted, false) = false\r\n                    WHERE bcb.tenant_code = @tenant_code\r\n                      AND COALESCE(bcb.deleted, false) = false\r\n                      AND COALESCE(bcb.collectedamount, 0) > 0.004\r\n                      AND UPPER(COALESCE(bcb.collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromUtc\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) < @toUtc\r\n                      AND lrm.requestdatetime < @fromUtc\r\n                      AND COALESCE(lrm.isdeleted, false) = false\r\n                      AND COALESCE(lrm.deleted, false) = false\r\n                      AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))\r\n                      AND (\r\n                          (@dptcode IS NULL AND @gcode IS NULL)\r\n                          OR EXISTS (\r\n                              SELECT 1\r\n                              FROM lab_request_details lrd2\r\n                              LEFT JOIN test_master tm2 ON tm2.tcode = lrd2.tcode AND tm2.tenant_code = lrm.tenant_code AND COALESCE(tm2.deleted, false) = false\r\n                              LEFT JOIN group_master gm2 ON gm2.gcode = tm2.gcode AND gm2.tenant_code = lrm.tenant_code AND COALESCE(gm2.deleted, false) = false\r\n                              WHERE lrd2.requestguid = lrm.requestguid\r\n                                AND lrd2.tenant_code = lrm.tenant_code\r\n                                AND COALESCE(lrd2.isdeleted, false) = false\r\n                                AND (@dptcode IS NULL OR COALESCE(gm2.dptcode, gm2.departmentcode, 0) = @dptcode)\r\n                                AND (@gcode IS NULL OR COALESCE(gm2.gcode, 0) = @gcode)\r\n                          )\r\n                      )\r\n                    GROUP BY bcb.request_guid\r\n                ),\r\n                due_lines AS (\r\n                    SELECT lrm.requestguid::text AS requestguid,\r\n                           COALESCE(NULLIF(TRIM(lrm.requestsnoprint), ''), NULLIF(TRIM(lrm.requestsno::text), ''), lrm.requestguid::text) AS bill_no,\r\n                           COALESCE(NULLIF(TRIM(cm.custcode::text), ''), NULLIF(TRIM(cm.bhcustcode::text), ''), '') AS custcode,\r\n                           lrm.requestdatetime AS bill_date,\r\n                           dc.collected_date,\r\n                           dc.due_paid,\r\n                           dc.paymode_label,\r\n                           COALESCE(NULLIF(TRIM(lrm.name), ''), '') AS patient_name,\r\n                           TRIM(CONCAT(\r\n                               CASE WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0'\r\n                                    THEN CONCAT(TRIM(lrm.ageyears), 'Y',\r\n                                         CASE WHEN NULLIF(TRIM(COALESCE(lrm.agemonths, '')), '') IS NOT NULL AND TRIM(lrm.agemonths) != '0'\r\n                                              THEN CONCAT(' ', TRIM(lrm.agemonths), 'M') ELSE '' END)\r\n                                    ELSE '' END,\r\n                               CASE WHEN COALESCE(NULLIF(TRIM(lrm.gender), ''), NULLIF(TRIM(cm.gender), ''), '') != ''\r\n                                    THEN CONCAT(\r\n                                        CASE WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0' THEN ' / ' ELSE '' END,\r\n                                        COALESCE(NULLIF(TRIM(lrm.gender), ''), NULLIF(TRIM(cm.gender), ''), '')\r\n                                    )\r\n                                    ELSE '' END\r\n                           )) AS age_gender,\r\n                           COALESCE(\r\n                               NULLIF(TRIM(lrm.address), ''),\r\n                               NULLIF(CONCAT_WS(', ',\r\n                                   NULLIF(TRIM(cm.street), ''),\r\n                                   NULLIF(TRIM(cm.area), ''),\r\n                                   NULLIF(TRIM(cm.city), ''),\r\n                                   NULLIF(TRIM(cm.state), ''),\r\n                                   NULLIF(TRIM(cm.zipcode), '')\r\n                               ), ''),\r\n                               ''\r\n                           ) AS address,\r\n                           COALESCE(NULLIF(TRIM(lrm.mobileno), ''), NULLIF(TRIM(cm.mobile), ''), '') AS mobile_no,\r\n                           (COALESCE(lrm.discountamount,0) + COALESCE(lrm.specialdiscount,0) + COALESCE(lrm.ourdiscount,0))::numeric AS bill_discount,\r\n                           COALESCE(lrm.totalamount,0)::numeric AS bill_total,\r\n                           GREATEST(0, COALESCE(lrm.totalamount,0) - COALESCE(lrm.paidamount,0))::numeric AS bill_balance,\r\n                           COALESCE(dm.dptcode, 0)::numeric AS dptcode,\r\n                           COALESCE(NULLIF(TRIM(dm.name), ''), 'OTHER SERVICES') AS department_name,\r\n                           COALESCE(gm.gcode, 0)::numeric AS gcode,\r\n                           COALESCE(NULLIF(TRIM(gm.name), ''), NULLIF(UPPER(lrd.chargetype), ''), 'GENERAL') AS group_name,\r\n                           COALESCE(NULLIF(TRIM(tm.name), ''), NULLIF(TRIM(lrd.item_name), ''), 'General Service') AS test_name,\r\n                           CASE WHEN SUM(g.line_gross) OVER w > 0 THEN g.line_gross / SUM(g.line_gross) OVER w\r\n                                ELSE 1.0 / COUNT(*) OVER w END AS share\r\n                    FROM due_coll dc\r\n                    JOIN lab_request_master lrm ON lrm.requestguid::text = dc.request_guid AND lrm.tenant_code = @tenant_code\r\n                    JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid AND lrd.tenant_code = lrm.tenant_code AND COALESCE(lrd.isdeleted, false) = false\r\n                    CROSS JOIN LATERAL (\r\n                        SELECT GREATEST(COALESCE(lrd.testamount,0),\r\n                                        COALESCE(lrd.newamount,0) + COALESCE(lrd.discount,0),\r\n                                        COALESCE(lrd.testrate,0) * COALESCE(lrd.qty,1))::numeric AS line_gross\r\n                    ) g\r\n                    LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid\r\n                    LEFT JOIN test_master tm ON tm.tcode = lrd.tcode AND tm.tenant_code = lrm.tenant_code AND COALESCE(tm.deleted, false) = false\r\n                    LEFT JOIN group_master gm ON gm.gcode = tm.gcode AND gm.tenant_code = lrm.tenant_code AND COALESCE(gm.deleted, false) = false\r\n                    LEFT JOIN department_master dm ON dm.dptcode = COALESCE(gm.dptcode, gm.departmentcode) AND dm.tenant_code = lrm.tenant_code AND COALESCE(dm.deleted, false) = false\r\n                    WINDOW w AS (PARTITION BY lrm.requestguid)\r\n                )\r\n                SELECT dl.requestguid,\r\n                       dl.bill_no,\r\n                       dl.custcode,\r\n                       dl.bill_date,\r\n                       dl.collected_date,\r\n                       dl.patient_name,\r\n                       dl.age_gender,\r\n                       dl.address,\r\n                       dl.mobile_no,\r\n                       dl.dptcode,\r\n                       dl.department_name,\r\n                       dl.gcode,\r\n                       dl.group_name,\r\n                       STRING_AGG(DISTINCT dl.test_name, ', ') AS test_names,\r\n                       MAX(dl.paymode_label) AS paymode,\r\n                       ROUND(MAX(dl.bill_total) * SUM(dl.share), 2) AS total_amount,\r\n                       ROUND(MAX(dl.bill_discount) * SUM(dl.share), 2) AS discount_amount,\r\n                       ROUND(MAX(dl.due_paid) * SUM(dl.share), 2) AS paid_amount,\r\n                       ROUND(MAX(dl.bill_balance) * SUM(dl.share), 2) AS balance_amount\r\n                FROM due_lines dl\r\n                WHERE (@dptcode IS NULL OR dl.dptcode = @dptcode)\r\n                  AND (@gcode IS NULL OR dl.gcode = @gcode)\r\n                GROUP BY dl.requestguid, dl.bill_no, dl.custcode, dl.bill_date, dl.collected_date, dl.patient_name, dl.age_gender, dl.address, dl.mobile_no,\r\n                         dl.dptcode, dl.department_name, dl.gcode, dl.group_name\r\n                ORDER BY dl.department_name, dl.group_name, dl.collected_date, dl.patient_name;", p, null, 120)).ToList();
			foreach (dynamic r2 in dueRows)
			{
				DepartmentGroupSectionDto sec3 = GetOrCreateGroup((decimal)r2.dptcode, (string)r2.department_name, (decimal)r2.gcode, (string)r2.group_name);
				DepartmentGroupCollectionRowDto row2 = new DepartmentGroupCollectionRowDto
				{
					sl_no = sec3.due_rows.Count + 1,
					collection_source = "DUE",
					bill_date = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)r2.bill_date),
					collected_date = ((r2.collected_date != null) ? new DateTime?(AppTimeZoneHelper.ToLocalTimeSafe((DateTime)r2.collected_date)) : ((DateTime?)null)),
					bill_no = (string)(r2.bill_no ?? ""),
					patient_name = (string)(r2.patient_name ?? ""),
					age_gender = (string)(r2.age_gender ?? ""),
					address = (string)(r2.address ?? ""),
					mobile_no = (string)(r2.mobile_no ?? ""),
					test_names = (string)(r2.test_names ?? ""),
					paymode = (string)(r2.paymode ?? "CASH"),
					total_amount = (decimal)(r2.total_amount ?? ((object)0m)),
					discount_amount = (decimal)(r2.discount_amount ?? ((object)0m)),
					paid_amount = (decimal)(r2.paid_amount ?? ((object)0m)),
					balance_amount = (decimal)(r2.balance_amount ?? ((object)0m))
				};
				sec3.due_rows.Add(row2);
				sec3.due_total_amount += row2.total_amount;
				sec3.due_discount_amount += row2.discount_amount;
				sec3.due_paid_amount += row2.paid_amount;
				sec3.due_balance_amount += row2.balance_amount;
				string pmName2 = row2.paymode;
				DepartmentGroupPaymodeSummaryDto existing2 = sec3.paymode_summary.FirstOrDefault((DepartmentGroupPaymodeSummaryDto x) => x.paymode.Equals(pmName2, StringComparison.OrdinalIgnoreCase));
				if (existing2 == null)
				{
					sec3.paymode_summary.Add(new DepartmentGroupPaymodeSummaryDto
					{
						paymode = pmName2,
						due_amount = row2.paid_amount,
						total_amount = row2.paid_amount
					});
				}
				else
				{
					existing2.due_amount += row2.paid_amount;
					existing2.total_amount += row2.paid_amount;
				}
			}
		}
		List<DepartmentGroupSectionDto> sections = (from s in groupMap.Values
			orderby s.department_name, s.group_name
			select s).ToList();
		Dictionary<string, DepartmentGroupPaymodeSummaryDto> overallPaymodes = new Dictionary<string, DepartmentGroupPaymodeSummaryDto>(StringComparer.OrdinalIgnoreCase);
		foreach (DepartmentGroupSectionDto sec4 in sections)
		{
			sec4.group_total_collection = sec4.bill_paid_amount + sec4.due_paid_amount;
			sec4.paymode_summary = sec4.paymode_summary.OrderBy((DepartmentGroupPaymodeSummaryDto x) => x.paymode).ToList();
			foreach (DepartmentGroupPaymodeSummaryDto pm2 in sec4.paymode_summary)
			{
				if (!overallPaymodes.TryGetValue(pm2.paymode, out DepartmentGroupPaymodeSummaryDto agg))
				{
					agg = new DepartmentGroupPaymodeSummaryDto
					{
						paymode = pm2.paymode
					};
					overallPaymodes[pm2.paymode] = agg;
				}
				agg.bill_amount += pm2.bill_amount;
				agg.due_amount += pm2.due_amount;
				agg.total_amount += pm2.total_amount;
				agg = null;
			}
		}
		string deptFilterName = null;
		if (dptcode.HasValue)
		{
			deptFilterName = await db.QueryFirstOrDefaultAsync<string>("SELECT name FROM department_master WHERE dptcode = @dptcode AND tenant_code = @tenant_code AND COALESCE(deleted, false) = false LIMIT 1", new { dptcode, tenant_code });
		}
		string grpFilterName = null;
		if (gcode.HasValue)
		{
			grpFilterName = await db.QueryFirstOrDefaultAsync<string>("SELECT name FROM group_master WHERE gcode = @gcode AND tenant_code = @tenant_code AND COALESCE(deleted, false) = false LIMIT 1", new { gcode, tenant_code });
		}
		return new DepartmentGroupCollectionReportResponse
		{
			fromdate = fromdate,
			todate = todate,
			reportmode = mode,
			department_filter_name = deptFilterName,
			group_filter_name = grpFilterName,
			groups = sections,
			overall_paymode_summary = overallPaymodes.Values.OrderBy((DepartmentGroupPaymodeSummaryDto x) => x.paymode).ToList(),
			total_bill_count = sections.Sum((DepartmentGroupSectionDto x) => x.bill_rows.Count),
			total_due_count = sections.Sum((DepartmentGroupSectionDto x) => x.due_rows.Count),
			grand_total_amount = sections.Sum((DepartmentGroupSectionDto x) => x.bill_total_amount),
			grand_discount_amount = sections.Sum((DepartmentGroupSectionDto x) => x.bill_discount_amount),
			grand_bill_paid = sections.Sum((DepartmentGroupSectionDto x) => x.bill_paid_amount),
			grand_due_paid = sections.Sum((DepartmentGroupSectionDto x) => x.due_paid_amount),
			grand_total_collection = sections.Sum((DepartmentGroupSectionDto x) => x.group_total_collection)
		};
		DepartmentGroupSectionDto GetOrCreateGroup(decimal num, string dptName, decimal num2, string grpName)
		{
			(decimal, decimal) key = (num, num2);
			if (!groupMap.TryGetValue(key, out DepartmentGroupSectionDto value))
			{
				value = new DepartmentGroupSectionDto
				{
					dptcode = num,
					department_name = dptName,
					gcode = num2,
					group_name = grpName
				};
				groupMap[key] = value;
			}
			return value;
		}
	}

	public async Task<string?> DepartmentGroupCollectionReportPDF(DateTime fromdate, DateTime todate, string tenant_code, decimal? dptcode = null, decimal? gcode = null, string? reportmode = "both")
	{
		DepartmentGroupCollectionReportResponse data = await GetDepartmentGroupCollectionDataAsync(fromdate, todate, tenant_code, dptcode, gcode, reportmode);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		var payload = new
		{
			LogoImage = logoImage,
			CompanyName = (string)((dynamic)companyInfo)?.legal_name,
			BranchName = (string)null,
			CompanyAddress = (string)((dynamic)companyInfo)?.address_line1,
			CompanyContactNo = (string)((dynamic)companyInfo)?.contact_number,
			CompanyEmail = (string)((dynamic)companyInfo)?.contact_email,
			tenant_code = tenant_code,
			fromdate = data.fromdate,
			todate = data.todate,
			reportmode = data.reportmode,
			department_filter_name = data.department_filter_name,
			group_filter_name = data.group_filter_name,
			groups = data.groups,
			overall_paymode_summary = data.overall_paymode_summary,
			total_bill_count = data.total_bill_count,
			total_due_count = data.total_due_count,
			grand_total_amount = data.grand_total_amount,
			grand_discount_amount = data.grand_discount_amount,
			grand_bill_paid = data.grand_bill_paid,
			grand_due_paid = data.grand_due_paid,
			grand_total_collection = data.grand_total_collection
		};
		return await PostReportToServerAsync("/api/DepartmentGroupCollectionReport/getdepartmentgroupcollectionreport", payload);
	}

	public async Task<ConsolidatedAdvanceReportResponse> GetConsolidatedAdvanceDataAsync(DateTime fromdate, DateTime todate, string tenant_code, string? advancetype = "all")
	{
		string typeFilter = (advancetype ?? "all").Trim().ToLowerInvariant();
		if (typeFilter == "refunded")
		{
			typeFilter = "refund";
		}
		if (typeFilter != "deposit" && typeFilter != "refund" && typeFilter != "used")
		{
			typeFilter = "all";
		}
		DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
		DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
		using IDbConnection db = new NpgsqlConnection(_conn);
		DynamicParameters p = new DynamicParameters();
		p.Add("tenant_code", tenant_code, DbType.String);
		p.Add("fromUtc", fromUtc, DbType.DateTime);
		p.Add("toUtc", toUtc, DbType.DateTime);
		p.Add("typeFilter", typeFilter, DbType.String);
		List<ConsolidatedAdvanceRowDto> allRows = new List<ConsolidatedAdvanceRowDto>();
		if (typeFilter == "all" || typeFilter == "deposit" || typeFilter == "refund")
		{
			List<object> drRows = (await db.QueryAsync<object>("\r\n                SELECT CASE WHEN rm.receipttype = 'ADVANCE' THEN 'DEPOSIT' ELSE 'REFUND' END AS trans_type,\r\n                       rm.receiptdate AS trans_date,\r\n                       COALESCE(NULLIF(TRIM(rm.receiptsnoprint), ''), rm.receiptguid::text) AS receipt_or_bill_no,\r\n                       COALESCE(NULLIF(TRIM(CONCAT_WS(' ', NULLIF(TRIM(cm.initial), ''), NULLIF(TRIM(cm.name), ''))), ''), '') AS patient_name,\r\n                       TRIM(CONCAT(\r\n                           CASE WHEN COALESCE(cm.ageyears, 0) > 0\r\n                                THEN CONCAT(cm.ageyears::text, 'Y',\r\n                                     CASE WHEN COALESCE(cm.agemonths, 0) > 0 THEN CONCAT(' ', cm.agemonths::text, 'M') ELSE '' END)\r\n                                ELSE '' END,\r\n                           CASE WHEN COALESCE(NULLIF(TRIM(cm.gender), ''), '') != ''\r\n                                THEN CONCAT(\r\n                                    CASE WHEN COALESCE(cm.ageyears, 0) > 0 THEN ' / ' ELSE '' END,\r\n                                    TRIM(cm.gender)\r\n                                )\r\n                                ELSE '' END\r\n                       )) AS age_gender,\r\n                       COALESCE(NULLIF(CONCAT_WS(', ',\r\n                           NULLIF(TRIM(cm.street), ''),\r\n                           NULLIF(TRIM(cm.area), ''),\r\n                           NULLIF(TRIM(cm.city), ''),\r\n                           NULLIF(TRIM(cm.state), ''),\r\n                           NULLIF(TRIM(cm.zipcode), '')\r\n                       ), ''), '') AS address,\r\n                       COALESCE(NULLIF(TRIM(cm.mobile), ''), NULLIF(TRIM(cm.phone), ''), '') AS mobile_no,\r\n                       UPPER(COALESCE(NULLIF(TRIM(pm.name), ''), 'CASH')) AS paymode,\r\n                       COALESCE(rm.amountpaid, 0)::numeric AS amount\r\n                FROM receipt_master rm\r\n                LEFT JOIN paymode_master pm\r\n                  ON pm.pmcode = rm.pmcode AND pm.tenant_code = rm.tenant_code AND COALESCE(pm.deleted, false) = false\r\n                LEFT JOIN customerdb.customer_master cm ON cm.custid = rm.custid\r\n                WHERE rm.tenant_code = @tenant_code\r\n                  AND rm.receipttype IN ('ADVANCE', 'ADVANCE_REFUND')\r\n                  AND COALESCE(rm.isdeleted, false) = false\r\n                  AND COALESCE(rm.deleted, false) = false\r\n                  AND rm.receiptdate >= @fromUtc\r\n                  AND rm.receiptdate < @toUtc\r\n                  AND (\r\n                      @typeFilter = 'all'\r\n                      OR (@typeFilter = 'deposit' AND rm.receipttype = 'ADVANCE')\r\n                      OR (@typeFilter = 'refund' AND rm.receipttype = 'ADVANCE_REFUND')\r\n                  )\r\n                ORDER BY rm.receiptdate ASC;", p, null, 120)).ToList();
			foreach (dynamic r in drRows)
			{
				allRows.Add(new ConsolidatedAdvanceRowDto
				{
					trans_type = (string)(r.trans_type ?? "DEPOSIT"),
					trans_date = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)r.trans_date),
					receipt_or_bill_no = (string)(r.receipt_or_bill_no ?? ""),
					patient_name = (string)(r.patient_name ?? ""),
					age_gender = (string)(r.age_gender ?? ""),
					address = (string)(r.address ?? ""),
					mobile_no = (string)(r.mobile_no ?? ""),
					paymode = (string)(r.paymode ?? "CASH"),
					amount = (decimal)(r.amount ?? ((object)0m))
				});
			}
		}
		if (typeFilter == "all" || typeFilter == "used")
		{
			List<object> uRows = (await db.QueryAsync<object>("\r\n                SELECT 'USED' AS trans_type,\r\n                       COALESCE(bcb.collected_date, bcb.entereddate) AS trans_date,\r\n                       COALESCE(NULLIF(TRIM(lrm.requestsnoprint), ''), NULLIF(TRIM(lrm.requestsno::text), ''), lrm.requestguid::text) AS receipt_or_bill_no,\r\n                       COALESCE(NULLIF(TRIM(lrm.name), ''), NULLIF(TRIM(cm.name), ''), '') AS patient_name,\r\n                       TRIM(CONCAT(\r\n                           CASE WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0'\r\n                                THEN CONCAT(TRIM(lrm.ageyears), 'Y',\r\n                                     CASE WHEN NULLIF(TRIM(COALESCE(lrm.agemonths, '')), '') IS NOT NULL AND TRIM(lrm.agemonths) != '0'\r\n                                          THEN CONCAT(' ', TRIM(lrm.agemonths), 'M') ELSE '' END)\r\n                                ELSE '' END,\r\n                           CASE WHEN COALESCE(NULLIF(TRIM(lrm.gender), ''), NULLIF(TRIM(cm.gender), ''), '') != ''\r\n                                THEN CONCAT(\r\n                                    CASE WHEN NULLIF(TRIM(COALESCE(lrm.ageyears, '')), '') IS NOT NULL AND TRIM(lrm.ageyears) != '0' THEN ' / ' ELSE '' END,\r\n                                    COALESCE(NULLIF(TRIM(lrm.gender), ''), NULLIF(TRIM(cm.gender), ''), '')\r\n                                )\r\n                                ELSE '' END\r\n                       )) AS age_gender,\r\n                       COALESCE(\r\n                           NULLIF(TRIM(lrm.address), ''),\r\n                           NULLIF(CONCAT_WS(', ',\r\n                               NULLIF(TRIM(cm.street), ''),\r\n                               NULLIF(TRIM(cm.area), ''),\r\n                               NULLIF(TRIM(cm.city), ''),\r\n                               NULLIF(TRIM(cm.state), ''),\r\n                               NULLIF(TRIM(cm.zipcode), '')\r\n                           ), ''),\r\n                           ''\r\n                       ) AS address,\r\n                       COALESCE(NULLIF(TRIM(lrm.mobileno), ''), NULLIF(TRIM(cm.mobile), ''), '') AS mobile_no,\r\n                       'ADVANCE' AS paymode,\r\n                       COALESCE(bcb.collectedamount, 0)::numeric AS amount\r\n                FROM balancecollectionby bcb\r\n                JOIN lab_request_master lrm\r\n                  ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code\r\n                LEFT JOIN customerdb.customer_master cm ON cm.custid = lrm.custid\r\n                WHERE bcb.tenant_code = @tenant_code\r\n                  AND COALESCE(bcb.deleted, false) = false\r\n                  AND COALESCE(bcb.collectedamount, 0) > 0.004\r\n                  AND UPPER(COALESCE(bcb.collection_type, '')) IN ('ADVANCE', 'ADVANCE ADJUSTED')\r\n                  AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromUtc\r\n                  AND COALESCE(bcb.collected_date, bcb.entereddate) < @toUtc\r\n                  AND COALESCE(lrm.isdeleted, false) = false\r\n                  AND COALESCE(lrm.deleted, false) = false\r\n                  AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS', 'IP'))\r\n                ORDER BY COALESCE(bcb.collected_date, bcb.entereddate) ASC;", p, null, 120)).ToList();
			foreach (dynamic r2 in uRows)
			{
				allRows.Add(new ConsolidatedAdvanceRowDto
				{
					trans_type = "USED",
					trans_date = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)r2.trans_date),
					receipt_or_bill_no = (string)(r2.receipt_or_bill_no ?? ""),
					patient_name = (string)(r2.patient_name ?? ""),
					age_gender = (string)(r2.age_gender ?? ""),
					address = (string)(r2.address ?? ""),
					mobile_no = (string)(r2.mobile_no ?? ""),
					paymode = (string)(r2.paymode ?? "ADVANCE"),
					amount = (decimal)(r2.amount ?? ((object)0m))
				});
			}
		}
		allRows = (from consolidatedAdvanceRowDto in allRows
			orderby consolidatedAdvanceRowDto.trans_date, consolidatedAdvanceRowDto.trans_type
			select consolidatedAdvanceRowDto).ToList();
		List<ConsolidatedAdvanceDateGroupDto> dateGroups = (from consolidatedAdvanceRowDto in allRows
			group consolidatedAdvanceRowDto by consolidatedAdvanceRowDto.trans_date.Date into g
			orderby g.Key
			select g).Select((IGrouping<DateTime, ConsolidatedAdvanceRowDto> g) =>
		{
			int sl = 1;
			List<ConsolidatedAdvanceRowDto> list = g.Select((ConsolidatedAdvanceRowDto consolidatedAdvanceRowDto) =>
			{
				consolidatedAdvanceRowDto.sl_no = sl++;
				return consolidatedAdvanceRowDto;
			}).ToList();
			return new ConsolidatedAdvanceDateGroupDto
			{
				date = g.Key,
				date_label = g.Key.ToString("dd-MM-yyyy"),
				rows = list,
				deposit_total = list.Where((ConsolidatedAdvanceRowDto x) => x.trans_type == "DEPOSIT").Sum((ConsolidatedAdvanceRowDto x) => x.amount),
				refund_total = list.Where((ConsolidatedAdvanceRowDto x) => x.trans_type == "REFUND").Sum((ConsolidatedAdvanceRowDto x) => x.amount),
				used_total = list.Where((ConsolidatedAdvanceRowDto x) => x.trans_type == "USED").Sum((ConsolidatedAdvanceRowDto x) => x.amount)
			};
		}).ToList();
		Dictionary<string, ConsolidatedAdvancePaymodeDto> pmMap = new Dictionary<string, ConsolidatedAdvancePaymodeDto>(StringComparer.OrdinalIgnoreCase);
		foreach (ConsolidatedAdvanceRowDto r3 in allRows)
		{
			string pmKey = (string.IsNullOrWhiteSpace(r3.paymode) ? "CASH" : r3.paymode.Trim().ToUpperInvariant());
			if (!pmMap.TryGetValue(pmKey, out ConsolidatedAdvancePaymodeDto pm))
			{
				pm = (pmMap[pmKey] = new ConsolidatedAdvancePaymodeDto
				{
					paymode = pmKey
				});
			}
			if (r3.trans_type == "DEPOSIT")
			{
				pm.deposit_amount += r3.amount;
			}
			else if (r3.trans_type == "REFUND")
			{
				pm.refund_amount += r3.amount;
			}
			else if (r3.trans_type == "USED")
			{
				pm.used_amount += r3.amount;
			}
			pm.net_amount = pm.deposit_amount - pm.refund_amount - pm.used_amount;
			pm = null;
		}
		decimal totalDep = allRows.Where((ConsolidatedAdvanceRowDto x) => x.trans_type == "DEPOSIT").Sum((ConsolidatedAdvanceRowDto x) => x.amount);
		decimal totalRef = allRows.Where((ConsolidatedAdvanceRowDto x) => x.trans_type == "REFUND").Sum((ConsolidatedAdvanceRowDto x) => x.amount);
		decimal totalUsed = allRows.Where((ConsolidatedAdvanceRowDto x) => x.trans_type == "USED").Sum((ConsolidatedAdvanceRowDto x) => x.amount);
		return new ConsolidatedAdvanceReportResponse
		{
			fromdate = fromdate,
			todate = todate,
			advancetype = typeFilter,
			date_groups = dateGroups,
			paymode_summary = pmMap.Values.OrderBy((ConsolidatedAdvancePaymodeDto x) => x.paymode).ToList(),
			total_count = allRows.Count,
			total_deposit = totalDep,
			total_refund = totalRef,
			total_used = totalUsed,
			net_advance = totalDep - totalRef - totalUsed
		};
	}

	public async Task<string?> ConsolidatedAdvanceReportPDF(DateTime fromdate, DateTime todate, string tenant_code, string? advancetype = "all")
	{
		ConsolidatedAdvanceReportResponse data = await GetConsolidatedAdvanceDataAsync(fromdate, todate, tenant_code, advancetype);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		var payload = new
		{
			LogoImage = logoImage,
			CompanyName = (string)((dynamic)companyInfo)?.legal_name,
			BranchName = (string)null,
			CompanyAddress = (string)((dynamic)companyInfo)?.address_line1,
			CompanyContactNo = (string)((dynamic)companyInfo)?.contact_number,
			CompanyEmail = (string)((dynamic)companyInfo)?.contact_email,
			tenant_code = tenant_code,
			fromdate = data.fromdate,
			todate = data.todate,
			advancetype = data.advancetype,
			date_groups = data.date_groups,
			paymode_summary = data.paymode_summary,
			total_count = data.total_count,
			total_deposit = data.total_deposit,
			total_refund = data.total_refund,
			total_used = data.total_used,
			net_advance = data.net_advance
		};
		return await PostReportToServerAsync("/api/ConsolidatedAdvanceReport/getconsolidatedadvancereport", payload);
	}

	public async Task<string?> GetSalesReturnBillAsync(string? billNo, string tenantCode, string orientation = "portrait", long? salesreturncode = null)
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn") ?? "";
		if (string.IsNullOrWhiteSpace(inventoryConn))
		{
			throw new Exception("Inventory connection string missing.");
		}
		using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);
		string returnSql = "\r\n                SELECT\r\n                    srm.salesreturncode,\r\n                    srm.salesdetailcode,\r\n                    srm.salescode,\r\n                    srm.itemcode,\r\n                    im.itemname,\r\n                    COALESCE(NULLIF(TRIM(im.hsncode::text), '0'), '') AS hsncode,\r\n                    COALESCE(NULLIF(TRIM(srm.batchno), ''), sd.batchno, '') AS batchno,\r\n                    sd.expirydate,\r\n                    COALESCE(srm.returnqty, 0)::numeric AS returnqty,\r\n                    COALESCE(srm.rate, 0)::numeric AS rate,\r\n                    COALESCE(srm.grossamount, COALESCE(srm.returnqty, 0) * COALESCE(srm.rate, 0))::numeric AS grossamount,\r\n                    COALESCE(sd.discountpercentage, 0)::numeric AS discountpercentage,\r\n                    COALESCE(srm.discountamount, 0)::numeric AS discountamount,\r\n                    COALESCE(NULLIF(im.gstpercentage, 0), NULLIF(sd.taxpercentage, 0), 0)::numeric AS taxpercentage,\r\n                    COALESCE(srm.amount, 0)::numeric AS amount,\r\n                    COALESCE(NULLIF(srm.refundamount, 0), srm.amount, 0)::numeric AS refundamount,\r\n                    srm.remarks,\r\n                    srm.createddate,\r\n                    COALESCE(NULLIF(TRIM(srm.paymentmode), ''), 'CASH') AS paymentmode,\r\n                    srm.referenceno,\r\n                    COALESCE(NULLIF(TRIM(sm.billno), ''), NULLIF(TRIM(sm.invoiceno), ''), sm.salescode::text) AS billno,\r\n                    COALESCE(sm.billdate, sm.invoicedate, sm.createddate) AS billdate,\r\n                    sm.patientid,\r\n                    sm.patientname,\r\n                    sm.address AS patientaddress,\r\n                    sm.consultant,\r\n                    sm.branchcode,\r\n                    COALESCE(NULLIF(TRIM(srm.warehousecode::text), ''), NULLIF(TRIM(sm.warehousecode::text), ''), '') AS warehousecode,\r\n                    sm.warehousefield\r\n                FROM public.sales_return_master srm\r\n                LEFT JOIN public.sales_master sm\r\n                       ON sm.salescode = srm.salescode\r\n                      AND (sm.tenantcode::text = srm.tenantcode::text OR TRIM(LEADING '0' FROM sm.tenantcode::text) = TRIM(LEADING '0' FROM srm.tenantcode::text))\r\n                LEFT JOIN public.sales_detail sd\r\n                       ON sd.salesdetailcode = srm.salesdetailcode\r\n                      AND (sd.tenantcode::text = srm.tenantcode::text OR TRIM(LEADING '0' FROM sd.tenantcode::text) = TRIM(LEADING '0' FROM srm.tenantcode::text))\r\n                LEFT JOIN public.item_master im\r\n                       ON im.itemcode = srm.itemcode\r\n                      AND (im.tenantcode::text = srm.tenantcode::text OR im.tenantcode IS NULL)\r\n                WHERE COALESCE(srm.deleted, false) = false\r\n                  AND (srm.tenantcode::text = @tenantCode::text OR TRIM(LEADING '0' FROM srm.tenantcode::text) = TRIM(LEADING '0' FROM @tenantCode::text))\r\n                  AND (\r\n                      (@salesreturncode IS NOT NULL AND srm.salesreturncode = @salesreturncode)\r\n                      OR (\r\n                          @salesreturncode IS NULL\r\n                          AND @billNo::text IS NOT NULL\r\n                          AND (sm.billno = @billNo::text OR sm.invoiceno = @billNo::text OR sm.salescode::text = @billNo::text)\r\n                      )\r\n                  )\r\n                ORDER BY srm.salesreturncode ASC;";
		List<object> rows = (await dbInv.QueryAsync<object>(returnSql, new
		{
			tenantCode = tenantCode,
			billNo = billNo?.Trim(),
			salesreturncode = salesreturncode
		})).ToList();
		if (rows.Count == 0)
		{
			return null;
		}
		dynamic first = rows[0];
		string consultantRaw = (string)first.consultant;
		string doctorName = consultantRaw;
		if (!string.IsNullOrWhiteSpace(consultantRaw) && int.TryParse(consultantRaw.Trim(), out var docId) && docId > 0)
		{
			using IDbConnection mainDb = new NpgsqlConnection(_conn);
			string resolvedDoc = await mainDb.QueryFirstOrDefaultAsync<string>("SELECT name FROM doctor_master WHERE dcode = @docId AND (tenant_code = @tenantCode OR tenant_code IS NULL) AND COALESCE(deleted, false) = false LIMIT 1", new { docId, tenantCode });
			if (!string.IsNullOrWhiteSpace(resolvedDoc))
			{
				doctorName = resolvedDoc;
			}
		}
		string whCodeStr = (string)first.warehousecode;
		string whName = null;
		string gstNo = null;
		string dlNo = null;
		if (long.TryParse(whCodeStr, out var whCode) && whCode > 0)
		{
			dynamic wh = await dbInv.QueryFirstOrDefaultAsync<object>("SELECT warehousename, gstno, pharmacyregistrationno FROM public.warehouse_master WHERE warehousecode = @whCode AND COALESCE(isdeleted, false) = false LIMIT 1", new { whCode });
			if (wh != null)
			{
				whName = (string)wh.warehousename;
				gstNo = (string)wh.gstno;
				dlNo = (string)wh.pharmacyregistrationno;
			}
		}
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenantCode);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		var items = rows.Select((dynamic r) => new
		{
			salesreturncode = (long)r.salesreturncode,
			salesdetailcode = (long)r.salesdetailcode,
			salescode = (long)r.salescode,
			itemcode = (long)r.itemcode,
			itemname = (string)r.itemname,
			hsncode = (string)r.hsncode,
			batchno = (string)r.batchno,
			expirydate = (DateTime?)r.expirydate,
			returnqty = (decimal)(r.returnqty ?? ((object)0m)),
			rate = (decimal)(r.rate ?? ((object)0m)),
			grossamount = (decimal)(r.grossamount ?? ((object)0m)),
			discountpercentage = (decimal)(r.discountpercentage ?? ((object)0m)),
			discountamount = (decimal)(r.discountamount ?? ((object)0m)),
			taxpercentage = (decimal)(r.taxpercentage ?? ((object)0m)),
			taxamount = 0m,
			amount = (decimal)(r.amount ?? ((object)0m)),
			refundamount = (decimal)(r.refundamount ?? ((object)0m)),
			remarks = (string)r.remarks,
			createddate = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)r.createddate)
		}).ToList();
		var payload = new
		{
			ReturnNo = $"SR-{(object?)first.salesreturncode}",
			ReturnDate = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)first.createddate),
			BillNo = (((string)first.billno) ?? ""),
			BillDate = ((first.billdate != null) ? AppTimeZoneHelper.ToLocalTimeSafe((DateTime)first.billdate) : DateTime.Now),
			PatientId = (string)first.patientid,
			PatientName = (string)first.patientname,
			PatientAddress = (string)first.patientaddress,
			DoctorName = doctorName,
			PaymentMode = (string)first.paymentmode,
			ReferenceNo = (string)first.referenceno,
			Orientation = (orientation ?? "portrait"),
			isletterhead = true,
			tenant_code = tenantCode,
			logo = logoImage,
			CompanyName = (string)((dynamic)companyInfo)?.legal_name,
			BranchName = whName,
			branchcode = (string)first.branchcode,
			warehousecode = whCodeStr,
			warehousefield = (string)first.warehousefield,
			Address = (string)((dynamic)companyInfo)?.address_line1,
			MobileNo = (string)((dynamic)companyInfo)?.contact_number,
			Email = (string)((dynamic)companyInfo)?.contact_email,
			GSTNo = gstNo,
			DrugLicenseNo = dlNo,
			Items = items
		};
		return await PostReportToServerAsync("/api/SalesReturnBill/getsalesreturnbill", payload);
	}

	public async Task<ConsolidatedDepartmentReportResponse> GetConsolidatedDepartmentDataAsync(DateTime fromdate, DateTime todate, string tenant_code, decimal? dptcode = null, decimal? gcode = null)
	{
		if (dptcode.HasValue && dptcode.Value <= 0m)
		{
			dptcode = null;
		}
		if (gcode.HasValue && gcode.Value <= 0m)
		{
			gcode = null;
		}
		DateTime fromUtc = AppTimeZoneHelper.ToUtcFromLocal(fromdate.Date);
		DateTime toUtc = AppTimeZoneHelper.ToUtcFromLocal(todate.Date.AddDays(1.0));
		using IDbConnection db = new NpgsqlConnection(_conn);
		DynamicParameters p = new DynamicParameters();
		p.Add("tenant_code", tenant_code, DbType.String);
		p.Add("fromUtc", fromUtc, DbType.DateTime);
		p.Add("toUtc", toUtc, DbType.DateTime);
		p.Add("dptcode", dptcode, DbType.Decimal);
		p.Add("gcode", gcode, DbType.Decimal);
		List<object> billRows = (await db.QueryAsync<object>("\r\n                WITH filtered_bills AS MATERIALIZED (\r\n                    SELECT lrm.requestguid,\r\n                           lrm.requestguid::text AS requestguid_text,\r\n                           lrm.requestsnoprint,\r\n                           lrm.requestsno,\r\n                           lrm.requestdatetime,\r\n                           lrm.discountamount,\r\n                           lrm.specialdiscount,\r\n                           lrm.ourdiscount,\r\n                           lrm.totalamount,\r\n                           lrm.paidamount,\r\n                           lrm.tenant_code\r\n                    FROM lab_request_master lrm\r\n                    WHERE lrm.tenant_code = @tenant_code\r\n                      AND COALESCE(lrm.isdeleted, false) = false\r\n                      AND COALESCE(lrm.deleted, false) = false\r\n                      AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))\r\n                      AND lrm.requestdatetime >= @fromUtc\r\n                      AND lrm.requestdatetime < @toUtc\r\n                      AND (\r\n                          (@dptcode IS NULL AND @gcode IS NULL)\r\n                          OR EXISTS (\r\n                              SELECT 1\r\n                              FROM lab_request_details lrd2\r\n                              LEFT JOIN test_master tm2 ON tm2.tcode = lrd2.tcode AND tm2.tenant_code = lrm.tenant_code AND COALESCE(tm2.deleted, false) = false\r\n                              LEFT JOIN group_master gm2 ON gm2.gcode = tm2.gcode AND gm2.tenant_code = lrm.tenant_code AND COALESCE(gm2.deleted, false) = false\r\n                              WHERE lrd2.requestguid = lrm.requestguid\r\n                                AND lrd2.tenant_code = lrm.tenant_code\r\n                                AND COALESCE(lrd2.isdeleted, false) = false\r\n                                AND (@dptcode IS NULL OR COALESCE(gm2.dptcode, gm2.departmentcode, 0) = @dptcode)\r\n                                AND (@gcode IS NULL OR COALESCE(gm2.gcode, 0) = @gcode)\r\n                          )\r\n                      )\r\n                ),\r\n                future_payments AS (\r\n                    SELECT bcb.request_guid,\r\n                           COALESCE(SUM(bcb.collectedamount), 0)::numeric AS future_paid\r\n                    FROM balancecollectionby bcb\r\n                    WHERE bcb.tenant_code = @tenant_code\r\n                      AND COALESCE(bcb.deleted, false) = false\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) >= @toUtc\r\n                      AND bcb.request_guid IN (SELECT requestguid_text FROM filtered_bills)\r\n                    GROUP BY bcb.request_guid\r\n                ),\r\n                bill_lines AS (\r\n                    SELECT lrm.requestguid_text AS requestguid,\r\n                           COALESCE(NULLIF(TRIM(lrm.requestsnoprint), ''), NULLIF(TRIM(lrm.requestsno::text), ''), lrm.requestguid_text) AS bill_no,\r\n                           lrm.requestdatetime AS bill_date,\r\n                           (COALESCE(lrm.discountamount,0) + COALESCE(lrm.specialdiscount,0) + COALESCE(lrm.ourdiscount,0))::numeric AS bill_discount,\r\n                           COALESCE(lrm.totalamount,0)::numeric AS bill_total,\r\n                           GREATEST(0, LEAST(COALESCE(lrm.paidamount,0), COALESCE(lrm.totalamount,0)) - COALESCE(fp.future_paid,0))::numeric AS bill_paid,\r\n                           COALESCE(dm.dptcode, 0)::numeric AS dptcode,\r\n                           COALESCE(NULLIF(TRIM(dm.name), ''), 'OTHER SERVICES') AS department_name,\r\n                           COALESCE(gm.gcode, 0)::numeric AS gcode,\r\n                           COALESCE(NULLIF(TRIM(gm.name), ''), NULLIF(UPPER(lrd.chargetype), ''), 'GENERAL') AS group_name,\r\n                           g.line_gross,\r\n                           CASE WHEN SUM(g.line_gross) OVER w > 0 THEN g.line_gross / SUM(g.line_gross) OVER w\r\n                                ELSE 1.0 / COUNT(*) OVER w END AS share\r\n                    FROM filtered_bills lrm\r\n                    JOIN lab_request_details lrd\r\n                      ON lrd.requestguid = lrm.requestguid AND lrd.tenant_code = lrm.tenant_code\r\n                     AND COALESCE(lrd.isdeleted, false) = false\r\n                    CROSS JOIN LATERAL (\r\n                        SELECT GREATEST(COALESCE(lrd.testamount,0),\r\n                                        COALESCE(lrd.newamount,0) + COALESCE(lrd.discount,0),\r\n                                        COALESCE(lrd.testrate,0) * COALESCE(lrd.qty,1))::numeric AS line_gross\r\n                    ) g\r\n                    LEFT JOIN future_payments fp ON fp.request_guid = lrm.requestguid_text\r\n                    LEFT JOIN test_master tm ON tm.tcode = lrd.tcode AND tm.tenant_code = lrm.tenant_code AND COALESCE(tm.deleted, false) = false\r\n                    LEFT JOIN group_master gm ON gm.gcode = tm.gcode AND gm.tenant_code = lrm.tenant_code AND COALESCE(gm.deleted, false) = false\r\n                    LEFT JOIN department_master dm ON dm.dptcode = COALESCE(gm.dptcode, gm.departmentcode) AND dm.tenant_code = lrm.tenant_code AND COALESCE(dm.deleted, false) = false\r\n                    WINDOW w AS (PARTITION BY lrm.requestguid)\r\n                )\r\n                SELECT bl.requestguid,\r\n                       bl.bill_no,\r\n                       bl.bill_date,\r\n                       bl.dptcode,\r\n                       bl.department_name,\r\n                       bl.gcode,\r\n                       bl.group_name,\r\n                       ROUND(SUM(bl.line_gross), 2) AS gross_amount,\r\n                       ROUND(MAX(bl.bill_discount) * SUM(bl.share), 2) AS discount_amount,\r\n                       ROUND(MAX(bl.bill_total) * SUM(bl.share), 2) AS net_amount,\r\n                       ROUND(MAX(bl.bill_paid) * SUM(bl.share), 2) AS collected_amount,\r\n                       ROUND(GREATEST(0, MAX(bl.bill_total) - MAX(bl.bill_paid)) * SUM(bl.share), 2) AS balance_amount\r\n                FROM bill_lines bl\r\n                WHERE (@dptcode IS NULL OR bl.dptcode = @dptcode)\r\n                  AND (@gcode IS NULL OR bl.gcode = @gcode)\r\n                GROUP BY bl.requestguid, bl.bill_no, bl.bill_date, bl.dptcode, bl.department_name, bl.gcode, bl.group_name\r\n                ORDER BY bl.department_name, bl.group_name, bl.bill_date, bl.bill_no;", p, null, 120)).ToList();
		List<object> pmRows = (await db.QueryAsync<object>("\r\n                WITH coll_base AS (\r\n                    SELECT bcb.request_guid,\r\n                           COALESCE(bcb.collected_date, bcb.entereddate) AS coll_date,\r\n                           CASE WHEN lrm.requestdatetime < @fromUtc THEN 'OLD_DUE' ELSE 'BILL' END AS source,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm.name),''), NULLIF(TRIM(bcb.collection_type),''), 'CASH')) AS raw_paymode,\r\n                           bcb.collectedamount::numeric AS collectedamount,\r\n                           COALESCE(lrm.pmc1_amount, 0)::numeric AS pmc1_amt,\r\n                           COALESCE(lrm.pmc2_amount, 0)::numeric AS pmc2_amt,\r\n                           COALESCE(lrm.pmc3_amount, 0)::numeric AS pmc3_amt,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm1.name),''), 'CASH')) AS pmc1_name,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm2.name),''), 'CARD')) AS pmc2_name,\r\n                           UPPER(COALESCE(NULLIF(TRIM(pm3.name),''), 'UPI'))  AS pmc3_name\r\n                    FROM balancecollectionby bcb\r\n                    JOIN lab_request_master lrm ON lrm.requestguid::text = bcb.request_guid AND lrm.tenant_code = bcb.tenant_code\r\n                    LEFT JOIN paymode_master pm ON pm.pmcode = bcb.pmcode AND pm.tenant_code = bcb.tenant_code AND COALESCE(pm.deleted,false)=false\r\n                    LEFT JOIN paymode_master pm1 ON pm1.pmcode = lrm.pmc1 AND (pm1.tenant_code = lrm.tenant_code OR pm1.tenant_code IS NULL OR pm1.tenant_code IN ('0','')) AND COALESCE(pm1.deleted,false)=false\r\n                    LEFT JOIN paymode_master pm2 ON pm2.pmcode = lrm.pmc2 AND (pm2.tenant_code = lrm.tenant_code OR pm2.tenant_code IS NULL OR pm2.tenant_code IN ('0','')) AND COALESCE(pm2.deleted,false)=false\r\n                    LEFT JOIN paymode_master pm3 ON pm3.pmcode = lrm.pmc3 AND (pm3.tenant_code = lrm.tenant_code OR pm3.tenant_code IS NULL OR pm3.tenant_code IN ('0','')) AND COALESCE(pm3.deleted,false)=false\r\n                    WHERE bcb.tenant_code = @tenant_code\r\n                      AND COALESCE(bcb.deleted, false) = false\r\n                      AND COALESCE(bcb.collectedamount, 0) > 0.004\r\n                      AND UPPER(COALESCE(bcb.collection_type, '')) NOT IN ('ADVANCE', 'ADVANCE ADJUSTED')\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) >= @fromUtc\r\n                      AND COALESCE(bcb.collected_date, bcb.entereddate) < @toUtc\r\n                      AND COALESCE(lrm.isdeleted, false) = false\r\n                      AND COALESCE(lrm.deleted, false) = false\r\n                      AND (lrm.bill_category IS NULL OR lrm.bill_category IN ('HMS','IP'))\r\n                      AND (\r\n                          (@dptcode IS NULL AND @gcode IS NULL)\r\n                          OR EXISTS (\r\n                              SELECT 1\r\n                              FROM lab_request_details lrd2\r\n                              LEFT JOIN test_master tm2 ON tm2.tcode = lrd2.tcode AND tm2.tenant_code = lrm.tenant_code AND COALESCE(tm2.deleted, false) = false\r\n                              LEFT JOIN group_master gm2 ON gm2.gcode = tm2.gcode AND gm2.tenant_code = lrm.tenant_code AND COALESCE(gm2.deleted, false) = false\r\n                              WHERE lrd2.requestguid = lrm.requestguid\r\n                                AND lrd2.tenant_code = lrm.tenant_code\r\n                                AND COALESCE(lrd2.isdeleted, false) = false\r\n                                AND (@dptcode IS NULL OR COALESCE(gm2.dptcode, gm2.departmentcode, 0) = @dptcode)\r\n                                AND (@gcode IS NULL OR COALESCE(gm2.gcode, 0) = @gcode)\r\n                          )\r\n                      )\r\n                ),\r\n                coll AS (\r\n                    SELECT cb.request_guid,\r\n                           cb.coll_date,\r\n                           cb.source,\r\n                           split.paymode,\r\n                           SUM(split.amt)::numeric AS amount\r\n                    FROM coll_base cb\r\n                    CROSS JOIN LATERAL (\r\n                        SELECT cb.pmc1_name AS paymode, cb.collectedamount * (cb.pmc1_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt\r\n                        WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc1_amt > 0.004\r\n                        UNION ALL\r\n                        SELECT cb.pmc2_name AS paymode, cb.collectedamount * (cb.pmc2_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt\r\n                        WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc2_amt > 0.004\r\n                        UNION ALL\r\n                        SELECT cb.pmc3_name AS paymode, cb.collectedamount * (cb.pmc3_amt / (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt)) AS amt\r\n                        WHERE (cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004 AND cb.pmc3_amt > 0.004\r\n                        UNION ALL\r\n                        SELECT cb.raw_paymode AS paymode, cb.collectedamount AS amt\r\n                        WHERE NOT ((cb.raw_paymode = 'MIXED' OR ((cb.pmc1_amt > 0.004)::int + (cb.pmc2_amt > 0.004)::int + (cb.pmc3_amt > 0.004)::int) > 1)\r\n                          AND (cb.pmc1_amt + cb.pmc2_amt + cb.pmc3_amt) > 0.004)\r\n                    ) split\r\n                    GROUP BY cb.request_guid, cb.coll_date, cb.source, split.paymode\r\n                ),\r\n                bill_grp_share AS (\r\n                    SELECT lrm.requestguid::text AS requestguid,\r\n                           COALESCE(dm.dptcode, 0)::numeric AS dptcode,\r\n                           COALESCE(NULLIF(TRIM(dm.name), ''), 'OTHER SERVICES') AS department_name,\r\n                           COALESCE(gm.gcode, 0)::numeric AS gcode,\r\n                           COALESCE(NULLIF(TRIM(gm.name), ''), NULLIF(UPPER(lrd.chargetype), ''), 'GENERAL') AS group_name,\r\n                           (CASE WHEN SUM(g.line_gross) OVER w > 0 THEN g.line_gross / SUM(g.line_gross) OVER w\r\n                                 ELSE 1.0 / COUNT(*) OVER w END)::numeric AS share\r\n                    FROM lab_request_master lrm\r\n                    JOIN lab_request_details lrd ON lrd.requestguid = lrm.requestguid AND lrd.tenant_code = lrm.tenant_code AND COALESCE(lrd.isdeleted, false) = false\r\n                    CROSS JOIN LATERAL (\r\n                        SELECT GREATEST(COALESCE(lrd.testamount,0),\r\n                                        COALESCE(lrd.newamount,0) + COALESCE(lrd.discount,0),\r\n                                        COALESCE(lrd.testrate,0) * COALESCE(lrd.qty,1))::numeric AS line_gross\r\n                    ) g\r\n                    LEFT JOIN test_master tm ON tm.tcode = lrd.tcode AND tm.tenant_code = lrm.tenant_code AND COALESCE(tm.deleted, false) = false\r\n                    LEFT JOIN group_master gm ON gm.gcode = tm.gcode AND gm.tenant_code = lrm.tenant_code AND COALESCE(gm.deleted, false) = false\r\n                    LEFT JOIN department_master dm ON dm.dptcode = COALESCE(gm.dptcode, gm.departmentcode) AND dm.tenant_code = lrm.tenant_code AND COALESCE(dm.deleted, false) = false\r\n                    WHERE lrm.tenant_code = @tenant_code\r\n                      AND lrm.requestguid::text IN (SELECT request_guid FROM coll)\r\n                    WINDOW w AS (PARTITION BY lrm.requestguid)\r\n                ),\r\n                grp_share_agg AS (\r\n                    SELECT requestguid, dptcode, department_name, gcode, group_name, SUM(share) AS share\r\n                    FROM bill_grp_share\r\n                    WHERE (@dptcode IS NULL OR dptcode = @dptcode)\r\n                      AND (@gcode IS NULL OR gcode = @gcode)\r\n                    GROUP BY requestguid, dptcode, department_name, gcode, group_name\r\n                )\r\n                SELECT gs.dptcode, gs.department_name, gs.gcode, gs.group_name,\r\n                       c.coll_date, c.source, c.paymode,\r\n                       ROUND(SUM(c.amount * gs.share), 2) AS amount\r\n                FROM coll c\r\n                JOIN grp_share_agg gs ON gs.requestguid = c.request_guid\r\n                GROUP BY gs.dptcode, gs.department_name, gs.gcode, gs.group_name, c.coll_date, c.source, c.paymode;", p, null, 120)).ToList();
		Dictionary<(decimal dpt, decimal grp), ConsolidatedDepartmentSectionDto> sectionMap = new Dictionary<(decimal, decimal), ConsolidatedDepartmentSectionDto>();
		Dictionary<(decimal dpt, decimal grp, DateTime dt), ConsolidatedDepartmentDateRowDto> dateRowMap = new Dictionary<(decimal, decimal, DateTime), ConsolidatedDepartmentDateRowDto>();
		HashSet<string> allPaymodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (dynamic r in billRows)
		{
			ConsolidatedDepartmentSectionDto sec = GetOrCreateSec((decimal)r.dptcode, (string)r.department_name, (decimal)r.gcode, (string)r.group_name);
			DateTime localDt = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)r.bill_date);
			ConsolidatedDepartmentDateRowDto dRow = GetOrCreateDateRow(sec, localDt);
			string bNo = (string)(r.bill_no ?? "");
			if (string.IsNullOrWhiteSpace(dRow.bill_no_from))
			{
				dRow.bill_no_from = bNo;
			}
			if (!string.IsNullOrWhiteSpace(bNo))
			{
				dRow.bill_no_to = bNo;
			}
			dRow.bill_count++;
			dRow.gross_amount += (decimal)(r.gross_amount ?? ((object)0m));
			dRow.discount_amount += (decimal)(r.discount_amount ?? ((object)0m));
			dRow.net_amount += (decimal)(r.net_amount ?? ((object)0m));
			dRow.collected_amount += (decimal)(r.collected_amount ?? ((object)0m));
			dRow.balance_amount += (decimal)(r.balance_amount ?? ((object)0m));
		}
		foreach (dynamic pm in pmRows)
		{
			ConsolidatedDepartmentSectionDto sec2 = GetOrCreateSec((decimal)pm.dptcode, (string)pm.department_name, (decimal)pm.gcode, (string)pm.group_name);
			DateTime localDt2 = AppTimeZoneHelper.ToLocalTimeSafe((DateTime)pm.coll_date);
			ConsolidatedDepartmentDateRowDto dRow2 = GetOrCreateDateRow(sec2, localDt2);
			string source = (string)(pm.source ?? "BILL");
			string pmName = (string)(pm.paymode ?? "CASH");
			decimal amt = (decimal)(pm.amount ?? ((object)0m));
			allPaymodes.Add(pmName);
			dRow2.paymode_amounts[pmName] = (dRow2.paymode_amounts.TryGetValue(pmName, out var cur) ? cur : 0m) + amt;
			if (source == "OLD_DUE")
			{
				dRow2.old_due_collected += amt;
			}
		}
		List<ConsolidatedDepartmentSectionDto> sections = (from s in sectionMap.Values
			orderby s.department_name, s.group_name
			select s).ToList();
		List<string> paymodeColumns = allPaymodes.OrderBy((string x) => x).ToList();
		Dictionary<string, decimal> grandPaymodes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
		foreach (ConsolidatedDepartmentSectionDto sec3 in sections)
		{
			sec3.rows = sec3.rows.OrderBy((ConsolidatedDepartmentDateRowDto consolidatedDepartmentDateRowDto) => consolidatedDepartmentDateRowDto.date).ToList();
			foreach (ConsolidatedDepartmentDateRowDto r2 in sec3.rows)
			{
				r2.total_collection = r2.collected_amount + r2.old_due_collected;
				sec3.total_bill_count += r2.bill_count;
				sec3.total_gross += r2.gross_amount;
				sec3.total_discount += r2.discount_amount;
				sec3.total_net += r2.net_amount;
				sec3.total_collected += r2.collected_amount;
				sec3.total_old_due += r2.old_due_collected;
				sec3.total_balance += r2.balance_amount;
				sec3.total_collection += r2.total_collection;
				foreach (KeyValuePair<string, decimal> kv in r2.paymode_amounts)
				{
					sec3.paymode_totals[kv.Key] = (sec3.paymode_totals.TryGetValue(kv.Key, out var cur2) ? cur2 : 0m) + kv.Value;
					grandPaymodes[kv.Key] = (grandPaymodes.TryGetValue(kv.Key, out var gCur) ? gCur : 0m) + kv.Value;
				}
			}
		}
		string deptFilterName = null;
		if (dptcode.HasValue)
		{
			deptFilterName = await db.QueryFirstOrDefaultAsync<string>("SELECT name FROM department_master WHERE dptcode = @dptcode AND tenant_code = @tenant_code AND COALESCE(deleted, false) = false LIMIT 1", new { dptcode, tenant_code });
		}
		string grpFilterName = null;
		if (gcode.HasValue)
		{
			grpFilterName = await db.QueryFirstOrDefaultAsync<string>("SELECT name FROM group_master WHERE gcode = @gcode AND tenant_code = @tenant_code AND COALESCE(deleted, false) = false LIMIT 1", new { gcode, tenant_code });
		}
		return new ConsolidatedDepartmentReportResponse
		{
			fromdate = fromdate,
			todate = todate,
			department_filter_name = deptFilterName,
			group_filter_name = grpFilterName,
			paymode_columns = paymodeColumns,
			sections = sections,
			grand_bill_count = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_bill_count),
			grand_gross = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_gross),
			grand_discount = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_discount),
			grand_net = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_net),
			grand_collected = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_collected),
			grand_old_due = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_old_due),
			grand_balance = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_balance),
			grand_total_collection = sections.Sum((ConsolidatedDepartmentSectionDto s) => s.total_collection),
			grand_paymode_totals = grandPaymodes
		};
		ConsolidatedDepartmentDateRowDto GetOrCreateDateRow(ConsolidatedDepartmentSectionDto consolidatedDepartmentSectionDto, DateTime localDate)
		{
			DateTime date = localDate.Date;
			(decimal, decimal, DateTime) key = (consolidatedDepartmentSectionDto.dptcode, consolidatedDepartmentSectionDto.gcode, date);
			if (!dateRowMap.TryGetValue(key, out ConsolidatedDepartmentDateRowDto value))
			{
				value = new ConsolidatedDepartmentDateRowDto
				{
					date = date,
					date_label = date.ToString("dd-MM-yyyy")
				};
				dateRowMap[key] = value;
				consolidatedDepartmentSectionDto.rows.Add(value);
			}
			return value;
		}
		ConsolidatedDepartmentSectionDto GetOrCreateSec(decimal dpt, string dptName, decimal grp, string grpName)
		{
			(decimal, decimal) key = (dpt, grp);
			if (!sectionMap.TryGetValue(key, out ConsolidatedDepartmentSectionDto value))
			{
				value = new ConsolidatedDepartmentSectionDto
				{
					dptcode = dpt,
					department_name = dptName,
					gcode = grp,
					group_name = grpName
				};
				sectionMap[key] = value;
			}
			return value;
		}
	}

	public async Task<string?> ConsolidatedDepartmentReportPDF(DateTime fromdate, DateTime todate, string tenant_code, decimal? dptcode = null, decimal? gcode = null)
	{
		ConsolidatedDepartmentReportResponse data = await GetConsolidatedDepartmentDataAsync(fromdate, todate, tenant_code, dptcode, gcode);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		string fullAddress = (string)((dynamic)companyInfo)?.address_line1;
		using (IDbConnection dbAddr = new NpgsqlConnection(_conn))
		{
			dynamic addrRow = await dbAddr.QueryFirstOrDefaultAsync<object>("\r\n                    SELECT address_line1, address_line2, city, state, pincode\r\n                    FROM mastertenant.tenants\r\n                    WHERE tenant_code = @tenant_code\r\n                    LIMIT 1;", new { tenant_code });
			if (addrRow != null)
			{
				IEnumerable<string> line1Parts = from s in new string[2]
					{
						(string)addrRow.address_line1,
						(string)addrRow.address_line2
					}
					where !string.IsNullOrWhiteSpace(s)
					select s.Trim().TrimEnd(',');
				IEnumerable<string> line2Parts = from s in new string[3]
					{
						(string)addrRow.city,
						(string)addrRow.state,
						(string)addrRow.pincode
					}
					where !string.IsNullOrWhiteSpace(s)
					select s.Trim().TrimEnd(',');
				List<string> lines = new List<string>();
				string l1 = string.Join(", ", line1Parts);
				string l2 = string.Join(", ", line2Parts);
				if (!string.IsNullOrWhiteSpace(l1))
				{
					lines.Add(l1);
				}
				if (!string.IsNullOrWhiteSpace(l2))
				{
					lines.Add(l2);
				}
				if (lines.Count > 0)
				{
					fullAddress = string.Join("\n", lines);
				}
			}
		}
		var payload = new
		{
			LogoImage = logoImage,
			CompanyName = (string)((dynamic)companyInfo)?.legal_name,
			BranchName = (string)null,
			CompanyAddress = fullAddress,
			CompanyContactNo = (string)((dynamic)companyInfo)?.contact_number,
			CompanyEmail = (string)((dynamic)companyInfo)?.contact_email,
			tenant_code = tenant_code,
			fromdate = data.fromdate,
			todate = data.todate,
			department_filter_name = data.department_filter_name,
			group_filter_name = data.group_filter_name,
			paymode_columns = data.paymode_columns,
			sections = data.sections,
			grand_bill_count = data.grand_bill_count,
			grand_gross = data.grand_gross,
			grand_discount = data.grand_discount,
			grand_net = data.grand_net,
			grand_collected = data.grand_collected,
			grand_old_due = data.grand_old_due,
			grand_balance = data.grand_balance,
			grand_total_collection = data.grand_total_collection,
			grand_paymode_totals = data.grand_paymode_totals
		};
		return await PostReportToServerAsync("/api/ConsolidatedDepartmentReport/getconsolidateddepartmentreport", payload);
	}

	public async Task<ConsolidatedAdvanceSummaryReportResponse> GetConsolidatedAdvanceSummaryDataAsync(DateTime fromdate, DateTime todate, string tenant_code)
	{
		ConsolidatedAdvanceReportResponse detail = await GetConsolidatedAdvanceDataAsync(fromdate, todate, tenant_code);
		HashSet<string> depCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> refCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, decimal> totalDepPm = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, decimal> totalRefPm = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
		List<ConsolidatedAdvanceSummaryDateRowDto> summaryRows = new List<ConsolidatedAdvanceSummaryDateRowDto>();
		foreach (ConsolidatedAdvanceDateGroupDto grp in detail.date_groups.OrderBy((ConsolidatedAdvanceDateGroupDto g) => g.date))
		{
			ConsolidatedAdvanceSummaryDateRowDto row = new ConsolidatedAdvanceSummaryDateRowDto
			{
				date = grp.date,
				date_label = grp.date_label
			};
			foreach (ConsolidatedAdvanceRowDto r in grp.rows)
			{
				string pm = (string.IsNullOrWhiteSpace(r.paymode) ? "CASH" : r.paymode.Trim().ToUpperInvariant());
				if (r.trans_type == "DEPOSIT")
				{
					row.deposit_count++;
					row.deposit_total += r.amount;
					row.deposit_paymodes[pm] = (row.deposit_paymodes.TryGetValue(pm, out var cur) ? cur : 0m) + r.amount;
					depCols.Add(pm);
					totalDepPm[pm] = (totalDepPm.TryGetValue(pm, out var tCur) ? tCur : 0m) + r.amount;
				}
				else if (r.trans_type == "REFUND")
				{
					row.refund_count++;
					row.refund_total += r.amount;
					row.refund_paymodes[pm] = (row.refund_paymodes.TryGetValue(pm, out var cur2) ? cur2 : 0m) + r.amount;
					refCols.Add(pm);
					totalRefPm[pm] = (totalRefPm.TryGetValue(pm, out var tCur2) ? tCur2 : 0m) + r.amount;
				}
				else if (r.trans_type == "USED")
				{
					row.used_count++;
					row.used_total += r.amount;
				}
			}
			row.net_advance = row.deposit_total - row.refund_total - row.used_total;
			summaryRows.Add(row);
		}
		return new ConsolidatedAdvanceSummaryReportResponse
		{
			fromdate = fromdate,
			todate = todate,
			deposit_paymode_columns = depCols.OrderBy((string x) => x).ToList(),
			refund_paymode_columns = refCols.OrderBy((string x) => x).ToList(),
			rows = summaryRows,
			total_deposit_count = summaryRows.Sum((ConsolidatedAdvanceSummaryDateRowDto x) => x.deposit_count),
			total_deposit = detail.total_deposit,
			total_deposit_paymodes = totalDepPm,
			total_refund_count = summaryRows.Sum((ConsolidatedAdvanceSummaryDateRowDto x) => x.refund_count),
			total_refund = detail.total_refund,
			total_refund_paymodes = totalRefPm,
			total_used_count = summaryRows.Sum((ConsolidatedAdvanceSummaryDateRowDto x) => x.used_count),
			total_used = detail.total_used,
			net_advance = detail.net_advance
		};
	}

	public async Task<string?> ConsolidatedAdvanceSummaryReportPDF(DateTime fromdate, DateTime todate, string tenant_code)
	{
		ConsolidatedAdvanceSummaryReportResponse data = await GetConsolidatedAdvanceSummaryDataAsync(fromdate, todate, tenant_code);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		string fullAddress = (string)((dynamic)companyInfo)?.address_line1;
		using (IDbConnection dbAddr = new NpgsqlConnection(_conn))
		{
			dynamic addrRow = await dbAddr.QueryFirstOrDefaultAsync<object>("\r\n                    SELECT address_line1, address_line2, city, state, pincode\r\n                    FROM mastertenant.tenants\r\n                    WHERE tenant_code = @tenant_code\r\n                    LIMIT 1;", new { tenant_code });
			if (addrRow != null)
			{
				IEnumerable<string> line1Parts = from s in new string[2]
					{
						(string)addrRow.address_line1,
						(string)addrRow.address_line2
					}
					where !string.IsNullOrWhiteSpace(s)
					select s.Trim().TrimEnd(',');
				IEnumerable<string> line2Parts = from s in new string[3]
					{
						(string)addrRow.city,
						(string)addrRow.state,
						(string)addrRow.pincode
					}
					where !string.IsNullOrWhiteSpace(s)
					select s.Trim().TrimEnd(',');
				List<string> lines = new List<string>();
				string l1 = string.Join(", ", line1Parts);
				string l2 = string.Join(", ", line2Parts);
				if (!string.IsNullOrWhiteSpace(l1))
				{
					lines.Add(l1);
				}
				if (!string.IsNullOrWhiteSpace(l2))
				{
					lines.Add(l2);
				}
				if (lines.Count > 0)
				{
					fullAddress = string.Join("\n", lines);
				}
			}
		}
		var payload = new
		{
			LogoImage = logoImage,
			CompanyName = (string)((dynamic)companyInfo)?.legal_name,
			BranchName = (string)null,
			CompanyAddress = fullAddress,
			CompanyContactNo = (string)((dynamic)companyInfo)?.contact_number,
			CompanyEmail = (string)((dynamic)companyInfo)?.contact_email,
			tenant_code = tenant_code,
			fromdate = data.fromdate,
			todate = data.todate,
			deposit_paymode_columns = data.deposit_paymode_columns,
			refund_paymode_columns = data.refund_paymode_columns,
			rows = data.rows,
			total_deposit_count = data.total_deposit_count,
			total_deposit = data.total_deposit,
			total_deposit_paymodes = data.total_deposit_paymodes,
			total_refund_count = data.total_refund_count,
			total_refund = data.total_refund,
			total_refund_paymodes = data.total_refund_paymodes,
			total_used_count = data.total_used_count,
			total_used = data.total_used,
			net_advance = data.net_advance
		};
		return await PostReportToServerAsync("/api/ConsolidatedAdvanceSummaryReport/getconsolidatedadvancesummaryreport", payload);
	}

	public async Task<ConsolidatedSalesReportResponse> GetConsolidatedSalesDataAsync(DateTime fromdate, DateTime todate, string tenant_code, string? warehousecode = null)
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn");
		DateTime fromDt = fromdate.Date;
		DateTime toDtNext = todate.Date.AddDays(1.0);
		string whFilter = ((string.IsNullOrWhiteSpace(warehousecode) || warehousecode.Equals("null", StringComparison.OrdinalIgnoreCase) || warehousecode.Equals("undefined", StringComparison.OrdinalIgnoreCase) || warehousecode.Equals("all", StringComparison.OrdinalIgnoreCase)) ? null : warehousecode.Trim());
		using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);
		string warehouseName = null;
		if (!string.IsNullOrWhiteSpace(whFilter))
		{
			warehouseName = await dbInv.ExecuteScalarAsync<string>("\r\n                    SELECT warehousename\r\n                    FROM public.warehouse_master\r\n                    WHERE tenantcode = @tenant_code\r\n                      AND COALESCE(isdeleted, false) = false\r\n                      AND (warehousecode::text = @whFilter OR warehousename = @whFilter)\r\n                    LIMIT 1;", new { tenant_code, whFilter });
		}
		string sqlBills = "\r\n                SELECT\r\n                    sm.salescode,\r\n                    sm.billdate::date::timestamp AS sale_date,\r\n                    COALESCE(NULLIF(TRIM(sm.billno), ''), NULLIF(TRIM(sm.invoiceno), ''), sm.salescode::text) AS bill_no,\r\n                    COALESCE(sm.grossamount, 0) AS grossamount,\r\n                    COALESCE(sm.discountamount, 0) AS discountamount,\r\n                    COALESCE(sm.taxamount, 0) AS taxamount,\r\n                    COALESCE(sm.netamount, 0) AS netamount,\r\n                    COALESCE(sm.collectedamount, 0) AS collectedamount,\r\n                    COALESCE(sm.paidviarecipt, 0) AS paidviarecipt,\r\n                    sm.paymentstatus,\r\n                    sm.paymentmode,\r\n                    sm.pmc1,\r\n                    COALESCE(sm.pmc1_amount, 0) AS pmc1_amount,\r\n                    sm.pmc2,\r\n                    COALESCE(sm.pmc2_amount, 0) AS pmc2_amount,\r\n                    sm.pmc3,\r\n                    COALESCE(sm.pmc3_amount, 0) AS pmc3_amount\r\n                FROM public.sales_master sm\r\n                WHERE COALESCE(sm.deleted, false) = false\r\n                  AND sm.tenantcode = @tenant_code\r\n                  AND sm.billdate >= @fromDt\r\n                  AND sm.billdate < @toDtNext\r\n                  AND (\r\n                        @whFilter IS NULL\r\n                     OR sm.warehousecode::text = @whFilter\r\n                     OR sm.warehousefield::text = @whFilter\r\n                     OR EXISTS (\r\n                         SELECT 1\r\n                         FROM public.sales_detail sd_w\r\n                         WHERE sd_w.salescode = sm.salescode\r\n                           AND sd_w.tenantcode = sm.tenantcode\r\n                           AND sd_w.warehousecode::text = @whFilter\r\n                     )\r\n                  )\r\n                ORDER BY sm.billdate::date ASC, sm.salescode ASC;";
		string sqlTaxSlabs = "\r\n                SELECT DISTINCT\r\n                    sm.billdate::date::timestamp AS sale_date,\r\n                    ROUND(COALESCE(sd.taxpercentage, 0), 2) AS taxpercentage\r\n                FROM public.sales_detail sd\r\n                JOIN public.sales_master sm\r\n                  ON sm.salescode = sd.salescode\r\n                 AND sm.tenantcode = sd.tenantcode\r\n                WHERE COALESCE(sm.deleted, false) = false\r\n                  AND sm.tenantcode = @tenant_code\r\n                  AND sm.billdate >= @fromDt\r\n                  AND sm.billdate < @toDtNext\r\n                  AND (\r\n                        @whFilter IS NULL\r\n                     OR sm.warehousecode::text = @whFilter\r\n                     OR sm.warehousefield::text = @whFilter\r\n                     OR sd.warehousecode::text = @whFilter\r\n                  )\r\n                ORDER BY sm.billdate::date::timestamp ASC, taxpercentage ASC;";
		List<ConsolidatedSalesBillRawRow> bills = (await dbInv.QueryAsync<ConsolidatedSalesBillRawRow>(sqlBills, new { tenant_code, fromDt, toDtNext, whFilter })).ToList();
		List<ConsolidatedSalesTaxSlabRow> taxSlabs = (await dbInv.QueryAsync<ConsolidatedSalesTaxSlabRow>(sqlTaxSlabs, new { tenant_code, fromDt, toDtNext, whFilter })).ToList();
		Dictionary<DateTime, string> taxByDate = (from t in taxSlabs
			group t by t.sale_date.Date).ToDictionary((IGrouping<DateTime, ConsolidatedSalesTaxSlabRow> g) => g.Key, (IGrouping<DateTime, ConsolidatedSalesTaxSlabRow> g) =>
		{
			List<decimal> list = (from x in (from x in g
					select x.taxpercentage into x
					where x > 0m
					select x).Distinct()
				orderby x
				select x).ToList();
			List<decimal> source = ((list.Count > 0) ? list : (from x in g.Select((ConsolidatedSalesTaxSlabRow x) => x.taxpercentage).Distinct()
				orderby x
				select x).ToList());
			return string.Join(", ", source.Select((decimal x) => ((x % 1m == 0m) ? x.ToString("0") : x.ToString("0.##")) + "%"));
		});
		using IDbConnection dbMain = new NpgsqlConnection(_conn);
		Dictionary<decimal, string> paymodeMap = (await dbMain.QueryAsync<(decimal, string)>("\r\n                SELECT DISTINCT ON (pmcode) pmcode::numeric, UPPER(TRIM(name)) AS name\r\n                FROM paymode_master\r\n                WHERE (tenant_code = @tenant_code OR tenant_code IS NULL OR tenant_code IN ('0', ''))\r\n                  AND COALESCE(deleted, false) = false\r\n                  AND NULLIF(TRIM(name), '') IS NOT NULL\r\n                ORDER BY pmcode, (tenant_code = @tenant_code) DESC NULLS LAST;", new { tenant_code })).ToDictionary(((decimal pmcode, string name) r) => r.pmcode, ((decimal pmcode, string name) r) => r.name);
		SortedSet<string> paymodeSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, decimal> totalPaymodes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
		List<ConsolidatedSalesDateRowDto> rows = new List<ConsolidatedSalesDateRowDto>();
		foreach (IGrouping<DateTime, ConsolidatedSalesBillRawRow> grp in from consolidatedSalesBillRawRow in bills
			group consolidatedSalesBillRawRow by consolidatedSalesBillRawRow.sale_date.Date into g
			orderby g.Key
			select g)
		{
			List<ConsolidatedSalesBillRawRow> ordered = grp.OrderBy((ConsolidatedSalesBillRawRow consolidatedSalesBillRawRow) => consolidatedSalesBillRawRow.salescode).ToList();
			var rowPaymodes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
			decimal grossSum = 0m;
			decimal discSum = 0m;
			decimal taxSum = 0m;
			decimal netSum = 0m;
			decimal collSum = 0m;
			decimal balSum = 0m;
			foreach (ConsolidatedSalesBillRawRow b in ordered)
			{
				grossSum += b.grossamount;
				discSum += b.discountamount;
				taxSum += b.taxamount;
				netSum += b.netamount;
				decimal rawPaid = b.collectedamount + b.paidviarecipt;
				decimal collected;
				if (rawPaid > 0m)
				{
					collected = Math.Min(b.netamount, rawPaid);
				}
				else
				{
					collected = (string.Equals(b.paymentstatus?.Trim(), "paid", StringComparison.OrdinalIgnoreCase) ? b.netamount : 0m);
				}
				decimal balance = Math.Max(0m, b.netamount - collected);
				collSum += collected;
				balSum += balance;
				decimal splitAllocated = 0m;
				AddPm(b.pmc1, b.pmc1_amount);
				AddPm(b.pmc2, b.pmc2_amount);
				AddPm(b.pmc3, b.pmc3_amount);
				decimal remainder = collected - splitAllocated;
				if (remainder > 0.009m)
				{
					AddPm(b.paymentmode, remainder);
				}
				void AddPm(string? pm, decimal amt)
				{
					if (!(amt <= 0m))
					{
						string text = (pm ?? "").Trim();
						string text2;
						if (string.IsNullOrWhiteSpace(text))
						{
							text2 = "CASH";
						}
						else
						{
							text2 = ((!decimal.TryParse(text, out var result) || !paymodeMap.TryGetValue(result, out var value)) ? text.ToUpperInvariant() : value);
						}
						paymodeSet.Add(text2);
						rowPaymodes[text2] = (rowPaymodes.TryGetValue(text2, out var value2) ? (value2 + amt) : amt);
						totalPaymodes[text2] = (totalPaymodes.TryGetValue(text2, out var value3) ? (value3 + amt) : amt);
						splitAllocated += amt;
					}
				}
			}
			rows.Add(new ConsolidatedSalesDateRowDto
			{
				date = grp.Key,
				date_label = grp.Key.ToString("dd-MM-yyyy"),
				bill_from = ordered.First().bill_no,
				bill_to = ordered.Last().bill_no,
				bill_count = ordered.Count,
				gross_amount = grossSum,
				discount_amount = discSum,
				tax_percents = (taxByDate.TryGetValue(grp.Key, out var tp) ? tp : "0%"),
				tax_amount = taxSum,
				net_amount = netSum,
				collected_amount = collSum,
				paymodes = rowPaymodes,
				balance_amount = balSum
			});
			tp = null;
		}
		return new ConsolidatedSalesReportResponse
		{
			fromdate = fromDt,
			todate = todate.Date,
			warehouse_name = warehouseName,
			paymode_columns = paymodeSet.ToList(),
			rows = rows,
			total_bill_count = rows.Sum((ConsolidatedSalesDateRowDto r) => r.bill_count),
			total_gross = rows.Sum((ConsolidatedSalesDateRowDto r) => r.gross_amount),
			total_discount = rows.Sum((ConsolidatedSalesDateRowDto r) => r.discount_amount),
			total_tax = rows.Sum((ConsolidatedSalesDateRowDto r) => r.tax_amount),
			total_net = rows.Sum((ConsolidatedSalesDateRowDto r) => r.net_amount),
			total_collected = rows.Sum((ConsolidatedSalesDateRowDto r) => r.collected_amount),
			total_paymodes = totalPaymodes,
			total_balance = rows.Sum((ConsolidatedSalesDateRowDto r) => r.balance_amount)
		};
	}

	public async Task<string?> ConsolidatedSalesReportPDF(DateTime fromdate, DateTime todate, string tenant_code, string? warehousecode = null)
	{
		ConsolidatedSalesReportResponse data = await GetConsolidatedSalesDataAsync(fromdate, todate, tenant_code, warehousecode);
		(object? companyInfo, byte[]? logoImage) tuple = await GetTenantCompanyAndLogoAsync(tenant_code);
		object companyInfo = tuple.companyInfo;
		byte[] logoImage = tuple.logoImage;
		string fullAddress = (string)((dynamic)companyInfo)?.address_line1;
		using (IDbConnection dbAddr = new NpgsqlConnection(_conn))
		{
			dynamic addrRow = await dbAddr.QueryFirstOrDefaultAsync<object>("\r\n                    SELECT address_line1, address_line2, city, state, pincode\r\n                    FROM mastertenant.tenants\r\n                    WHERE tenant_code = @tenant_code\r\n                    LIMIT 1;", new { tenant_code });
			if (addrRow != null)
			{
				IEnumerable<string> line1Parts = from s in new string[2]
					{
						(string)addrRow.address_line1,
						(string)addrRow.address_line2
					}
					where !string.IsNullOrWhiteSpace(s)
					select s.Trim().TrimEnd(',');
				IEnumerable<string> line2Parts = from s in new string[3]
					{
						(string)addrRow.city,
						(string)addrRow.state,
						(string)addrRow.pincode
					}
					where !string.IsNullOrWhiteSpace(s)
					select s.Trim().TrimEnd(',');
				List<string> lines = new List<string>();
				string l1 = string.Join(", ", line1Parts);
				string l2 = string.Join(", ", line2Parts);
				if (!string.IsNullOrWhiteSpace(l1))
				{
					lines.Add(l1);
				}
				if (!string.IsNullOrWhiteSpace(l2))
				{
					lines.Add(l2);
				}
				if (lines.Count > 0)
				{
					fullAddress = string.Join("\n", lines);
				}
			}
		}
		var payload = new
		{
			LogoImage = logoImage,
			CompanyName = (string)((dynamic)companyInfo)?.legal_name,
			BranchName = (string)null,
			CompanyAddress = fullAddress,
			CompanyContactNo = (string)((dynamic)companyInfo)?.contact_number,
			CompanyEmail = (string)((dynamic)companyInfo)?.contact_email,
			tenant_code = tenant_code,
			warehouse_name = data.warehouse_name,
			fromdate = data.fromdate,
			todate = data.todate,
			paymode_columns = data.paymode_columns,
			rows = data.rows,
			total_bill_count = data.total_bill_count,
			total_gross = data.total_gross,
			total_discount = data.total_discount,
			total_tax = data.total_tax,
			total_net = data.total_net,
			total_collected = data.total_collected,
			total_paymodes = data.total_paymodes,
			total_balance = data.total_balance
		};
		return await PostReportToServerAsync("/api/ConsolidatedSalesReport/getconsolidatedsalesreport", payload);
	}

	public async Task<ItemStockMovementReportResponse> GetItemStockMovementDataAsync(
		DateTime? fromdate,
		DateTime? todate,
		string tenant_code,
		string? warehousecode = null,
		long? categorycode = null,
		long? itemcode = null,
		string? search = null)
	{
		string inventoryConn = _config.GetConnectionString("inventory_conn");
		DateTime effectiveFrom = (fromdate ?? DateTime.Today).Date;
		DateTime effectiveTo = (todate ?? fromdate ?? DateTime.Today).Date.AddDays(1).AddSeconds(-1);
		string? whFilter = string.IsNullOrWhiteSpace(warehousecode)
			|| warehousecode.Equals("null", StringComparison.OrdinalIgnoreCase)
			|| warehousecode.Equals("undefined", StringComparison.OrdinalIgnoreCase)
			|| warehousecode.Equals("all", StringComparison.OrdinalIgnoreCase)
			? null
			: warehousecode.Trim();
		string? searchPattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim().ToLower()}%";

		using IDbConnection dbInv = new NpgsqlConnection(inventoryConn);

		string sql = @"
			WITH stock_base AS (
				SELECT
					COALESCE(NULLIF(sm.warehousecode::text, ''), '0') AS warehouse_code,
					COALESCE(NULLIF(wm.warehousename, ''), 'Main Store') AS warehouse_name,
					sm.itemcode,
					im.itemname,
					COALESCE(NULLIF(cm.categoryname, ''), 'General') AS categoryname,
					COALESCE(SUM(sm.closingstock), 0)::numeric AS live_closing,
					MAX(COALESCE(
						NULLIF(sm.unitcost, 0),
						CASE
							WHEN COALESCE(im.packsize, 0) > 1 THEN COALESCE(im.purchaserate, 0) / im.packsize
							ELSE COALESCE(im.purchaserate, 0)
						END,
						0
					))::numeric AS unit_cost
				FROM public.stock_master sm
				JOIN public.item_master im
				  ON im.itemcode = sm.itemcode
				 AND im.tenantcode = sm.tenantcode
				 AND COALESCE(im.deleted, false) = false
				LEFT JOIN public.category_master cm
				       ON cm.categorycode = im.categorycode
				      AND (cm.tenantcode = im.tenantcode OR cm.tenantcode IS NULL)
				LEFT JOIN public.warehouse_master wm
				       ON wm.warehousecode::text = sm.warehousecode::text
				      AND wm.tenantcode = sm.tenantcode
				      AND COALESCE(wm.isdeleted, false) = false
				WHERE COALESCE(sm.deleted, false) = false
				  AND sm.tenantcode = @tenant_code
				  AND (@whFilter::text IS NULL OR sm.warehousecode::text = @whFilter::text)
				  AND (@categorycode::bigint IS NULL OR im.categorycode = @categorycode::bigint)
				  AND (@itemcode::bigint IS NULL OR sm.itemcode = @itemcode::bigint)
				  AND (@searchPattern::text IS NULL OR LOWER(im.itemname) LIKE @searchPattern::text)
				GROUP BY COALESCE(NULLIF(sm.warehousecode::text, ''), '0'),
				         COALESCE(NULLIF(wm.warehousename, ''), 'Main Store'),
				         sm.itemcode, im.itemname, COALESCE(NULLIF(cm.categoryname, ''), 'General')
			),
			purch_agg AS (
				SELECT
					COALESCE(NULLIF(pd.warehousecode::text, ''), '0') AS warehouse_code,
					pd.itemcode,
					SUM(CASE
						WHEN COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @effectiveFrom
						 AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) <= @effectiveTo
						THEN COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1))
						ELSE 0
					END)::numeric AS period_purch,
					SUM(CASE
						WHEN COALESCE(pm.billdate, pm.invoicedate, pm.createddate) > @effectiveTo
						THEN COALESCE(NULLIF(pd.packg, 0), (COALESCE(pd.quantity, 0) + COALESCE(pd.freequantity, 0)) * COALESCE(NULLIF(pd.packsize, 0), 1))
						ELSE 0
					END)::numeric AS post_purch
				FROM public.purchase_detail pd
				JOIN public.purchase_master pm ON pm.purchasecode = pd.purchasecode AND pm.tenantcode = pd.tenantcode
				WHERE pd.tenantcode = @tenant_code
				  AND COALESCE(pm.deleted, false) = false
				  AND (@whFilter::text IS NULL OR pd.warehousecode::text = @whFilter::text)
				  AND (@itemcode::bigint IS NULL OR pd.itemcode = @itemcode::bigint)
				  AND COALESCE(pm.billdate, pm.invoicedate, pm.createddate) >= @effectiveFrom
				GROUP BY 1, 2
			),
			purch_ret_agg AS (
				SELECT
					COALESCE(NULLIF(prm.warehousecode::text, ''), '0') AS warehouse_code,
					prm.itemcode,
					SUM(CASE WHEN prm.createddate >= @effectiveFrom AND prm.createddate <= @effectiveTo
						THEN COALESCE(prm.totalqty, prm.returnqty, 0) ELSE 0 END)::numeric AS period_purch_ret,
					SUM(CASE WHEN prm.createddate > @effectiveTo
						THEN COALESCE(prm.totalqty, prm.returnqty, 0) ELSE 0 END)::numeric AS post_purch_ret
				FROM public.purchase_return_master prm
				WHERE prm.tenantcode = @tenant_code
				  AND COALESCE(prm.deleted, false) = false
				  AND (@whFilter::text IS NULL OR prm.warehousecode::text = @whFilter::text)
				  AND (@itemcode::bigint IS NULL OR prm.itemcode = @itemcode::bigint)
				  AND prm.createddate >= @effectiveFrom
				GROUP BY 1, 2
			),
			sales_agg AS (
				SELECT
					COALESCE(NULLIF(sd.warehousecode::text, ''), NULLIF(sm_sal.warehousecode::text, ''), '0') AS warehouse_code,
					sd.itemcode,
					SUM(CASE
						WHEN COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) >= @effectiveFrom
						 AND COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) <= @effectiveTo
						THEN COALESCE(sd.quantity, 0) ELSE 0
					END)::numeric AS period_sales,
					SUM(CASE
						WHEN COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) > @effectiveTo
						THEN COALESCE(sd.quantity, 0) ELSE 0
					END)::numeric AS post_sales
				FROM public.sales_detail sd
				JOIN public.sales_master sm_sal ON sm_sal.salescode = sd.salescode AND sm_sal.tenantcode = sd.tenantcode
				WHERE sd.tenantcode = @tenant_code
				  AND COALESCE(sm_sal.deleted, false) = false
				  AND (@whFilter::text IS NULL OR COALESCE(sd.warehousecode::text, sm_sal.warehousecode::text) = @whFilter::text)
				  AND (@itemcode::bigint IS NULL OR sd.itemcode = @itemcode::bigint)
				  AND COALESCE(sm_sal.billdate, sm_sal.invoicedate, sm_sal.createddate) >= @effectiveFrom
				GROUP BY 1, 2
			),
			sales_ret_agg AS (
				SELECT
					COALESCE(NULLIF(srm.warehousecode::text, ''), NULLIF(sm_sal.warehousecode::text, ''), '0') AS warehouse_code,
					srm.itemcode,
					SUM(CASE
						WHEN COALESCE(srm.createddate, sm_sal.billdate) >= @effectiveFrom
						 AND COALESCE(srm.createddate, sm_sal.billdate) <= @effectiveTo
						THEN COALESCE(srm.totalqty, srm.returnqty, 0) ELSE 0
					END)::numeric AS period_sales_ret,
					SUM(CASE
						WHEN COALESCE(srm.createddate, sm_sal.billdate) > @effectiveTo
						THEN COALESCE(srm.totalqty, srm.returnqty, 0) ELSE 0
					END)::numeric AS post_sales_ret
				FROM public.sales_return_master srm
				LEFT JOIN public.sales_master sm_sal ON sm_sal.salescode = srm.salescode AND sm_sal.tenantcode = srm.tenantcode
				WHERE srm.tenantcode = @tenant_code
				  AND COALESCE(srm.deleted, false) = false
				  AND (@whFilter::text IS NULL OR COALESCE(srm.warehousecode::text, sm_sal.warehousecode::text) = @whFilter::text)
				  AND (@itemcode::bigint IS NULL OR srm.itemcode = @itemcode::bigint)
				  AND COALESCE(srm.createddate, sm_sal.billdate) >= @effectiveFrom
				GROUP BY 1, 2
			),
			adj_agg AS (
				SELECT
					COALESCE(NULLIF(sal.warehousecode::text, ''), '0') AS warehouse_code,
					sal.itemcode,
					SUM(CASE
						WHEN COALESCE(sal.adjustmentdate, sal.createddate) >= @effectiveFrom
						 AND COALESCE(sal.adjustmentdate, sal.createddate) <= @effectiveTo
						THEN (COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0)) ELSE 0
					END)::numeric AS period_adj,
					SUM(CASE
						WHEN COALESCE(sal.adjustmentdate, sal.createddate) > @effectiveTo
						THEN (COALESCE(sal.afterqty, 0) - COALESCE(sal.beforeqty, 0)) ELSE 0
					END)::numeric AS post_adj
				FROM public.stock_adjustment_log sal
				WHERE sal.tenantcode = @tenant_code
				  AND COALESCE(sal.deleted, false) = false
				  AND (@whFilter::text IS NULL OR sal.warehousecode::text = @whFilter::text)
				  AND (@itemcode::bigint IS NULL OR sal.itemcode = @itemcode::bigint)
				  AND COALESCE(sal.adjustmentdate, sal.createddate) >= @effectiveFrom
				GROUP BY 1, 2
			),
			trf_out_agg AS (
				SELECT
					COALESCE(NULLIF(stm.fromwarehousecode::text, ''), '0') AS warehouse_code,
					std.itemcode,
					SUM(CASE
						WHEN COALESCE(stm.transferdate, stm.createddate) >= @effectiveFrom
						 AND COALESCE(stm.transferdate, stm.createddate) <= @effectiveTo
						THEN COALESCE(std.transferqty, 0) ELSE 0
					END)::numeric AS period_trf_out,
					SUM(CASE
						WHEN COALESCE(stm.transferdate, stm.createddate) > @effectiveTo
						THEN COALESCE(std.transferqty, 0) ELSE 0
					END)::numeric AS post_trf_out
				FROM public.stock_transfer_detail std
				JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode = std.tenantcode
				WHERE std.tenantcode = @tenant_code
				  AND UPPER(COALESCE(stm.status, '')) IN ('IN_TRANSIT', 'RECEIVED', 'COMPLETED', 'DISPATCHED', 'APPROVED')
				  AND (@whFilter::text IS NULL OR stm.fromwarehousecode::text = @whFilter::text)
				  AND (@itemcode::bigint IS NULL OR std.itemcode = @itemcode::bigint)
				  AND COALESCE(stm.transferdate, stm.createddate) >= @effectiveFrom
				GROUP BY 1, 2
			),
			trf_in_agg AS (
				SELECT
					COALESCE(NULLIF(stm.towarehousecode::text, ''), '0') AS warehouse_code,
					std.itemcode,
					SUM(CASE
						WHEN COALESCE(stm.transferdate, stm.createddate) >= @effectiveFrom
						 AND COALESCE(stm.transferdate, stm.createddate) <= @effectiveTo
						THEN COALESCE(std.transferqty, 0) ELSE 0
					END)::numeric AS period_trf_in,
					SUM(CASE
						WHEN COALESCE(stm.transferdate, stm.createddate) > @effectiveTo
						THEN COALESCE(std.transferqty, 0) ELSE 0
					END)::numeric AS post_trf_in
				FROM public.stock_transfer_detail std
				JOIN public.stock_transfer_master stm ON stm.transfercode = std.transfercode AND stm.tenantcode = std.tenantcode
				WHERE std.tenantcode = @tenant_code
				  AND UPPER(COALESCE(stm.status, '')) IN ('RECEIVED', 'COMPLETED')
				  AND (@whFilter::text IS NULL OR stm.towarehousecode::text = @whFilter::text)
				  AND (@itemcode::bigint IS NULL OR std.itemcode = @itemcode::bigint)
				  AND COALESCE(stm.transferdate, stm.createddate) >= @effectiveFrom
				GROUP BY 1, 2
			),
			computed AS (
				SELECT
					sb.warehouse_code,
					sb.warehouse_name,
					sb.itemcode,
					sb.itemname,
					sb.categoryname,
					(
						(
							sb.live_closing
							- COALESCE(pa.post_purch, 0)
							+ COALESCE(pra.post_purch_ret, 0)
							+ COALESCE(sa.post_sales, 0)
							- COALESCE(sra.post_sales_ret, 0)
							- COALESCE(aa.post_adj, 0)
							+ COALESCE(toa.post_trf_out, 0)
							- COALESCE(tia.post_trf_in, 0)
						)
						- COALESCE(pa.period_purch, 0)
						+ COALESCE(pra.period_purch_ret, 0)
						+ COALESCE(sa.period_sales, 0)
						- COALESCE(sra.period_sales_ret, 0)
						- COALESCE(aa.period_adj, 0)
						+ COALESCE(toa.period_trf_out, 0)
						- COALESCE(tia.period_trf_in, 0)
					) AS opening_stock,
					COALESCE(pa.period_purch, 0) AS purchase_qty,
					COALESCE(pra.period_purch_ret, 0) AS purchase_return_qty,
					COALESCE(sa.period_sales, 0) AS sales_qty,
					COALESCE(sra.period_sales_ret, 0) AS sales_return_qty,
					(
						sb.live_closing
						- COALESCE(pa.post_purch, 0)
						+ COALESCE(pra.post_purch_ret, 0)
						+ COALESCE(sa.post_sales, 0)
						- COALESCE(sra.post_sales_ret, 0)
						- COALESCE(aa.post_adj, 0)
						+ COALESCE(toa.post_trf_out, 0)
						- COALESCE(tia.post_trf_in, 0)
					) AS closing_stock,
					sb.unit_cost
				FROM stock_base sb
				LEFT JOIN purch_agg pa ON pa.warehouse_code = sb.warehouse_code AND pa.itemcode = sb.itemcode
				LEFT JOIN purch_ret_agg pra ON pra.warehouse_code = sb.warehouse_code AND pra.itemcode = sb.itemcode
				LEFT JOIN sales_agg sa ON sa.warehouse_code = sb.warehouse_code AND sa.itemcode = sb.itemcode
				LEFT JOIN sales_ret_agg sra ON sra.warehouse_code = sb.warehouse_code AND sra.itemcode = sb.itemcode
				LEFT JOIN adj_agg aa ON aa.warehouse_code = sb.warehouse_code AND aa.itemcode = sb.itemcode
				LEFT JOIN trf_out_agg toa ON toa.warehouse_code = sb.warehouse_code AND toa.itemcode = sb.itemcode
				LEFT JOIN trf_in_agg tia ON tia.warehouse_code = sb.warehouse_code AND tia.itemcode = sb.itemcode
			)
			SELECT
				warehouse_code,
				warehouse_name,
				itemcode,
				itemname,
				categoryname,
				opening_stock,
				purchase_qty,
				purchase_return_qty,
				sales_qty,
				sales_return_qty,
				closing_stock,
				unit_cost,
				(closing_stock * unit_cost) AS stock_value
			FROM computed
			WHERE purchase_qty <> 0
			   OR purchase_return_qty <> 0
			   OR sales_qty <> 0
			   OR sales_return_qty <> 0
			ORDER BY warehouse_name, categoryname, itemname;";

		var allRows = (await dbInv.QueryAsync<ItemStockMovementRowDto>(sql, new
		{
			tenant_code,
			whFilter,
			categorycode,
			itemcode,
			searchPattern,
			effectiveFrom,
			effectiveTo
		})).ToList();

		var stores = allRows
			.GroupBy(r => new { r.warehouse_code, r.warehouse_name })
			.OrderBy(g => g.Key.warehouse_name)
			.Select(g =>
			{
				var list = g.ToList();
				return new ItemStockMovementStoreGroupDto
				{
					warehouse_code = g.Key.warehouse_code,
					warehouse_name = g.Key.warehouse_name,
					items = list,
					total_opening = list.Sum(x => x.opening_stock),
					total_purchase = list.Sum(x => x.purchase_qty),
					total_purchase_return = list.Sum(x => x.purchase_return_qty),
					total_sales = list.Sum(x => x.sales_qty),
					total_sales_return = list.Sum(x => x.sales_return_qty),
					total_closing = list.Sum(x => x.closing_stock),
					total_stock_value = list.Sum(x => x.stock_value)
				};
			})
			.ToList();

		return new ItemStockMovementReportResponse
		{
			fromdate = effectiveFrom,
			todate = effectiveTo.Date,
			stores = stores,
			total_items = allRows.Count,
			total_opening = allRows.Sum(x => x.opening_stock),
			total_purchase = allRows.Sum(x => x.purchase_qty),
			total_purchase_return = allRows.Sum(x => x.purchase_return_qty),
			total_sales = allRows.Sum(x => x.sales_qty),
			total_sales_return = allRows.Sum(x => x.sales_return_qty),
			total_closing = allRows.Sum(x => x.closing_stock),
			total_stock_value = allRows.Sum(x => x.stock_value)
		};
	}

	public async Task<string?> ItemStockMovementReportPDF(
		DateTime? fromdate,
		DateTime? todate,
		string tenant_code,
		string? warehousecode = null,
		long? categorycode = null,
		long? itemcode = null,
		string? search = null)
	{
		var data = await GetItemStockMovementDataAsync(fromdate, todate, tenant_code, warehousecode, categorycode, itemcode, search);
		var (companyInfo, logoImage) = await GetTenantCompanyAndLogoAsync(tenant_code);

		string? fullAddress = (string?)((dynamic?)companyInfo)?.address_line1;
		using (IDbConnection dbAddr = new NpgsqlConnection(_conn))
		{
			var addrRow = await dbAddr.QueryFirstOrDefaultAsync<dynamic>(@"
				SELECT address_line1, address_line2, city, state, pincode
				FROM mastertenant.tenants
				WHERE tenant_code = @tenant_code
				LIMIT 1;", new { tenant_code });
			if (addrRow != null)
			{
				var line1Parts = new[] { (string?)addrRow.address_line1, (string?)addrRow.address_line2 }
					.Where(s => !string.IsNullOrWhiteSpace(s))
					.Select(s => s!.Trim().TrimEnd(','));
				var line2Parts = new[] { (string?)addrRow.city, (string?)addrRow.state, (string?)addrRow.pincode }
					.Where(s => !string.IsNullOrWhiteSpace(s))
					.Select(s => s!.Trim().TrimEnd(','));
				var lines = new List<string>();
				string l1 = string.Join(", ", line1Parts);
				string l2 = string.Join(", ", line2Parts);
				if (!string.IsNullOrWhiteSpace(l1)) lines.Add(l1);
				if (!string.IsNullOrWhiteSpace(l2)) lines.Add(l2);
				if (lines.Count > 0)
					fullAddress = string.Join("\n", lines);
			}
		}

		var payload = new
		{
			LogoImage = logoImage,
			CompanyName = (string?)((dynamic?)companyInfo)?.legal_name,
			BranchName = (string?)null,
			CompanyAddress = fullAddress,
			CompanyContactNo = (string?)((dynamic?)companyInfo)?.contact_number,
			CompanyEmail = (string?)((dynamic?)companyInfo)?.contact_email,
			tenant_code = tenant_code,
			data.fromdate,
			data.todate,
			data.stores,
			data.total_items,
			data.total_opening,
			data.total_purchase,
			data.total_purchase_return,
			data.total_sales,
			data.total_sales_return,
			data.total_closing,
			data.total_stock_value
		};

		return await PostReportToServerAsync("/api/ItemStockMovementReport/getitemstockmovementreport", payload);
	}
}
}
