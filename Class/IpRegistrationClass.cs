using Dapper;
using medico_backend.Model;
using Npgsql;
using System.Data;
using static medico_backend.Model.IPRegistrationModel;

namespace medico_backend.Class
{
    public class IpRegistrationClass
    {
        private readonly string _db_conn;
        private readonly string _cust_conn;
        private readonly BedStatusClass _bedStatusCls;
        private readonly UnbilledChargesClass _unbilledCls;

        public IpRegistrationClass(IConfiguration configuration, BedStatusClass bedStatusCls, UnbilledChargesClass unbilledCls)
        {
            _db_conn = configuration.GetConnectionString("conn")!;
            var env = configuration["Environment"] ?? "live";
            _cust_conn = configuration[$"Environments:{env}:ConnectionStrings:cust_conn"]
                         ?? configuration.GetConnectionString("cust_conn")!;
            _bedStatusCls = bedStatusCls;
            _unbilledCls = unbilledCls;
        }

        // ─────────────────────────────────────────
        // GENERATE IP NUMBER
        // ─────────────────────────────────────────
        private async Task<string> GenerateIpNo(IDbConnection db, string tenant_code)
        {
            string sql = @"SELECT COALESCE(MAX(
                           CAST(SPLIT_PART(ip_no, '/', 4) AS INT)
                       ), 0) + 1
                       FROM   ip_registration
                       WHERE  tenant_code = @tenant_code
                       AND    isdeleted   = false
                       AND    SPLIT_PART(ip_no, '/', 2) = @year
                       AND    SPLIT_PART(ip_no, '/', 3) = @month";

            var now = DateTime.UtcNow;
            string year = now.Year.ToString();
            string month = now.Month.ToString("D2");

