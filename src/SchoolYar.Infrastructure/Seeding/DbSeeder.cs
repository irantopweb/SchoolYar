using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;

namespace SchoolYar.Infrastructure.Seeding;

/// <summary>
/// Seed idempotent: با بررسی وجود رکورد از تکرار جلوگیری می‌کند (بند 03.17).
/// رمزهای demo از پیکربندی خوانده می‌شوند؛ در نبود آن‌ها رمز تصادفی تولید و
/// فقط یک‌بار در لاگ سرور چاپ می‌شود (بند 20.06 — رمز پیش‌فرض ثابت در Repository نیست).
/// </summary>
public class DbSeeder(
    SchoolYarDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IConfiguration configuration,
    ILogger<DbSeeder> logger)
{
    public async Task SeedAsync()
    {
        await SeedRolesAsync();
        await SeedRolePermissionsAsync();
        var school = await SeedSchoolAsync();
        await SeedAcademicYearAsync(school);
        await SeedUsersAndStaffAsync(school);
        await SeedClassroomsAndStudentsAsync(school);
        // پروفایل واقع‌گرایانه (فقط additive): معلمان و ساعات هفتگی دروس پیش از شبکه هفتگی اعمال شوند
        if (string.Equals(configuration["Seeding:Profile"], "Realistic", StringComparison.OrdinalIgnoreCase))
            await SeedRealisticProfileAsync(school);
        await SeedAttendanceAsync(school);
        await SeedFinanceAsync(school);
        await SeedGradingAsync(school);
        await SeedTimetableAsync(school);
        await SeedSmartPlanningInputsAsync(school);
        await SeedPhase2Async(school);
        await SeedPortalAccountsAsync(school);
        await SeedAdmissionsAsync(school);
        await SeedMessagesAsync(school);
    }

    private async Task SeedRolesAsync()
    {
        foreach (var role in AppRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole<Guid>(role) { Name = role });
        }
    }

    private async Task SeedRolePermissionsAsync()
    {
        // Additive seeding: insert only the (Role, Permission) pairs that are missing, so that
        // permissions added in later phases reach existing databases without duplicating old rows.
        var existing = await db.RolePermissions.IgnoreQueryFilters()
            .Select(rp => new { rp.Role, rp.Permission })
            .ToListAsync();
        var seen = existing.Select(x => $"{x.Role}|{x.Permission}").ToHashSet(StringComparer.OrdinalIgnoreCase);

        var toAdd = new List<RolePermission>();
        foreach (var (role, permissions) in Permissions.DefaultRolePermissions)
            foreach (var permission in permissions)
                if (seen.Add($"{role}|{permission}")) // Add==true ⇔ not present yet
                    toAdd.Add(new RolePermission { Role = role, Permission = permission });

        if (toAdd.Count > 0)
        {
            db.RolePermissions.AddRange(toAdd);
            await db.SaveChangesAsync();
        }
    }

    private async Task<School> SeedSchoolAsync()
    {
        var school = await db.Schools.IgnoreQueryFilters().FirstOrDefaultAsync();
        if (school is not null) return school;

        school = new School
        {
            SchoolId = Guid.NewGuid(),
            Name = "مدرسه نمونه هوشمند",
            ShortName = "نمونه",
            Type = SchoolType.Private,
            EducationLevels = "All",
            Address = "تهران، خیابان ولیعصر، کوچه بهار، پلاک ۳",
            Phone = "021-88776655",
            Email = "info@demo-school.example",
            PrincipalName = "سرکار خانم فاطمه کریمی",
            IsActive = true,
            Currency = "ریال",
            TimeZoneId = "Asia/Tehran",
        };
        db.Schools.Add(school);
        await db.SaveChangesAsync();
        return school;
    }

    private async Task<AcademicYear> SeedAcademicYearAsync(School school)
    {
        var years = await db.AcademicYears.IgnoreQueryFilters()
            .Where(y => y.SchoolId == school.SchoolId)
            .OrderBy(y => y.StartJalaliYear)
            .ToListAsync();

        // سال تحصیلی منطبق با تاریخ جاری (قرارداد دادهٔ موجود: از ۱ شهریور سال Y تا ۳۱ مرداد سال Y+۱)
        var todayUtc = DateTime.UtcNow;
        var pc = new System.Globalization.PersianCalendar();
        var todayJalaliYear = pc.GetYear(PersianDateHelper.TodayInTimeZone());
        var todayJalaliMonth = pc.GetMonth(PersianDateHelper.TodayInTimeZone());
        int startYear = todayJalaliMonth >= 6 ? todayJalaliYear : todayJalaliYear - 1;

        // خودترمیمی: ردیف‌هایی که با باگ نسخهٔ قبل، سال شمسی به‌جای میلادی ذخیره شده‌اند
        // (امضای خراب: سال ذخیره‌شده خارج از ۱۹۰۰–۲۱۰۰) — اصلاح در جا، بدون حذف ردیف
        var datesChanged = false;
        foreach (var y in years.Where(y =>
            y.StartDate.Year is < 1900 or > 2100 || y.EndDate.Year is < 1900 or > 2100))
        {
            y.StartDate = DateTime.SpecifyKind(pc.ToDateTime(y.StartJalaliYear, 6, 1, 0, 0, 0, 0), DateTimeKind.Utc);
            y.EndDate = DateTime.SpecifyKind(pc.ToDateTime(y.StartJalaliYear + 1, 5, 31, 0, 0, 0, 0), DateTimeKind.Utc);
            datesChanged = true;
            logger.LogWarning("تاریخ‌های سال تحصیلی «{Title}» اصلاح شد (باگ ذخیرهٔ سال شمسی به‌جای میلادی در نسخهٔ قبل).", y.Title);
        }
        if (datesChanged) await db.SaveChangesAsync();

        var covering = years.FirstOrDefault(y => y.StartDate <= todayUtc && y.EndDate >= todayUtc);
        if (covering is not null)
        {
            // اصلاحی (غیرمخرب): سال فعال منقضی‌شده و ناسازگار با تاریخ جاری → به سال فراگیر منتقل می‌شود
            var active = years.FirstOrDefault(y => y.IsCurrent);
            if (active is not null && active.Id != covering.Id &&
                (active.EndDate < todayUtc || active.StartDate > todayUtc))
            {
                using var tx = await db.Database.BeginTransactionAsync();
                await db.AcademicYears.Where(y => y.SchoolId == school.SchoolId && y.IsCurrent && y.Id != covering.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(y => y.IsCurrent, false));
                covering.IsCurrent = true;
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                logger.LogWarning("سال تحصیلی فعال «{Old}» با تاریخ جاری سازگار نبود؛ به «{New}» اصلاح شد.",
                    active.Title, covering.Title);
            }
            return covering;
        }

        // افزایشی: سال تحصیلی منطبق با تاریخ جاری وجود ندارد → ایجاد می‌شود (دادهٔ موجود حذف نمی‌شود)
        // گارد ضدتکرار: اگر ردیفی با همین سال شروع هست (مثلاً خرابِ خودترمیم‌شده)، همان ردیف برگردانده می‌شود
        var sameYear = years.FirstOrDefault(y => y.StartJalaliYear == startYear);
        if (sameYear is not null) return sameYear;
        // قرارداد موجود: تاریخ میلادی روزِ شمسی، با ۰۰:۰۰ UTC (هم‌راستا با ردیف‌های قبلی)
        var startUtc = DateTime.SpecifyKind(pc.ToDateTime(startYear, 6, 1, 0, 0, 0, 0), DateTimeKind.Utc);
        var endUtc = DateTime.SpecifyKind(pc.ToDateTime(startYear + 1, 5, 31, 0, 0, 0, 0), DateTimeKind.Utc);
        var year = new AcademicYear
        {
            SchoolId = school.SchoolId,
            Title = ToFaDigits($"{startYear}-{startYear + 1}"),
            StartJalaliYear = startYear,
            StartDate = startUtc,
            EndDate = endUtc,
            IsCurrent = true,
        };
        using var createTx = await db.Database.BeginTransactionAsync();
        await db.AcademicYears.Where(y => y.SchoolId == school.SchoolId && y.IsCurrent)
            .ExecuteUpdateAsync(s => s.SetProperty(y => y.IsCurrent, false));
        db.AcademicYears.Add(year);
        await db.SaveChangesAsync();
        await createTx.CommitAsync();
        logger.LogInformation("سال تحصیلی «{Title}» ({Start:yyyy-MM-dd} تا {End:yyyy-MM-dd}) مطابق تاریخ جاری ایجاد و فعال شد.",
            year.Title, year.StartDate, year.EndDate);
        return year;
    }

    /// <summary>تبدیل ارقام لاتین به فارسی (برای عنوان سال تحصیلی، هم‌قالب دادهٔ موجود).</summary>
    private static string ToFaDigits(string input)
    {
        var sb = new System.Text.StringBuilder(input.Length);
        foreach (var ch in input)
            sb.Append(ch is >= '0' and <= '9' ? (char)('۰' + (ch - '0')) : ch);
        return sb.ToString();
    }

    private string ResolvePassword(string configKey)
    {
        var configured = configuration[configKey];
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var generated = GeneratePassword();
        logger.LogWarning("رمز demo برای {Key} تولید شد (فقط در این لاگ): {Password}", configKey, generated);
        return generated;
    }

    private static string GeneratePassword() =>
        $"Sy!{Guid.NewGuid():N}"[..14];

    private async Task SeedUsersAndStaffAsync(School school)
    {
        // مدیرکل پلتفرم
        await EnsureUserAsync("admin", "admin@schoolyar.local", "سینا", "رضایی",
            AppRoles.PlatformAdmin, null, ResolvePassword("Seeding:PlatformAdminPassword"));

        var staffPlan = new (string UserName, string First, string Last, string Role, StaffPosition Position, string Mobile)[]
        {
            ("schooladmin", "مهدی", "محمدی", AppRoles.SchoolAdmin, StaffPosition.Principal, "09120000001"),
            ("deputy1", "زهرا", "احمدی", AppRoles.DeputyEducation, StaffPosition.DeputyEducation, "09120000002"),
            ("teacher1", "علی", "نوری", AppRoles.Teacher, StaffPosition.Teacher, "09120000003"),
            ("teacher2", "مریم", "صادقی", AppRoles.Teacher, StaffPosition.Teacher, "09120000004"),
            ("counselor1", "حسین", "کاظمی", AppRoles.Counselor, StaffPosition.Counselor, "09120000005"),
            ("finance1", "نگار", "رحیمی", AppRoles.FinancialOfficer, StaffPosition.FinancialOfficer, "09120000006"),
        };

        var demoPassword = ResolvePassword("Seeding:DemoPassword");
        var userIds = new List<Guid>();

        foreach (var plan in staffPlan)
        {
            var user = await EnsureUserAsync(plan.UserName, $"{plan.UserName}@demo-school.example",
                plan.First, plan.Last, plan.Role, school.SchoolId, demoPassword);
            userIds.Add(user.Id);

            var exists = await db.StaffMembers.IgnoreQueryFilters().AnyAsync(s => s.UserId == user.Id && s.SchoolId == school.SchoolId);
            if (!exists)
            {
                db.StaffMembers.Add(new StaffMember
                {
                    SchoolId = school.SchoolId,
                    UserId = user.Id,
                    FirstName = plan.First,
                    LastName = plan.Last,
                    Position = plan.Position,
                    Mobile = plan.Mobile,
                    HireDate = DateTime.UtcNow.AddYears(-2),
                    IsActive = true,
                });
            }
        }

        await db.SaveChangesAsync();

        // تخصیص نقش‌ها
        foreach (var plan in staffPlan)
        {
            var user = await db.Users.FirstAsync(u => u.UserName == plan.UserName);
            var assignment = await db.UserSchoolRoles.IgnoreQueryFilters()
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.UserId == user.Id && r.SchoolId == school.SchoolId && r.Role == plan.Role);
            if (assignment is null)
            {
                db.UserSchoolRoles.Add(new UserSchoolRole
                {
                    SchoolId = school.SchoolId,
                    UserId = user.Id,
                    Role = plan.Role,
                    IsActive = true,
                });
            }
        }
        await db.SaveChangesAsync();

        // آموزش‌دهندگان مسئول کلاس
        var teacherIds = userIds.Skip(2).Take(2).ToList();
        var classrooms = await db.Classrooms.IgnoreQueryFilters().Where(c => c.SchoolId == school.SchoolId).ToListAsync();
        foreach (var (classroom, index) in classrooms.Select((c, i) => (c, i)))
        {
            if (classroom.TeacherUserId is null)
            {
                classroom.TeacherUserId = teacherIds[index % teacherIds.Count];
            }
        }
        await db.SaveChangesAsync();
    }

    private async Task<ApplicationUser> EnsureUserAsync(
        string userName, string email, string firstName, string lastName,
        string role, Guid? schoolId, string password)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == userName);
        if (user is not null) return user;

        user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            EmailConfirmed = true,
            FirstName = firstName,
            LastName = lastName,
            PhoneNumber = null,
            IsActiveAccount = true,
            ActiveRole = role,
        };
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException("خطا در ساخت کاربر demo: " + string.Join("؛ ", result.Errors.Select(e => e.Description)));

        await userManager.AddToRoleAsync(user, role);
        return user;
    }

    private async Task SeedClassroomsAndStudentsAsync(School school)
    {
        var year = await db.AcademicYears.IgnoreQueryFilters().FirstAsync(y => y.SchoolId == school.SchoolId);
        if (await db.Classrooms.IgnoreQueryFilters().AnyAsync(c => c.SchoolId == school.SchoolId)) return;

        var gradeNames = new Dictionary<int, string>
        {
            [7] = "هفتم", [8] = "هشتم", [9] = "نهم",
        };
        var sections = new[] { "الف", "ب" };
        var classrooms = new List<Classroom>();
        foreach (var grade in gradeNames.Keys)
            foreach (var section in sections)
            {
                var classroom = new Classroom
                {
                    SchoolId = school.SchoolId,
                    AcademicYearId = year.Id,
                    Name = $"{gradeNames[grade]} {section}",
                    GradeLevel = grade,
                    Capacity = 30,
                    IsActive = true,
                };
                classrooms.Add(classroom);
                db.Classrooms.Add(classroom);
            }
        await db.SaveChangesAsync();

        // والدین و دانش‌آموزان ساختگی
        var firstNames = new[] { "آرش", "بهار", "پریسا", "تینا", "حمید", "حدیثه", "سارا", "سهیل", "فراغ", "النا", "یاسمن", "کیان", "لنا", "مبینا", "نوید", "هانیه" };
        var lastNames = new[] { "احمدی", "بابایی", "چمرانی", "دقیقی", "زرین‌کوب", "رضوی", "سمیعی", "طاهری", "قاسمی", "فرمانده", "گرمسرانی", "هاشمی", "یوسفی", "جانماندی", "خادمی", "لطفی" };
        var rng = new Random(1404);
        var fileCounter = 1000;

        foreach (var classroom in classrooms)
        {
            var studentCount = 4 + rng.Next(0, 3); // ۴ تا ۶ دانش‌آموز در هر کلاس
            for (var i = 0; i < studentCount; i++)
            {
                var first = firstNames[rng.Next(firstNames.Length)];
                var last = lastNames[rng.Next(lastNames.Length)];
                var gender = rng.Next(2) == 0 ? Gender.Male : Gender.Female;
                var birthYear = 2026 - classroom.GradeLevel - 6; // سن تقریبی مناسب پایه

                var guardian = new Guardian
                {
                    SchoolId = school.SchoolId,
                    FirstName = rng.Next(2) == 0 ? "علی" : "زهرا",
                    LastName = last,
                    Mobile = $"0912{rng.Next(1000000, 9999999)}",
                    Occupation = new[] { "مهندس", "پزشک", "وکیل", "معلم", "بازرگان", "کارمند" }[rng.Next(6)],
                    IsActive = true,
                };
                db.Guardians.Add(guardian);

                var student = new Student
                {
                    SchoolId = school.SchoolId,
                    FileNumber = $"S{++fileCounter}",
                    FirstName = first,
                    LastName = last,
                    NationalId = $"4{(rng.Next(0, 9))}{rng.Next(100000000):D8}"[..10],
                    BirthDate = new DateTime(birthYear, 1 + rng.Next(1, 12), 1 + rng.Next(1, 28), 0, 0, 0, DateTimeKind.Utc),
                    Gender = gender,
                    BirthPlace = "تهران",
                    Status = StudentStatus.Active,
                    AcademicYearId = year.Id,
                    ClassroomId = classroom.Id,
                };
                db.Students.Add(student);
                await db.SaveChangesAsync();

                db.StudentGuardians.Add(new StudentGuardian
                {
                    SchoolId = school.SchoolId,
                    StudentId = student.Id,
                    GuardianId = guardian.Id,
                    Relationship = rng.Next(2) == 0 ? GuardianRelationship.Father : GuardianRelationship.Mother,
                    IsPrimary = true,
                });
            }
        }
        await db.SaveChangesAsync();
    }

    private async Task SeedAdmissionsAsync(School school)
    {
        var year = await db.AcademicYears.IgnoreQueryFilters().FirstAsync(y => y.SchoolId == school.SchoolId);
        if (await db.AdmissionRequests.IgnoreQueryFilters().AnyAsync(a => a.SchoolId == school.SchoolId)) return;

        var plans = new (string First, string Last, int Grade, AdmissionStatus Status, string Mobile)[]
        {
            ("دینا", "شعبانی", 7, AdmissionStatus.Draft, "09121110001"),
            ("آراد", "موسوی", 7, AdmissionStatus.Submitted, "09121110002"),
            ("نیلوفر", "شریفی", 8, AdmissionStatus.UnderReview, "09121110003"),
            ("برتر", "نژادی", 8, AdmissionStatus.DocumentsVerified, "09121110004"),
            ("ایسا", "کامیاب", 9, AdmissionStatus.Approved, "09121110005"),
        };

        foreach (var plan in plans)
        {
            db.AdmissionRequests.Add(new AdmissionRequest
            {
                SchoolId = school.SchoolId,
                AcademicYearId = year.Id,
                ApplicantFirstName = plan.First,
                ApplicantLastName = plan.Last,
                NationalId = $"407{Random.Shared.Next(1000000, 9999999)}",
                BirthDate = new DateTime(2026 - plan.Grade - 6, 5, 10, 0, 0, 0, DateTimeKind.Utc),
                Gender = Random.Shared.Next(2) == 0 ? Gender.Male : Gender.Female,
                GuardianRelationship = GuardianRelationship.Father,
                GuardianFullName = $"والد {plan.First} {plan.Last}",
                GuardianMobile = plan.Mobile,
                DesiredGrade = plan.Grade,
                Status = plan.Status,
                StatusChangedAt = DateTime.UtcNow.AddDays(-rngDays(plan.Status)),
                RejectionReason = plan.Status == AdmissionStatus.Rejected ? "ظرفیت تکمیل است." : null,
            });
        }
        await db.SaveChangesAsync();
    }

    private static int rngDays(AdmissionStatus status) => status switch
    {
        AdmissionStatus.Draft => 1,
        AdmissionStatus.Submitted => 3,
        AdmissionStatus.UnderReview => 5,
        AdmissionStatus.DocumentsVerified => 7,
        AdmissionStatus.Approved => 10,
        _ => 2,
    };

    private async Task SeedMessagesAsync(School school)
    {
        if (await db.Messages.IgnoreQueryFilters().AnyAsync()) return;
        var admin = await db.Users.FirstOrDefaultAsync(u => u.UserName == "schooladmin");
        if (admin is null) return;

        db.Messages.Add(new AppMessage
        {
            SchoolId = school.SchoolId,
            RecipientUserId = admin.Id,
            Type = MessageType.Task,
            Title = "درخواست‌های پذیرش در انتظار بررسی",
            Body = "چند درخواست ثبت‌نام جدید در صف بررسی قرار دارد. لطفاً از بخش «پذیرش و ثبت‌نام» بررسی فرمایید.",
            LinkUrl = "/Admissions",
            CreatedAt = DateTime.UtcNow.AddHours(-3),
            DedupeKey = $"seed-welcome-{admin.Id}",
        });
        await db.SaveChangesAsync();
    }

    // ---------- حضور و غیاب (۱۲ روز اخیر، بدون جمعه) ----------
    private async Task SeedAttendanceAsync(School school)
    {
        if (await db.AttendanceRecords.IgnoreQueryFilters().AnyAsync(a => a.SchoolId == school.SchoolId)) return;
        var students = await db.Students.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId && s.Status == StudentStatus.Active && s.ClassroomId != null)
            .Select(s => new { s.Id, s.ClassroomId }).ToListAsync();
        if (students.Count == 0) return;

        var today = PersianDateHelper.TodayInTimeZone();
        var rng = new Random(1404);
        var records = new List<AttendanceRecord>();
        for (var offset = 11; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            if (day.DayOfWeek == DayOfWeek.Friday) continue;
            foreach (var st in students)
            {
                var r = rng.Next(100);
                var status = r < 80 ? AttendanceStatus.Present
                    : r < 90 ? AttendanceStatus.Late
                    : r < 97 ? AttendanceStatus.Absent
                    : AttendanceStatus.Excused;
                records.Add(new AttendanceRecord
                {
                    SchoolId = school.SchoolId,
                    StudentId = st.Id,
                    ClassroomId = st.ClassroomId!.Value,
                    Date = day,
                    Status = status,
                    RecordedAt = DateTime.UtcNow,
                });
            }
        }
        db.AttendanceRecords.AddRange(records);
        await db.SaveChangesAsync();
    }

    // ---------- شهریه، اقساط، پرداخت‌ها و هزینه‌ها ----------
    private async Task SeedFinanceAsync(School school)
    {
        if (await db.TuitionInvoices.IgnoreQueryFilters().AnyAsync(i => i.SchoolId == school.SchoolId)) return;
        var year = await db.AcademicYears.IgnoreQueryFilters().FirstAsync(y => y.SchoolId == school.SchoolId);
        var students = await db.Students.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId && s.Status == StudentStatus.Active && s.Classroom != null)
            .Select(s => new { s.Id, Grade = s.Classroom!.GradeLevel }).ToListAsync();
        var rng = new Random(1405);
        var today = PersianDateHelper.TodayInTimeZone();

        foreach (var st in students)
        {
            var total = 50_000_000m + st.Grade * 5_000_000m;
            var count = rng.Next(2, 5);
            var firstDue = today.AddDays(-rng.Next(5, 25));
            var invoice = new TuitionInvoice
            {
                SchoolId = school.SchoolId,
                StudentId = st.Id,
                AcademicYearId = year.Id,
                TotalAmount = total,
                InstallmentCount = count,
                Description = "شهریه سالانه",
                Status = InvoiceStatus.Issued,
                IssuedAt = DateTime.UtcNow.AddDays(-30),
            };
            db.TuitionInvoices.Add(invoice);
            await db.SaveChangesAsync();

            var split = FinanceRules.SplitInstallments(total, count, firstDue);
            foreach (var (seq, amount, due) in split)
                db.Installments.Add(new Installment { SchoolId = school.SchoolId, InvoiceId = invoice.Id, Sequence = seq, Amount = amount, DueDate = due, Status = InstallmentStatus.Pending });
            await db.SaveChangesAsync();

            if (rng.Next(5) < 2) // حدود ۴۰٪ دانش‌آموزان قسط اول را پرداخته‌اند
            {
                var payment = new Payment
                {
                    SchoolId = school.SchoolId,
                    InvoiceId = invoice.Id,
                    Amount = split[0].Amount,
                    PaidAt = today.AddDays(-rng.Next(1, 8)),
                    Method = PaymentMethod.BankTransfer,
                    Reference = $"TRX{rng.Next(100000, 999999)}",
                };
                db.Payments.Add(payment);
                await db.SaveChangesAsync();
                var firstInst = await db.Installments.IgnoreQueryFilters().FirstAsync(x => x.InvoiceId == invoice.Id && x.Sequence == 1);
                firstInst.Status = InstallmentStatus.Paid;
                firstInst.PaidAt = payment.PaidAt;
                firstInst.SettledByPaymentId = payment.Id;
                invoice.Status = InvoiceStatus.PartiallyPaid;
                await db.SaveChangesAsync();
            }
        }

        var expenses = new (string Title, ExpenseCategory Cat, decimal Amount, ExpenseStatus Status, int DaysAgo)[]
        {
            ("تعمیر سیستم گرمایشی", ExpenseCategory.Maintenance, 8_500_000m, ExpenseStatus.PendingApproval, 1),
            ("قبض برق و آب", ExpenseCategory.Utilities, 3_200_000m, ExpenseStatus.Approved, 5),
            ("خرید لوازم‌التحریر", ExpenseCategory.Supplies, 2_800_000m, ExpenseStatus.Paid, 12),
            ("هزینه سرویس مدرسه", ExpenseCategory.Transportation, 15_000_000m, ExpenseStatus.Approved, 3),
            ("بوفه و میان‌وعده", ExpenseCategory.Cultural, 1_500_000m, ExpenseStatus.PendingApproval, 0),
        };
        foreach (var e in expenses)
            db.Expenses.Add(new Expense
            {
                SchoolId = school.SchoolId,
                Category = e.Cat,
                Title = e.Title,
                Amount = e.Amount,
                Date = today.AddDays(-e.DaysAgo),
                Status = e.Status,
                ApprovedAt = e.Status != ExpenseStatus.PendingApproval ? DateTime.UtcNow.AddDays(-e.DaysAgo) : null,
                PaidAt = e.Status == ExpenseStatus.Paid ? DateTime.UtcNow.AddDays(-e.DaysAgo) : null,
            });
        await db.SaveChangesAsync();
    }

    // ---------- آزمون‌ها و نمرات ----------
    private async Task SeedGradingAsync(School school)
    {
        // Additive: per class, only create the subjects that are missing (no global guard),
        // so existing databases also receive richer report-card data on the next startup.
        var year = await db.AcademicYears.IgnoreQueryFilters().FirstAsync(y => y.SchoolId == school.SchoolId);
        var classrooms = await db.Classrooms.IgnoreQueryFilters()
            .Where(c => c.SchoolId == school.SchoolId && c.IsActive)
            .Select(c => new { c.Id, c.Name }).ToListAsync();
        var rng = new Random(1406);
        var today = PersianDateHelper.TodayInTimeZone();
        var subjects = new[] { "ریاضی", "علوم", "فارسی", "عربی", "انگلیسی", "قرآن", "هنر", "ورزش" };

        foreach (var cl in classrooms)
        {
            var students = await db.Students.IgnoreQueryFilters()
                .Where(s => s.SchoolId == school.SchoolId && s.Status == StudentStatus.Active && s.ClassroomId == cl.Id)
                .Select(s => s.Id).ToListAsync();
            if (students.Count == 0) continue;

            var existingSubjects = await db.Exams.IgnoreQueryFilters()
                .Where(e => e.SchoolId == school.SchoolId && e.ClassroomId == cl.Id)
                .Select(e => e.Subject).ToListAsync();
            var created = existingSubjects.Count;

            foreach (var subject in subjects)
            {
                if (created >= 5) break;
                if (existingSubjects.Contains(subject)) continue;

                var exam = new Exam
                {
                    SchoolId = school.SchoolId,
                    ClassroomId = cl.Id,
                    AcademicYearId = year.Id,
                    Title = $"ارزشیابی {subject}",
                    Subject = subject,
                    Type = ExamType.Continuous,
                    Date = today.AddDays(-rng.Next(3, 20)),
                    MaxScore = 20m,
                };
                db.Exams.Add(exam);
                await db.SaveChangesAsync();

                foreach (var sid in students)
                {
                    var score = Math.Min(20m, Math.Round(8m + rng.Next(0, 130) / 10m, 1));
                    db.Scores.Add(new Score
                    {
                        SchoolId = school.SchoolId,
                        ExamId = exam.Id,
                        StudentId = sid,
                        ScoreValue = score,
                    });
                }
                await db.SaveChangesAsync();
                created++;
            }
        }
    }

    // ساعات هفتگی دروس در پروفایل واقع‌گرایانه (جایگزین ۴ ساعت یکدست)
    private static readonly Dictionary<string, int> RealisticWeeklyHours = new()
    {
        ["ریاضی"] = 5, ["فارسی"] = 5, ["علوم"] = 4, ["انگلیسی"] = 4,
        ["عربی"] = 3, ["قرآن"] = 2, ["ورزش"] = 2, ["هنر"] = 1,
    };

    // هفتهٔ تحصیلی ایران: شنبه(0) تا پنجشنبه(5) — جمعه(6) تعطیل است
    private static readonly int[] SchoolDays = { 0, 1, 2, 3, 4, 5 };

    private async Task SeedTimetableAsync(School school)
    {
        // Additive: دروس فقط در صورت مفقود بودن ساخته می‌شوند و شبکه هفتگی هر کلاس
        // فقط اگر خالی است؛ بنابراین پایگاه‌داده‌های موجود هم در startup بعدی برنامه می‌گیرند.
        var subjectNames = new[] { "ریاضی", "علوم", "فارسی", "عربی", "انگلیسی", "قرآن", "هنر", "ورزش" };
        var subjects = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId).ToListAsync();
        foreach (var name in subjectNames)
        {
            if (subjects.Any(s => s.Name == name)) continue;
            var sub = new Subject
            {
                SchoolId = school.SchoolId,
                Name = name,
                WeeklyHours = RealisticWeeklyHours.TryGetValue(name, out var h) ? h : 4,
                IsActive = true,
            };
            db.Subjects.Add(sub);
            subjects.Add(sub);
        }
        await db.SaveChangesAsync();

        // فقط آموزش‌دهندگان (نه همهٔ کارکنان!) — تخصیص واقع‌گرایانهٔ زنگ تدریس
        var teachers = await db.StaffMembers.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId && s.IsActive && s.Position == StaffPosition.Teacher)
            .Select(s => s.Id).ToListAsync();
        if (teachers.Count == 0)
            teachers = await db.StaffMembers.IgnoreQueryFilters()
                .Where(s => s.SchoolId == school.SchoolId && s.IsActive)
                .Select(s => s.Id).ToListAsync();
        if (teachers.Count == 0) return;

        var classrooms = await db.Classrooms.IgnoreQueryFilters()
            .Where(c => c.SchoolId == school.SchoolId && c.IsActive)
            .Select(c => new { c.Id }).ToListAsync();

        var specialty = BuildSubjectSpecialties(teachers);
        // اشغال‌شده‌های (روز،زنگ،معلم) — تداخل آموزش‌دهندهٔ همزمان در دو کلاس رخ ندهد
        var occupied = new HashSet<(int Day, int Period, Guid Teacher)>();

        int ci = 0;
        foreach (var cl in classrooms)
        {
            var hasSlots = await db.ScheduleSlots.IgnoreQueryFilters()
                .AnyAsync(s => s.SchoolId == school.SchoolId && s.ClassroomId == cl.Id);
            if (hasSlots) continue;

            var rng = new Random(1404 + ci);
            foreach (var (day, period, subject) in BuildRealisticWeekGrid(subjects, rng))
            {
                var teacher = PickTeacher(teachers, specialty, subject, day, period, occupied, rng);
                if (teacher is null) continue; // معلم آزاد نیست → زنگ آزاد می‌ماند
                db.ScheduleSlots.Add(new ScheduleSlot
                {
                    SchoolId = school.SchoolId,
                    ClassroomId = cl.Id,
                    SubjectId = subject.Id,
                    TeacherStaffId = teacher.Value,
                    DayOfWeek = day,
                    PeriodIndex = period,
                });
                occupied.Add((day, period, teacher.Value));
            }
            ci++;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// ساخت شبکه هفتگی هر کلاس بر مبنای ساعات هفتگی دروس: حداکثر یک زنگ از هر درس
    /// در روز، حداکثر ۶ زنگ در روز؛ مابقی زنگ‌ها آزاد می‌مانند (واقع‌گرایی).
    /// خروجی با seed ثابت، قطعی است.
    /// </summary>
    private static List<(int Day, int Period, Subject Subject)> BuildRealisticWeekGrid(List<Subject> subjects, Random rng)
    {
        const int MaxDayPeriods = 6;
        var byId = subjects.Where(s => s.IsActive).ToDictionary(s => s.Id);
        var remaining = new Dictionary<Guid, int>();
        foreach (var sub in byId.Values)
            remaining[sub.Id] = RealisticWeeklyHours.TryGetValue(sub.Name, out var h) ? h : Math.Min(sub.WeeklyHours, MaxDayPeriods);

        var placed = new List<(int, int, Subject)>();
        foreach (var day in SchoolDays)
        {
            var usedToday = new HashSet<Guid>();
            var period = 1;
            foreach (var sub in byId.Values.OrderBy(_ => rng.Next()))
            {
                if (period > MaxDayPeriods) break;
                if (remaining[sub.Id] <= 0 || usedToday.Contains(sub.Id)) continue;
                placed.Add((day, period, sub));
                usedToday.Add(sub.Id);
                remaining[sub.Id]--;
                period++;
            }
        }
        return placed;
    }
    /// <summary>نقشهٔ تخصص درس→معلمان بر مبنای ترتیب فهرست معلمان (ترجیح نرم).</summary>
    private static Dictionary<string, List<Guid>> BuildSubjectSpecialties(List<Guid> teacherIds)
    {
        var plans = new (string Subject, int[] TeacherSlots)[]
        {
            ("ریاضی", new[] { 0, 5 }),
            ("علوم", new[] { 0, 5 }),
            ("فارسی", new[] { 1, 2 }),
            ("عربی", new[] { 1 }),
            ("انگلیسی", new[] { 2, 3 }),
            ("قرآن", new[] { 3, 1 }),
            ("هنر", new[] { 4, 3 }),
            ("ورزش", new[] { 4 }),
        };
        var map = new Dictionary<string, List<Guid>>();
        foreach (var (subjectName, slots) in plans)
            map[subjectName] = slots.Where(i => i >= 0 && i < teacherIds.Count).Select(i => teacherIds[i]).ToList();
        return map;
    }

    /// <summary>انتخاب معلم: ابتدا متخصصین درس (آزاد در آن روز/زنگ)، در نبود آن‌ها هر معلم آزاد.</summary>
    private static Guid? PickTeacher(
        List<Guid> teachers, Dictionary<string, List<Guid>> specialty,
        Subject subject, int day, int period,
        HashSet<(int Day, int Period, Guid Teacher)> occupied, Random rng)
    {
        if (specialty.TryGetValue(subject.Name, out var preferred))
            foreach (var t in preferred)
                if (!occupied.Contains((day, period, t))) return t;
        foreach (var t in teachers.OrderBy(_ => rng.Next()))
            if (!occupied.Contains((day, period, t))) return t;
        return null;
    }

    // ---------- پروفایل واقع‌گرایانه (Seeding:Profile=Realistic) — فقط additive ----------
    private async Task SeedRealisticProfileAsync(School school)
    {
        // ۱) ساعات هفتگی واقع‌گرایانهٔ دروس موجود (به‌روزرسانی، نه حذف)
        var subjects = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId).ToListAsync();
        var hoursChanged = 0;
        foreach (var sub in subjects)
        {
            if (RealisticWeeklyHours.TryGetValue(sub.Name, out var hours) && sub.WeeklyHours != hours)
            {
                sub.WeeklyHours = hours;
                hoursChanged++;
            }
        }
        if (hoursChanged > 0) await db.SaveChangesAsync();

        // ۲) افزودن معلمان ۳ تا ۶ (کادر تدریس واقع‌گرایانه برای ۶ کلاس)
        var teacherPlan = new (string UserName, string First, string Last, string Mobile)[]
        {
            ("teacher3", "امیر", "کاویانی", "09120000007"),
            ("teacher4", "زهرا", "مقدم", "09120000008"),
            ("teacher5", "سارا", "یاسمی", "09120000009"),
            ("teacher6", "محمد", "امینی", "09120000010"),
        };
        var demoPassword = ResolvePassword("Seeding:DemoPassword");
        foreach (var plan in teacherPlan)
        {
            var user = await EnsureUserAsync(plan.UserName, $"{plan.UserName}@demo-school.example",
                plan.First, plan.Last, AppRoles.Teacher, school.SchoolId, demoPassword);
            var exists = await db.StaffMembers.IgnoreQueryFilters()
                .AnyAsync(s => s.UserId == user.Id && s.SchoolId == school.SchoolId);
            if (!exists)
                db.StaffMembers.Add(new StaffMember
                {
                    SchoolId = school.SchoolId,
                    UserId = user.Id,
                    FirstName = plan.First,
                    LastName = plan.Last,
                    Position = StaffPosition.Teacher,
                    Mobile = plan.Mobile,
                    HireDate = DateTime.UtcNow.AddYears(-1),
                    IsActive = true,
                });
            var hasRole = await db.UserSchoolRoles.IgnoreQueryFilters()
                .AnyAsync(r => r.UserId == user.Id && r.SchoolId == school.SchoolId && r.Role == AppRoles.Teacher);
            if (!hasRole)
                db.UserSchoolRoles.Add(new UserSchoolRole
                {
                    SchoolId = school.SchoolId,
                    UserId = user.Id,
                    Role = AppRoles.Teacher,
                    IsActive = true,
                });
        }
        await db.SaveChangesAsync();
        logger.LogInformation(
            "پروفایل واقع‌گرایانه اعمال شد: {HoursChanged} درس به‌روزرسانی ساعات شد؛ {Teachers} معلم افزوده شد.",
            hoursChanged, teacherPlan.Length);
    }

    // ---------- ورودی‌های برنامه‌ریزی هوشمند (additive) ----------
    /// <summary>
    /// افزودن ورودی‌های موتور برنامه‌ریزی هوشمند تا مدرسهٔ دمو بی‌درنگ امکان‌پذیر باشد:
    /// پرچم‌های درس سنگین/صبح‌پسند، معلمان ۳ تا ۶ (در صورت فقدان)، پوشش کامل
    /// صلاحیت معلم×درس، نمونه زنگ‌های غیرقابل تدریس و ترجیحات تدریس.
    /// کاملاً additive — هیچ دادهٔ موجودی حذف یا بازنویسی نمی‌شود.
    /// </summary>
    private async Task SeedSmartPlanningInputsAsync(School school)
    {
        // ۱) پرچم‌های دروس (فقط در صورت مفقود بودن ست می‌شوند)
        var heavyNames = new[] { "ریاضی", "علوم" };
        var morningNames = new[] { "فارسی", "قرآن", "عربی" };
        var subjects = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId).ToListAsync();
        var flagsChanged = 0;
        foreach (var sub in subjects)
        {
            if (heavyNames.Contains(sub.Name) && !sub.IsHeavy) { sub.IsHeavy = true; flagsChanged++; }
            if (morningNames.Contains(sub.Name) && !sub.MorningPreferred) { sub.MorningPreferred = true; flagsChanged++; }
        }

        // ۲) معلمان ۳ تا ۶ (هماهنگ با گارد پروفایل واقع‌گرایانه — بدون تکرار)
        var teacherPlan = new (string UserName, string First, string Last, string Mobile)[]
        {
            ("teacher3", "امیر", "کاویانی", "09120000007"),
            ("teacher4", "زهرا", "مقدم", "09120000008"),
            ("teacher5", "سارا", "یاسمی", "09120000009"),
            ("teacher6", "محمد", "امینی", "09120000010"),
        };
        var demoPassword = ResolvePassword("Seeding:DemoPassword");
        foreach (var plan in teacherPlan)
        {
            var user = await EnsureUserAsync(plan.UserName, $"{plan.UserName}@demo-school.example",
                plan.First, plan.Last, AppRoles.Teacher, school.SchoolId, demoPassword);
            var exists = await db.StaffMembers.IgnoreQueryFilters()
                .AnyAsync(s => s.UserId == user.Id && s.SchoolId == school.SchoolId);
            if (!exists)
                db.StaffMembers.Add(new StaffMember
                {
                    SchoolId = school.SchoolId,
                    UserId = user.Id,
                    FirstName = plan.First,
                    LastName = plan.Last,
                    Position = StaffPosition.Teacher,
                    Mobile = plan.Mobile,
                    HireDate = DateTime.UtcNow.AddYears(-1),
                    IsActive = true,
                });
            var hasRole = await db.UserSchoolRoles.IgnoreQueryFilters()
                .AnyAsync(r => r.UserId == user.Id && r.SchoolId == school.SchoolId && r.Role == AppRoles.Teacher);
            if (!hasRole)
                db.UserSchoolRoles.Add(new UserSchoolRole
                {
                    SchoolId = school.SchoolId,
                    UserId = user.Id,
                    Role = AppRoles.Teacher,
                    IsActive = true,
                });
        }
        await db.SaveChangesAsync();

        var teachers = await db.StaffMembers.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId && s.IsActive && !s.IsDeleted && s.Position == StaffPosition.Teacher)
            .ToListAsync();

        // ۳) پوشش کامل صلاحیت معلم×درس (فقط ردیف‌های مفقود افزوده می‌شوند)
        var qualificationPlan = new (string LastName, string[] Subjects)[]
        {
            ("نوری", new[] { "ریاضی", "علوم" }),
            ("صادقی", new[] { "فارسی", "عربی" }),
            ("کاویانی", new[] { "ریاضی", "انگلیسی" }),
            ("مقدم", new[] { "علوم", "فارسی" }),
            ("یاسمی", new[] { "قرآن", "عربی" }),
            ("امینی", new[] { "ورزش", "هنر", "انگلیسی" }),
        };
        var qualsAdded = 0;
        foreach (var (lastName, subjectNames) in qualificationPlan)
        {
            var teacher = teachers.FirstOrDefault(t => t.LastName == lastName);
            if (teacher is null) continue;
            foreach (var subjectName in subjectNames)
            {
                var subject = subjects.FirstOrDefault(s => s.Name == subjectName);
                if (subject is null) continue;
                var already = await db.TeacherQualifications.IgnoreQueryFilters()
                    .AnyAsync(q => q.StaffMemberId == teacher.Id && q.SubjectId == subject.Id && !q.IsDeleted);
                if (already) continue;
                db.TeacherQualifications.Add(new TeacherQualification
                {
                    SchoolId = school.SchoolId,
                    StaffMemberId = teacher.Id,
                    SubjectId = subject.Id,
                });
                qualsAdded++;
            }
        }

        // ۴) نمونه زنگ‌های غیرقابل تدریس (additive)
        var availabilityPlan = new (string LastName, int Day, int Period)[]
        {
            ("صادقی", 3, 1),
            ("امینی", 1, 8),
        };
        var unavailAdded = 0;
        foreach (var (lastName, day, period) in availabilityPlan)
        {
            var teacher = teachers.FirstOrDefault(t => t.LastName == lastName);
            if (teacher is null) continue;
            var already = await db.TeacherAvailabilities.IgnoreQueryFilters()
                .AnyAsync(a => a.StaffMemberId == teacher.Id && a.DayOfWeek == day && a.PeriodIndex == period && !a.IsDeleted);
            if (already) continue;
            db.TeacherAvailabilities.Add(new TeacherAvailability
            {
                SchoolId = school.SchoolId,
                StaffMemberId = teacher.Id,
                DayOfWeek = day,
                PeriodIndex = period,
            });
            unavailAdded++;
        }

        // ۵) نمونه ترجیحات تدریس (additive)
        var preferencePlan = new (string LastName, string SubjectName, double Weight)[]
        {
            ("نوری", "ریاضی", 5),
            ("صادقی", "فارسی", 4),
            ("امینی", "ورزش", 6),
        };
        var prefsAdded = 0;
        foreach (var (lastName, subjectName, weight) in preferencePlan)
        {
            var teacher = teachers.FirstOrDefault(t => t.LastName == lastName);
            var subject = subjects.FirstOrDefault(s => s.Name == subjectName);
            if (teacher is null || subject is null) continue;
            var already = await db.TeacherPreferences.IgnoreQueryFilters()
                .AnyAsync(p => p.StaffMemberId == teacher.Id && p.SubjectId == subject.Id && !p.IsDeleted);
            if (already) continue;
            db.TeacherPreferences.Add(new TeacherPreference
            {
                SchoolId = school.SchoolId,
                StaffMemberId = teacher.Id,
                SubjectId = subject.Id,
                Weight = weight,
            });
            prefsAdded++;
        }

        await db.SaveChangesAsync();
        logger.LogInformation(
            "ورودی‌های برنامه‌ریزی هوشمند اعمال شد: {Flags} پرچم درس، {Quals} صلاحیت، {Unavails} زنگ غیرقابل تدریس، {Prefs} ترجیح.",
            flagsChanged, qualsAdded, unavailAdded, prefsAdded);
    }

    // ---------- Phase 2: فضاهای فیزیکی، سیاست زنگ خالی، نیاز فضایی دروس (additive) ----------
    /// <summary>
    /// افزودن ورودی‌های Phase 2 تا مدرسهٔ دمو بی‌درنگ از مرکز فرماندهی و
    /// بازبرنامه‌ریزی اضطراری استفاده کند: فضاهای فیزیکی نمونه، سیاست
    /// زنگ خالی (مدرسهٔ نمایشی: زنگ خالی میانی = محدودیت سخت) و نیاز فضایی دروس.
    /// کاملاً additive — هیچ دادهٔ موجودی حذف یا بازنویسی نمی‌شود.
    /// </summary>
    private async Task SeedPhase2Async(School school)
    {
        // ۱) فضاهای فیزیکی نمونه (فقط در صورت مفقود بودن)
        if (!await db.PhysicalSpaces.IgnoreQueryFilters().AnyAsync(p => p.SchoolId == school.SchoolId))
        {
            db.PhysicalSpaces.AddRange(
                new PhysicalSpace { SchoolId = school.SchoolId, Name = "آزمایشگاه علوم ۱", Type = SpaceType.Lab, Capacity = 30 },
                new PhysicalSpace { SchoolId = school.SchoolId, Name = "آزمایشگاه علوم ۲", Type = SpaceType.Lab, Capacity = 30 },
                new PhysicalSpace { SchoolId = school.SchoolId, Name = "سالن ورزش", Type = SpaceType.Gym, Capacity = 40 },
                new PhysicalSpace { SchoolId = school.SchoolId, Name = "کارگاه هنر", Type = SpaceType.Workshop, Capacity = 25 });
            await db.SaveChangesAsync();
        }

        // ۲) سیاست زنگ خالی مدرسه (یک ردیف به‌ازای هر مدرسه)
        var policy = await db.SchoolTimetablePolicies.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.SchoolId == school.SchoolId);
        if (policy is null)
        {
            policy = new SchoolTimetablePolicy
            {
                SchoolId = school.SchoolId,
                // الزام Phase 2: در مدرسهٔ نمایشی، زنگ خالی میانی محدودیت سخت است
                NoIntermediateGaps = true,
                StartFromFirstPeriod = false,
                MaxPeriodsPerDay = null,
                MinPeriodsPerDay = null,
                BalancedDailyHours = true,
                NoSinglePeriodDays = true,
                BreakPeriodsCsv = string.Empty,
                SoftGapPenalty = null,
                DailyBalancePenalty = 1.0,
                SinglePeriodDayPenalty = 2.0,
            };
            db.SchoolTimetablePolicies.Add(policy);
            await db.SaveChangesAsync();
            logger.LogInformation("سیاست زنگ خالی مدرسه ایجاد شد (زنگ خالی میانی: سخت).");
        }

        // ۳) نیاز فضایی دروس (فقط در صورت مفقود بودن)
        var spacePlan = new (string SubjectName, SpaceType Type)[]
        {
            ("علوم", SpaceType.Lab),
            ("ورزش", SpaceType.Gym),
        };
        var subjects = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId && !s.IsDeleted).ToListAsync();
        var spaceChanged = 0;
        foreach (var (subjectName, spaceType) in spacePlan)
        {
            var subject = subjects.FirstOrDefault(s => s.Name == subjectName);
            if (subject is null || subject.RequiredSpaceType is not null) continue;
            subject.RequiredSpaceType = spaceType;
            spaceChanged++;
        }
        if (spaceChanged > 0)
        {
            await db.SaveChangesAsync();
            logger.LogInformation("{Count} درس نیاز فضایی یافت.", spaceChanged);
        }
    }

    private async Task SeedPortalAccountsAsync(School school)
    {
        // Additive: حساب کاربری والدین و دانش‌آموزان فقط در صورت مفقود بودن لینک ساخته می‌شود.
        var demoPassword = ResolvePassword("Seeding:DemoPassword");

        var guardians = await db.Guardians.IgnoreQueryFilters()
            .Where(g => g.SchoolId == school.SchoolId)
            .OrderBy(g => g.Id).ToListAsync();
        int pi = 0;
        foreach (var g in guardians)
        {
            if (g.UserId is not null) continue;
            pi++;
            var uname = $"parent{pi:00}";
            var user = await EnsureUserAsync(uname, $"{uname}@demo-school.example",
                g.FirstName, g.LastName, AppRoles.Parent, school.SchoolId, demoPassword);
            g.UserId = user.Id;
            var hasRole = await db.UserSchoolRoles.IgnoreQueryFilters()
                .AnyAsync(r => r.UserId == user.Id && r.SchoolId == school.SchoolId && r.Role == AppRoles.Parent);
            if (!hasRole)
                db.UserSchoolRoles.Add(new UserSchoolRole { SchoolId = school.SchoolId, UserId = user.Id, Role = AppRoles.Parent, IsActive = true });
        }

        // OR-07.1 TASK 01: اتصال حساب‌های نمایشی دانش‌آموز با «شناسهٔ پایدار» — نه ترتیب نام/شماره پرونده.
        // سیاست: دانش‌آموزانی که FileNumber آن‌ها قالب استاندارد «S####» دارد (S1001 → student01) با شمارهٔ
        // خودشان حساب می‌گیرند (مستقل از حضور دانش‌آموزان دیگر با FileNumber متفاوت). FileNumber غیراستاندارد
        // (مثل موارد آزمون OR062/OR063) هرگز حساب نمایشی نمی‌گیرند تا حساب student01 به شخص اشتباه نچسبد.
        var students = await db.Students.IgnoreQueryFilters()
            .Where(s => s.SchoolId == school.SchoolId && s.Status == StudentStatus.Active && s.UserId == null)
            .ToListAsync();
        foreach (var st in students)
        {
            if (!TryStudentNumberFromFileNumber(st.FileNumber, out var si)) continue; // غیراستاندارد → بدون حساب
            var uname = $"student{si:00}";
            var user = await EnsureUserAsync(uname, $"{uname}@demo-school.example",
                st.FirstName, st.LastName, AppRoles.Student, school.SchoolId, demoPassword);
            st.UserId = user.Id;
            var hasRole = await db.UserSchoolRoles.IgnoreQueryFilters()
                .AnyAsync(r => r.UserId == user.Id && r.SchoolId == school.SchoolId && r.Role == AppRoles.Student);
            if (!hasRole)
                db.UserSchoolRoles.Add(new UserSchoolRole { SchoolId = school.SchoolId, UserId = user.Id, Role = AppRoles.Student, IsActive = true });
        }

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// OR-07.1 TASK 01: شمارهٔ پایدار دانش‌آموز از FileNumber استاندارد «S####» (S1001 → 1).
    /// خروجی false برای هر FileNumber غیراستاندارد → آن دانش‌آموز حساب نمایشی نمی‌گیرد (جلوگیری از اتصال اشتباه student01).
    /// </summary>
    private static bool TryStudentNumberFromFileNumber(string? fileNumber, out int number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(fileNumber)) return false;
        var fn = fileNumber.Trim().ToUpperInvariant();
        if (fn.Length < 5 || fn[0] != 'S') return false;
        if (!int.TryParse(fn[1..], out var n) || n < 1000) return false;
        number = n - 1000; // S1001 → 1
        return number >= 1 && number <= 99;
    }
}