            int next = await db.ExecuteScalarAsync<int>(sql, new { tenant_code, year, month });
            return $"IPD/{year}/{month}/{next:D4}";
        }

        // ─────────────────────────────────────────
        // CREATE IP REGISTRATION (ADMIT PATIENT)
        // Writes: ip_registration + bed_status (OCCUPIED). NOT bed_transfer.
        // ─────────────────────────────────────────
        public async Task<string> CreateIpRegistration(CreateIpRegistrationRequest req, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                if (req.isinsurancepatient && string.IsNullOrWhiteSpace(req.policyno))
                {
                    tx.Rollback();
                    return "policyno is required for insurance patients";
                }

                var bedRow = await db.QueryFirstOrDefaultAsync(
                    @"SELECT bedcode FROM public.bed_master
                      WHERE bedcode = @bedcode AND tenant_code = @tenant_code
                      AND (deleted IS NULL OR deleted = false)
                      FOR UPDATE",
                    new { req.bedcode, tenant_code }, tx);

                if (bedRow == null)
                {
                    tx.Rollback();
                    return "Bed not found";
                }

                var activeOccupant = await db.QueryFirstOrDefaultAsync(
                    @"SELECT ip_id FROM ip_registration
                      WHERE bedcode = @bedcode AND tenant_code = @tenant_code
                      AND ip_status = 'ADMITTED' AND isdeleted = false",
                    new { req.bedcode, tenant_code }, tx);

                if (activeOccupant != null)
                {
                    tx.Rollback();
                    return "Selected bed is currently occupied";
                }

                var data = new IpRegistrationModel
                {
                    ip_id = Guid.NewGuid(),
                    ip_no = await GenerateIpNo(db, tenant_code),
                    custid = req.custid,
                    booking_id = req.booking_id,
                    op_id = req.op_id,
                    dcode = req.dcode,
                    referring_dcode = req.referring_dcode,
                    department_code = req.department_code,
                    admission_type = string.IsNullOrWhiteSpace(req.admission_type) ? "PLANNED" : req.admission_type.ToUpper(),
                    admission_reason = req.admission_reason,
                    admitdate = req.admitdate ?? DateTime.UtcNow,
                    expected_dischargedate = req.expected_dischargedate,
                    branchcode = req.branchcode,
                    blockcode = req.blockcode,
                    flrcode = req.flrcode,
                    wrdcode = req.wrdcode,
                    rmtcode = req.rmtcode,
                    billing_rmtcode = req.billing_rmtcode ?? req.rmtcode,     // defaults to physical if not chosen
                    billing_type = req.billing_type,
                    bedcode = req.bedcode,
                    ip_status = "ADMITTED",
                    patient_status = string.IsNullOrWhiteSpace(req.patient_status) ? null : req.patient_status.Trim(),
                    isreimbursementpatient = req.isreimbursementpatient,
                    isinsurancepatient = req.isinsurancepatient,
                    insurance_company = req.insurance_company,
                    policyno = req.policyno,
                    authorizationno = req.authorizationno,
                    tpa_name = req.tpa_name,
                    insurance_approved_amount = req.insurance_approved_amount,
                    insurance_status = req.isinsurancepatient ? "PENDING" : null,
                    guardian_name = req.guardian_name,
                    guardian_relation = req.guardian_relation,
                    guardian_contact = req.guardian_contact,
                    id_proof_name = req.id_proof_name,
                    id_proof_id = req.id_proof_id,
                    identification_mark = req.identification_mark,
                    notes = req.notes,
                    usercode = req.usercode ?? 1,
                    tenant_code = tenant_code,
                    isdeleted = false,
                    created_at = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc),
                    updated_at = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc)
                };

                await db.ExecuteAsync(@"
                    INSERT INTO ip_registration
                    (ip_id, ip_no, custid, booking_id, op_id, dcode, referring_dcode, department_code,
                     admission_type, admission_reason, admitdate, expected_dischargedate,
                     branchcode, blockcode, flrcode, wrdcode, rmtcode, billing_rmtcode, billing_type,bedcode, ip_status, patient_status, isreimbursementpatient,
                     isinsurancepatient, insurance_company, policyno, authorizationno, tpa_name,
                     insurance_approved_amount, insurance_status,
                     guardian_name, guardian_relation, guardian_contact,
                     id_proof_name, id_proof_id, identification_mark,
                     notes, usercode, tenant_code, isdeleted, created_at, updated_at)
                    VALUES
                    (@ip_id, @ip_no, @custid, @booking_id, @op_id, @dcode, @referring_dcode, @department_code,
                     @admission_type, @admission_reason, @admitdate, @expected_dischargedate,
                     @branchcode, @blockcode, @flrcode, @wrdcode, @rmtcode,@billing_rmtcode, @billing_type, @bedcode, @ip_status, @patient_status, @isreimbursementpatient,
                     @isinsurancepatient, @insurance_company, @policyno, @authorizationno, @tpa_name,
                     @insurance_approved_amount, @insurance_status,
                     @guardian_name, @guardian_relation, @guardian_contact,
                     @id_proof_name, @id_proof_id, @identification_mark,
                     @notes, @usercode, @tenant_code, @isdeleted, @created_at, @updated_at)",
                    data, tx);

                // ── Log OCCUPIED in bed_status ONLY (no bed_transfer insert here) ──
                await _bedStatusCls.InsertOccupied(
                    db, tx, data.bedcode!.Value, data.ip_id, data.ip_no, data.custid,
                    data.admitdate, tenant_code);

                // in CreateIpRegistration, right after commit:
                tx.Commit();
                var rrResult = await _unbilledCls.RecalculateRoomRent(data.ip_id, tenant_code);
                Console.WriteLine($"[ROOMRENT-CREATE] {rrResult}");
                // ✅ NEW — reimbursement patient charge to unbilled
                // ✅ Registration fee (+ reimbursement fee if reimbursement patient) → one unbilled line
                var (regTcode, regRate, regAmount) = await GetIpRegistrationFee(db, tenant_code);

                double reimAmount = 0;
                if (data.isreimbursementpatient)
                {
                    var (_, _, amt) = await GetIpReimbursementFee(db, tenant_code);
                    reimAmount = amt;
                }

                double totalRegAmount = regAmount + reimAmount;

                if (totalRegAmount > 0)
                {
                    await _unbilledCls.AddIpRegistrationCharge(new AddUnbilledIpRegistrationRequest
                    {
                        ip_id = data.ip_id,
                        custid = data.custid,
                        tcode = regTcode,          // registration tcode, so it shows as the registration charge
                        rate = totalRegAmount,
                        amount = totalRegAmount,
                        quantity = 1
                    }, tenant_code);
                }

                return $"Success|IpNo:{data.ip_no}|IpId:{data.ip_id}";
            }
            catch (Exception ex)
            {
                tx.Rollback();
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // DISCHARGE PATIENT
        // Updates ip_registration + marks bed_status VACANT. No bed_transfer touch.
        // ─────────────────────────────────────────
        public async Task<string> Discharge(DischargeRequest req, string tenant_code)
        {
            var dischargeDate = req.dischargedate.HasValue
    ? DateTime.SpecifyKind(req.dischargedate.Value, DateTimeKind.Utc)
    : DateTime.UtcNow;

            await _unbilledCls.RecalculateRoomRent(req.ip_id, tenant_code, dischargeDate);

            if (!await _unbilledCls.IsFullyBilled(req.ip_id, tenant_code))
                return "Cannot discharge: unbilled charges are pending. Generate the final bill first.";

            if (!await _unbilledCls.IsPaymentSettled(req.ip_id, tenant_code))
                return "Cannot discharge: outstanding balance has not been paid.";
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                var existing = await db.QueryFirstOrDefaultAsync<IpRegistrationModel>(
                    "SELECT * FROM ip_registration WHERE ip_id = @ip_id AND tenant_code = @tenant_code AND isdeleted = false FOR UPDATE",
                    new { req.ip_id, tenant_code }, tx);

                if (existing == null) { tx.Rollback(); return "IP Registration not found"; }
                if (existing.ip_status == "DISCHARGED") { tx.Rollback(); return "Patient already discharged"; }

                await db.ExecuteAsync(@"
    UPDATE ip_registration
    SET ip_status = 'DISCHARGED',
        dischargedate = @dischargedate,
        discharge_type = @discharge_type,
        discharge_summary = @discharge_summary,
        updated_at = now()
    WHERE ip_id = @ip_id AND tenant_code = @tenant_code",
     new
     {
         req.ip_id,
         dischargedate = dischargeDate,
         discharge_type = req.discharge_type.ToUpper(),
         req.discharge_summary,
         tenant_code
     }, tx);

                // ── Mark bed VACANT (needs cleaning) in bed_status ──────
                await _bedStatusCls.MarkVacant(db, tx, existing.bedcode!.Value, existing.ip_id, tenant_code);

                tx.Commit();
                return "Success";
            }
            catch (Exception ex)
            {
                tx.Rollback();
                return ex.Message;
            }
        }

        // ─────────────────────────────────────────
        // GET ALL (with filters)
        // ─────────────────────────────────────────
        // Same shape as IpRegistrationModel plus joined patient display fields.
        // Same shape as IpRegistrationModel plus joined patient display fields.
        public class IpRegistrationListModel : IpRegistrationModel
        {
            public string? patient_name { get; set; }
            public string? mobile { get; set; }

            public bool? isvip { get; set; }

            // patient details + tenant custcode
            public string? custcode { get; set; }
            public string? gender { get; set; }
            public int? ageyears { get; set; }
            public int? agemonths { get; set; }
            public int? agedays { get; set; }
            public DateTime? dateofbirth { get; set; }
        }
        public async Task<List<IpRegistrationListModel>> GetAll(
            string tenant_code, string? ip_status = null, int? dcode = null,
            DateTime? from_date = null, DateTime? to_date = null,
            int? rmtcode = null, int? wrdcode = null,
            string? admission_type = null)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            string? normalizedStatus = ip_status?.Trim().ToUpperInvariant();
            string? normalizedAdmissionType = string.IsNullOrWhiteSpace(admission_type) ||
                admission_type.Trim().Equals("ALL", StringComparison.OrdinalIgnoreCase)
                ? null
                : admission_type.Trim().ToUpperInvariant();
            string dateCol = normalizedStatus == "DISCHARGED"
                ? "COALESCE(i.dischargedate, i.admitdate)"
                : "i.admitdate";
            DateTime? fromDt = from_date?.Date;
            DateTime? toDtEnd = to_date?.Date.AddDays(1);

            if (normalizedStatus == "DISCHARGED" && !fromDt.HasValue && !toDtEnd.HasValue)
            {
                DateTime istToday = DateTime.UtcNow.AddHours(5.5).Date;
                fromDt = istToday.AddDays(-6);
                toDtEnd = istToday.AddDays(1);
            }

            string sql = $@"SELECT i.*
               FROM ip_registration i
               WHERE i.isdeleted = false AND i.tenant_code = @tenant_code
               AND (@ip_status IS NULL OR i.ip_status = @ip_status)
               AND (@admission_type::text IS NULL OR UPPER(COALESCE(i.admission_type, '')) = @admission_type::text)
               AND (@dcode IS NULL OR i.dcode = @dcode)
               AND (@rmtcode IS NULL OR i.rmtcode = @rmtcode)
               AND (@wrdcode IS NULL OR i.wrdcode = @wrdcode)
               AND (@from_date::timestamp IS NULL OR {dateCol} >= @from_date::timestamp)
               AND (@to_date::timestamp   IS NULL OR {dateCol} <  @to_date::timestamp)
               ORDER BY i.admitdate DESC";

            var list = (await db.QueryAsync<IpRegistrationListModel>(
                sql, new
                {
                    tenant_code,
                    ip_status = normalizedStatus,
                    admission_type = normalizedAdmissionType,
                    dcode,
                    rmtcode,
                    wrdcode,
                    from_date = fromDt,
                    to_date = toDtEnd
                })).ToList();

            if (list.Count == 0) return list;

            var custIds = list
                .Where(x => x.custid > 0)
                .Select(x => (long)x.custid)
                .Distinct()
                .ToArray();

            if (custIds.Length > 0)
            {
                using IDbConnection custDb = new NpgsqlConnection(_cust_conn);
                var custRows = await custDb.QueryAsync<dynamic>(@"
                    SELECT
                        c.custid,
                        c.name AS patient_name,
                        c.mobile,
                        c.isvip,
                        c.gender,
                        c.ageyears,
                        c.agemonths,
                        c.agedays,
                        c.dateofbirth,
                        crm.custcode
                    FROM customer_master c
                    LEFT JOIN LATERAL (
                        SELECT r.custcode
                        FROM customer_registration_master r
                        WHERE r.custid = c.custid
                          AND TRIM(r.tenant_code) = TRIM(@tenant_code)
                        ORDER BY r.regid
                        LIMIT 1
                    ) crm ON true
                    WHERE c.custid = ANY(@custIds);",
                    new { custIds, tenant_code });

                var custMap = custRows
                    .GroupBy(c => (long)c.custid)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (var item in list)
                {
                    if (item.custid > 0 && custMap.TryGetValue((long)item.custid, out var c))
                    {
                        item.patient_name = (string?)c.patient_name;
                        item.mobile = (string?)c.mobile;
                        item.isvip = (bool?)c.isvip;
                        item.gender = (string?)c.gender;
                        item.ageyears = (int?)c.ageyears;
                        item.agemonths = (int?)c.agemonths;
                        item.agedays = (int?)c.agedays;
                        item.dateofbirth = (DateTime?)c.dateofbirth;
                        item.custcode = (string?)c.custcode;
                    }
                }
            }

            return list;
        }

        // ─────────────────────────────────────────
        // GET BY IP_ID
        // ─────────────────────────────────────────
        public async Task<IpRegistrationModel?> GetById(Guid ip_id, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            string sql = @"SELECT * FROM ip_registration
                           WHERE ip_id = @ip_id AND tenant_code = @tenant_code AND isdeleted = false";

            return await db.QueryFirstOrDefaultAsync<IpRegistrationModel>(sql, new { ip_id, tenant_code });
        }

        // ─────────────────────────────────────────
        // GET CURRENTLY ADMITTED PATIENTS (with customer + bed details)
        // ─────────────────────────────────────────
        public async Task<List<dynamic>> GetActiveAdmissions(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            string sql = @"
                SELECT
                    ip.ip_id, ip.ip_no, ip.custid, ip.dcode, ip.admitdate,
                    ip.ip_status, ip.isinsurancepatient, ip.insurance_status,
                    ip.bedcode, bm.bedname,
                    rm.name AS roomtype_name,
                    wm.name AS ward_name,
                    fm.name AS floor_name
                FROM ip_registration ip
                LEFT JOIN public.bed_master bm ON bm.bedcode = ip.bedcode AND bm.tenant_code = ip.tenant_code
                LEFT JOIN public.roomtype_master rm ON rm.rmtcode = ip.rmtcode AND rm.tenant_code = ip.tenant_code
                LEFT JOIN public.ward_master wm ON wm.wrdcode = ip.wrdcode AND wm.tenant_code = ip.tenant_code
                LEFT JOIN public.floor_master fm ON fm.flrcode = ip.flrcode AND fm.tenant_code = ip.tenant_code
                WHERE ip.isdeleted = false AND ip.ip_status = 'ADMITTED' AND ip.tenant_code = @tenant_code
                ORDER BY ip.admitdate DESC";

            var res = (await db.QueryAsync<dynamic>(sql, new { tenant_code })).ToList();
            if (res.Count == 0) return res;

            var custIds = res.Select(r => (long?)r.custid).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToArray();
            var custMap = new Dictionary<long, (string? patient_name, string? mobile, string? gender)>();
            if (custIds.Length > 0)
            {
                using IDbConnection custDb = new NpgsqlConnection(_cust_conn);
                var custRows = await custDb.QueryAsync<(long custid, string? patient_name, string? mobile, string? gender)>(@"
                    SELECT c.custid::bigint, c.name AS patient_name, c.mobile, c.gender
                    FROM customer_master c
                    WHERE c.custid = ANY(@custIds)
                      AND TRIM(c.tenant_code) = TRIM(@tenant_code)",
                    new { custIds, tenant_code });
                foreach (var c in custRows)
                    custMap[c.custid] = (c.patient_name, c.mobile, c.gender);
            }

            foreach (var r in res)
            {
                var dict = (IDictionary<string, object?>)r;
                long? cid = dict.TryGetValue("custid", out var v) && v != null ? Convert.ToInt64(v) : null;
                if (cid.HasValue && custMap.TryGetValue(cid.Value, out var c))
                {
                    dict["patient_name"] = c.patient_name;
                    dict["mobile"] = c.mobile;
                    dict["gender"] = c.gender;
                }
                else
                {
                    dict["patient_name"] = null;
                    dict["mobile"] = null;
                    dict["gender"] = null;
                }
            }

            return res;
        }

        // ─────────────────────────────────────────
        // UPDATE — IP/ADMISSION DETAILS ONLY.
        // Does NOT touch branchcode/blockcode/flrcode/wrdcode/rmtcode/bedcode.
        // Use BedTransferController → /insert to move a patient's bed/room.
        // ─────────────────────────────────────────
        public async Task<string> Update(UpdateIpRegistrationRequest req, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            var existing = await db.QueryFirstOrDefaultAsync<IpRegistrationModel>(
                "SELECT * FROM ip_registration WHERE ip_id = @ip_id AND tenant_code = @tenant_code AND isdeleted = false",
                new { req.ip_id, tenant_code });

            if (existing == null) return "IP Registration not found";
            if (existing.ip_status == "DISCHARGED") return "Cannot update a discharged record";
            if (existing.ip_status == "CANCELLED") return "Cannot update a cancelled record";

            if (req.isinsurancepatient && string.IsNullOrWhiteSpace(req.policyno))
                return "policyno is required for insurance patients";

            string sql = @"UPDATE ip_registration SET
                custid                    = @custid,
                booking_id                = @booking_id,
                op_id                      = @op_id,
                dcode                     = @dcode,
                referring_dcode            = @referring_dcode,
                department_code            = @department_code,
                admission_type             = @admission_type,
                admission_reason           = @admission_reason,
                admitdate                  = @admitdate,
                expected_dischargedate     = @expected_dischargedate,
                isreimbursementpatient     = @isreimbursementpatient,
                isinsurancepatient         = @isinsurancepatient,
                insurance_company          = @insurance_company,
                policyno                   = @policyno,
                authorizationno            = @authorizationno,
                tpa_name                   = @tpa_name,
                insurance_approved_amount  = @insurance_approved_amount,
                insurance_status           = @insurance_status,
                guardian_name              = @guardian_name,
                guardian_relation          = @guardian_relation,
                guardian_contact           = @guardian_contact,
                id_proof_name              = @id_proof_name,
                id_proof_id                = @id_proof_id,
                identification_mark        = @identification_mark,
                notes                      = @notes,
                patient_status             = @patient_status,
                billing_rmtcode = @billing_rmtcode,
                billing_type    = @billing_type,
                usercode        = COALESCE(@usercode, usercode),
                updated_at                 = now()
                WHERE ip_id = @ip_id AND tenant_code = @tenant_code";

            int rows = await db.ExecuteAsync(sql, new
            {
                req.custid,
                req.booking_id,
                req.op_id,
                req.dcode,
                req.referring_dcode,
                req.department_code,
                admission_type = string.IsNullOrWhiteSpace(req.admission_type) ? existing.admission_type : req.admission_type.ToUpper(),
                req.admission_reason,
                admitdate = req.admitdate ?? existing.admitdate,
                req.expected_dischargedate,
                req.isreimbursementpatient,
                req.isinsurancepatient,
                req.insurance_company,
                req.policyno,
                req.authorizationno,
                req.tpa_name,
                req.insurance_approved_amount,
                insurance_status = req.insurance_status ?? (req.isinsurancepatient ? existing.insurance_status : null),
                req.guardian_name,
                req.guardian_relation,
                req.guardian_contact,
                req.id_proof_name,
                req.id_proof_id,
                req.identification_mark,
                req.notes,
                patient_status = string.IsNullOrWhiteSpace(req.patient_status) ? existing.patient_status : req.patient_status.Trim(),
                // Update() params object — add
                req.billing_rmtcode,
                req.billing_type,
                req.usercode,
                req.ip_id,
                tenant_code
            });

            if (rows > 0 && req.isreimbursementpatient && !existing.isreimbursementpatient)
            {
                var (_, _, reimAmount) = await GetIpReimbursementFee(db, tenant_code);
                var (regTcode, _, _) = await GetIpRegistrationFee(db, tenant_code);

                if (reimAmount > 0)
                {
                    await _unbilledCls.AddOrMergeIpRegistrationCharge(new AddUnbilledIpRegistrationRequest
                    {
                        ip_id = req.ip_id,
                        custid = req.custid,
                        tcode = regTcode,
                        rate = reimAmount,
                        amount = reimAmount,
                        quantity = 1
                    }, tenant_code);
                }
            }

            return rows > 0 ? "Success" : "Update failed";
        }

        // ─────────────────────────────────────────
        // CANCEL ADMISSION
        // Marks ip_registration cancelled + bed_status VACANT. No bed_transfer touch.
        // ─────────────────────────────────────────
        public async Task<string> CancelAdmission(CancelAdmissionRequest req, string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            db.Open();
            using var tx = db.BeginTransaction();

            try
            {
                var existing = await db.QueryFirstOrDefaultAsync<IpRegistrationModel>(
                    "SELECT * FROM ip_registration WHERE ip_id = @ip_id AND tenant_code = @tenant_code AND isdeleted = false FOR UPDATE",
                    new { req.ip_id, tenant_code }, tx);

                if (existing == null) { tx.Rollback(); return "IP Registration not found"; }
                if (existing.ip_status == "DISCHARGED") { tx.Rollback(); return "Cannot cancel a discharged admission"; }

                // in CancelAdmission, right before commit:
                await db.ExecuteAsync(@"
                UPDATE ip_registration
                SET ip_status = 'CANCELLED', isdeleted = true,
                notes = COALESCE(notes || ' | ', '') || @reason, updated_at = now()
                WHERE ip_id = @ip_id AND tenant_code = @tenant_code",
                    new { ip_id = req.ip_id, reason = "Cancelled: " + (req.reason ?? "No reason given"), tenant_code }, tx);

                await _unbilledCls.CloseUnbilledForIp(db, tx, existing.ip_id, tenant_code);
                await _bedStatusCls.MarkVacant(db, tx, existing.bedcode!.Value, existing.ip_id, tenant_code);

                tx.Commit();
                return "Success";

            }
            catch (Exception ex)
            {
                tx.Rollback();
                return ex.Message;
            }
        }
        // ─────────────────────────────────────────
        // RESOLVE IP REGISTRATION FEE (from test_master, same pattern as OP consultation fee)
        // ─────────────────────────────────────────
        private async Task<(int? tcode, double rate, double amount)> GetIpRegistrationFee(IDbConnection db, string tenant_code)
        {
            var test = await db.QueryFirstOrDefaultAsync(
                @"SELECT tcode, amount FROM test_master
          WHERE TRIM(tenant_code) = TRIM(@tenant_code)
          AND   deleted = false
          AND   name ILIKE 'Registration%'
          ORDER BY tcode
          LIMIT 1",
                new { tenant_code });

            if (test == null)
                return (null, 0, 0);

            int tcode = (int)test.tcode;
            double amount = test.amount != null ? (double)test.amount : 0;
            return (tcode, amount, amount);
        }
        // ─────────────────────────────────────────
        // RESOLVE IP REIMBURSEMENT FEE (from test_master)
        // ─────────────────────────────────────────
        private async Task<(int? tcode, double rate, double amount)> GetIpReimbursementFee(IDbConnection db, string tenant_code)
        {
            var test = await db.QueryFirstOrDefaultAsync(
                @"SELECT tcode, amount FROM test_master
          WHERE TRIM(tenant_code) = TRIM(@tenant_code)
          AND   deleted = false
          AND   name ILIKE 'Reimbursement%'
          ORDER BY tcode
          LIMIT 1",
                new { tenant_code });

            if (test == null)
                return (null, 0, 0);

            int tcode = (int)test.tcode;
            double amount = test.amount != null ? (double)test.amount : 0;
            return (tcode, amount, amount);
        }
        // ─────────────────────────────────────────
        // ADMITTED PATIENTS LIST — patient + bed details + unbilled + advance balance
        // ─────────────────────────────────────────
        public async Task<List<ActiveAdmissionListItem>> GetAdmittedPatientsSummary(string tenant_code)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            string sql = @"
        WITH adm AS (
            SELECT ip.*
              FROM ip_registration ip
             WHERE ip.isdeleted = false
               AND ip.ip_status = 'ADMITTED'
               AND ip.tenant_code = @tenant_code
        ),
        unb AS (
            SELECT u.ip_id, SUM(COALESCE(u.amount, 0)) AS unbilled
              FROM unbilledcharges u
             WHERE u.tenant_code = @tenant_code
               AND COALESCE(u.billedstatus, false) = false
               AND u.ip_id IN (SELECT ip_id FROM adm)
             GROUP BY u.ip_id
        ),
        adv AS (
            SELECT rm.custid,
                   COALESCE(SUM(CASE WHEN ra.requestguid IS NULL     THEN ra.receiptamount ELSE 0 END), 0)
                 - COALESCE(SUM(CASE WHEN ra.requestguid IS NOT NULL THEN ra.receiptamount ELSE 0 END), 0) AS balance
              FROM receipt_advances ra
             INNER JOIN receipt_master rm ON rm.receiptguid = ra.receiptguid
             WHERE rm.tenant_code = @tenant_code
               AND rm.receipttype = 'ADVANCE'
               AND COALESCE(rm.isdeleted, false) = false
               AND COALESCE(ra.deleted, false) = false
               AND rm.custid IN (SELECT custid FROM adm)
             GROUP BY rm.custid
        )
        SELECT
            a.ip_id, a.ip_no, a.custid,
            a.dcode, dm.name AS doctor_name,
            a.admission_type, a.admission_reason, a.admitdate, a.expected_dischargedate, a.ip_status,
            a.bedcode, bm.bedname,
            rt.name AS roomtype_name,
            wm.name AS ward_name,
            fm.name AS floor_name,
            a.isinsurancepatient, a.insurance_status,
            COALESCE(unb.unbilled, 0)::float8              AS unbilled_amount,
            GREATEST(COALESCE(adv.balance, 0), 0)::float8  AS advance_balance
        FROM adm a
        LEFT JOIN unb ON unb.ip_id = a.ip_id
        LEFT JOIN adv ON adv.custid = a.custid
        LEFT JOIN public.bed_master bm      ON bm.bedcode = a.bedcode AND bm.tenant_code = a.tenant_code
        LEFT JOIN public.roomtype_master rt ON rt.rmtcode = a.rmtcode AND rt.tenant_code = a.tenant_code
        LEFT JOIN public.ward_master wm     ON wm.wrdcode = a.wrdcode AND wm.tenant_code = a.tenant_code
        LEFT JOIN public.floor_master fm    ON fm.flrcode = a.flrcode AND fm.tenant_code = a.tenant_code
        LEFT JOIN LATERAL (
            SELECT d.name FROM doctor_master d
             WHERE d.dcode = a.dcode AND d.tenant_code = a.tenant_code LIMIT 1
        ) dm ON true
        ORDER BY a.admitdate DESC";

            var res = (await db.QueryAsync<ActiveAdmissionListItem>(sql, new { tenant_code })).ToList();
            if (res.Count == 0) return res;

            var custIds = res.Select(r => (long)r.custid).Distinct().ToArray();
            if (custIds.Length > 0)
            {
                using IDbConnection custDb = new NpgsqlConnection(_cust_conn);
                var custRows = await custDb.QueryAsync<(long custid, string? custcode, string? patient_name, string? mobile, string? gender, int? ageyears, bool? isvip)>(@"
                    SELECT c.custid::bigint, crm.custcode, c.name AS patient_name, c.mobile, c.gender, c.ageyears, c.isvip
                    FROM customer_master c
                    LEFT JOIN LATERAL (
                        SELECT r.custcode
                        FROM customer_registration_master r
                        WHERE r.custid = c.custid AND TRIM(r.tenant_code) = TRIM(@tenant_code)
                        ORDER BY r.regid LIMIT 1
                    ) crm ON true
                    WHERE c.custid = ANY(@custIds)
                      AND TRIM(c.tenant_code) = TRIM(@tenant_code)",
                    new { custIds, tenant_code });

                var custMap = custRows.ToDictionary(x => x.custid);
                foreach (var r in res)
                {
                    if (custMap.TryGetValue((long)r.custid, out var c))
                    {
                        r.custcode = c.custcode;
                        r.patient_name = c.patient_name;
                        r.mobile = c.mobile;
                        r.gender = c.gender;
                        r.ageyears = c.ageyears;
                        r.isvip = c.isvip;
                    }
                }
            }

            return res;
        }

        // ─────────────────────────────────────────
        // DISCHARGED PATIENTS LIST — bill / unbilled / advance used / refund
        // ─────────────────────────────────────────
        public async Task<DischargedAdmissionListResult> GetDischargedPatientsSummary(
            string tenant_code, DateTime? from_date, DateTime? to_date,
            string? search, int page = 1, int pagesize = 20)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);
            var p = new DynamicParameters();
            p.Add("t", tenant_code);

            string where = @"WHERE d.isdeleted = false AND d.ip_status = 'DISCHARGED' AND d.tenant_code = @t ";

            if (from_date.HasValue)
            {
                where += " AND d.dischargedate >= @from ";
                p.Add("from", from_date.Value.Date);
            }
            if (to_date.HasValue)
            {
                where += " AND d.dischargedate <= @to ";
                p.Add("to", to_date.Value.Date.AddDays(1).AddSeconds(-1));
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                using IDbConnection custDb = new NpgsqlConnection(_cust_conn);
                var matchedCustIds = (await custDb.QueryAsync<long>(@"
                    SELECT c.custid::bigint
                    FROM customer_master c
                    WHERE TRIM(c.tenant_code) = TRIM(@t)
                      AND (c.name ILIKE @s OR c.mobile ILIKE @s)",
                    new { t = tenant_code, s = $"%{search.Trim()}%" })).ToArray();

                if (matchedCustIds.Length > 0)
                {
                    where += " AND (d.ip_no ILIKE @s OR d.custid = ANY(@matchedCustIds)) ";
                    p.Add("matchedCustIds", matchedCustIds);
                }
                else
                {
                    where += " AND d.ip_no ILIKE @s ";
                }
                p.Add("s", $"%{search.Trim()}%");
            }

            string baseJoins = @"
        FROM ip_registration d";

            int total = await db.ExecuteScalarAsync<int>($"SELECT COUNT(*) {baseJoins} {where}", p);
            if (total == 0) return new DischargedAdmissionListResult();

            p.Add("lim", pagesize);
            p.Add("off", Math.Max((page - 1) * pagesize, 0));

            var rows = (await db.QueryAsync<DischargedAdmissionListItem>($@"
        SELECT
            d.ip_id, d.ip_no, d.custid,
            d.dcode, dm.name AS doctor_name,
            d.admitdate, d.dischargedate, d.discharge_type,
            d.bedcode, bm.bedname,
            rt.name AS roomtype_name,
            wm.name AS ward_name,

            COALESCE(b.bill_count, 0)                                   AS bill_count,
            COALESCE(b.bill_amount, 0)::float8                          AS bill_amount,
            COALESCE(b.paid_amount, 0)::float8                          AS paid_amount,
            GREATEST(COALESCE(b.bill_amount, 0) - COALESCE(b.paid_amount, 0), 0)::float8 AS due_amount,
            COALESCE(ub.unbilled, 0)::float8                            AS unbilled_amount,
            COALESCE(ad.deposited, 0)::float8                           AS advance_deposited,
            COALESCE(au.used, 0)::float8                                AS advance_used,
            COALESCE(ad.refunded, 0)::float8                            AS advance_refunded,
            GREATEST(COALESCE(ad.deposited, 0) - COALESCE(au.used, 0) - COALESCE(ad.refunded, 0), 0)::float8 AS advance_balance
        {baseJoins}
        LEFT JOIN public.bed_master bm      ON bm.bedcode = d.bedcode AND bm.tenant_code = d.tenant_code
        LEFT JOIN public.roomtype_master rt ON rt.rmtcode = d.rmtcode AND rt.tenant_code = d.tenant_code
        LEFT JOIN public.ward_master wm     ON wm.wrdcode = d.wrdcode AND wm.tenant_code = d.tenant_code
        LEFT JOIN LATERAL (
            SELECT x.name FROM doctor_master x
             WHERE x.dcode = d.dcode AND x.tenant_code = d.tenant_code LIMIT 1
        ) dm ON true
        -- next admission of the same patient (limits the advance deposit/refund window)
        LEFT JOIN LATERAL (
            SELECT MIN(n.admitdate) AS next_admit
              FROM ip_registration n
             WHERE n.custid = d.custid AND n.tenant_code = d.tenant_code
               AND n.isdeleted = false AND n.admitdate > d.admitdate
        ) na ON true
        -- bills of this admission
        LEFT JOIN LATERAL (
            SELECT COUNT(*) AS bill_count,
                   SUM(l.totalamount) AS bill_amount,
                   SUM(l.paidamount)  AS paid_amount
              FROM lab_request_master l
             WHERE l.ip_id = d.ip_id AND l.tenant_code = d.tenant_code
               AND COALESCE(l.isdeleted, false) = false
               AND COALESCE(l.deleted, false) = false
        ) b ON true
        -- unbilled charges
        LEFT JOIN LATERAL (
            SELECT SUM(COALESCE(u.amount, 0)) AS unbilled
              FROM unbilledcharges u
             WHERE u.ip_id = d.ip_id AND u.tenant_code = d.tenant_code
               AND COALESCE(u.billedstatus, false) = false
        ) ub ON true
        -- advance used against this admission's bills
        LEFT JOIN LATERAL (
            SELECT SUM(ra.receiptamount) AS used
              FROM receipt_advances ra
             INNER JOIN lab_request_master l ON l.requestguid = ra.requestguid
             WHERE l.ip_id = d.ip_id AND l.tenant_code = d.tenant_code
               AND COALESCE(l.isdeleted, false) = false
               AND COALESCE(l.deleted, false) = false
               AND COALESCE(ra.deleted, false) = false
        ) au ON true
        -- advance deposited / refunded during this admission window
        LEFT JOIN LATERAL (
            SELECT SUM(CASE WHEN rm.receipttype = 'ADVANCE'        THEN rm.amountpaid ELSE 0 END) AS deposited,
                   SUM(CASE WHEN rm.receipttype = 'ADVANCE_REFUND' THEN rm.amountpaid ELSE 0 END) AS refunded
              FROM receipt_master rm
             WHERE rm.custid = d.custid AND rm.tenant_code = d.tenant_code
               AND rm.receipttype IN ('ADVANCE', 'ADVANCE_REFUND')
               AND COALESCE(rm.isdeleted, false) = false
               AND rm.receiptdate >= d.admitdate
               AND (na.next_admit IS NULL OR rm.receiptdate < na.next_admit)
        ) ad ON true
        {where}
        ORDER BY d.dischargedate DESC NULLS LAST
        LIMIT @lim OFFSET @off", p)).ToList();

            if (rows.Count > 0)
            {
                var custIds = rows.Select(r => (long)r.custid).Distinct().ToArray();
                if (custIds.Length > 0)
                {
                    using IDbConnection custDb = new NpgsqlConnection(_cust_conn);
                    var custRows = await custDb.QueryAsync<(long custid, string? custcode, string? patient_name, string? mobile, string? gender)>(@"
                        SELECT c.custid::bigint, crm.custcode, c.name AS patient_name, c.mobile, c.gender
                        FROM customer_master c
                        LEFT JOIN LATERAL (
                            SELECT r.custcode
                            FROM customer_registration_master r
                            WHERE r.custid = c.custid AND TRIM(r.tenant_code) = TRIM(@t)
                            ORDER BY r.regid LIMIT 1
                        ) crm ON true
                        WHERE c.custid = ANY(@custIds)
                          AND TRIM(c.tenant_code) = TRIM(@t)",
                        new { custIds, t = tenant_code });

                    var custMap = custRows.ToDictionary(x => x.custid);
                    foreach (var r in rows)
                    {
                        if (custMap.TryGetValue((long)r.custid, out var c))
                        {
                            r.custcode = c.custcode;
                            r.patient_name = c.patient_name;
                            r.mobile = c.mobile;
                            r.gender = c.gender;
                        }
                    }
                }
            }

            return new DischargedAdmissionListResult { data = rows, totalCount = total };
        }

        public async Task<object> GetSummary(
            string tenant_code,
            string? summary_year = null,
            string? summary_period = null,
            int? dcode = null,
            DateTime? from_date = null,
            DateTime? to_date = null)
        {
            using IDbConnection db = new NpgsqlConnection(_db_conn);

            DateTime? rangeFrom = from_date?.Date;
            DateTime? rangeToExcl = to_date?.Date.AddDays(1);

            if (!rangeFrom.HasValue && !rangeToExcl.HasValue)
            {
                string yr = (summary_year ?? string.Empty).Trim().Replace("–", "-");
                if (!string.IsNullOrEmpty(yr))
                {
                    var parts = yr.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (parts.Length == 2 && int.TryParse(parts[0], out int startYear))
                    {
                        rangeFrom = new DateTime(startYear, 4, 1);
                        rangeToExcl = new DateTime(startYear + 1, 4, 1);
                    }
                    else if (parts.Length == 1 && int.TryParse(parts[0], out int calYear))
                    {
                        rangeFrom = new DateTime(calYear, 1, 1);
                        rangeToExcl = new DateTime(calYear + 1, 1, 1);
                    }
                }

                if (!rangeFrom.HasValue)
                {
                    DateTime istToday = DateTime.UtcNow.AddHours(5.5).Date;
                    int fyStart = istToday.Month >= 4 ? istToday.Year : istToday.Year - 1;
                    rangeFrom = new DateTime(fyStart, 4, 1);
                    rangeToExcl = new DateTime(fyStart + 1, 4, 1);
                    if (string.IsNullOrWhiteSpace(summary_year))
                        summary_year = $"{fyStart}-{(fyStart + 1) % 100:D2}";
                }
            }

            string periodNorm = (summary_period ?? "MONTH").Trim().ToUpperInvariant();
            string truncUnit;
            string labelExpr;

            if (periodNorm.Contains("DAY"))
            {
                periodNorm = "DAY";
                truncUnit = "day";
                labelExpr = "TO_CHAR(DATE_TRUNC('day', i.admitdate), 'DD Mon YYYY')";
            }
            else if (periodNorm.Contains("WEEK"))
            {
                periodNorm = "WEEK";
                truncUnit = "week";
                labelExpr = "TO_CHAR(DATE_TRUNC('week', i.admitdate), 'IYYY-\"W\"IW')";
            }
            else if (periodNorm.Contains("QUARTER"))
            {
                periodNorm = "QUARTER";
                truncUnit = "quarter";
                labelExpr = "'Q' || EXTRACT(QUARTER FROM i.admitdate)::int || ' ' || EXTRACT(YEAR FROM i.admitdate)::int";
            }
            else if (periodNorm.Contains("YEAR"))
            {
                periodNorm = "YEAR";
                truncUnit = "year";
                labelExpr = "TO_CHAR(DATE_TRUNC('year', i.admitdate), 'YYYY')";
            }
            else
            {
                periodNorm = "MONTH";
                truncUnit = "month";
                labelExpr = "TO_CHAR(DATE_TRUNC('month', i.admitdate), 'Mon YYYY')";
            }

            int? doctorFilter = dcode.HasValue && dcode.Value > 0 ? dcode : null;

            var p = new DynamicParameters();
            p.Add("tenant_code", tenant_code);
            p.Add("dcode", doctorFilter);
            p.Add("from_date", rangeFrom);
            p.Add("to_date", rangeToExcl);

            string where = @"
                WHERE i.isdeleted = false
                  AND i.tenant_code = @tenant_code
                  AND (@dcode::int IS NULL OR i.dcode = @dcode::int)
                  AND (@from_date::timestamp IS NULL OR i.admitdate >= @from_date::timestamp)
                  AND (@to_date::timestamp   IS NULL OR i.admitdate <  @to_date::timestamp)";

            var totals = await db.QueryFirstAsync<dynamic>($@"
                SELECT
                    COUNT(*)::int AS total_admissions,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.ip_status, '')) = 'ADMITTED')::int AS admitted_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.ip_status, '')) = 'DISCHARGED')::int AS discharged_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.ip_status, '')) = 'CANCELLED')::int AS cancelled_count,
                    COUNT(*) FILTER (WHERE COALESCE(i.isinsurancepatient, false) = true)::int AS insurance_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.admission_type, '')) = 'PLANNED')::int AS planned_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.admission_type, '')) = 'EMERGENCY')::int AS emergency_count
                FROM ip_registration i
                {where};", p);

            var periodSummary = (await db.QueryAsync<dynamic>($@"
                SELECT
                    DATE_TRUNC('{truncUnit}', i.admitdate) AS period_start,
                    {labelExpr} AS period_label,
                    COUNT(*)::int AS total_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.ip_status, '')) = 'ADMITTED')::int AS admitted_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.ip_status, '')) = 'DISCHARGED')::int AS discharged_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.ip_status, '')) = 'CANCELLED')::int AS cancelled_count,
                    COUNT(*) FILTER (WHERE COALESCE(i.isinsurancepatient, false) = true)::int AS insurance_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.admission_type, '')) = 'PLANNED')::int AS planned_count,
                    COUNT(*) FILTER (WHERE UPPER(COALESCE(i.admission_type, '')) = 'EMERGENCY')::int AS emergency_count
                FROM ip_registration i
                {where}
                GROUP BY DATE_TRUNC('{truncUnit}', i.admitdate), {labelExpr}
                ORDER BY DATE_TRUNC('{truncUnit}', i.admitdate) ASC;", p)).ToList();

            var admissionTypeBreakdown = (await db.QueryAsync<dynamic>($@"
                SELECT
                    COALESCE(NULLIF(UPPER(TRIM(i.admission_type)), ''), 'UNKNOWN') AS admission_type,
                    COUNT(*)::int AS count
                FROM ip_registration i
                {where}
                GROUP BY COALESCE(NULLIF(UPPER(TRIM(i.admission_type)), ''), 'UNKNOWN')
                ORDER BY count DESC;", p)).ToList();

            return new
            {
                summary_year,
                summary_period = periodNorm,
                from_date = rangeFrom?.ToString("yyyy-MM-dd"),
                to_date = rangeToExcl?.AddDays(-1).ToString("yyyy-MM-dd"),
                dcode = doctorFilter,
                totals,
                admission_type_breakdown = admissionTypeBreakdown,
                period_summary = periodSummary
            };
        }
    }
}