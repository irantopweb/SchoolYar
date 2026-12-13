using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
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
        if (await db.RolePermissions.IgnoreQueryFilters().AnyAsync()) return;
        foreach (var (role, permissions) in Permissions.DefaultRolePermissions)
            foreach (var permission in permissions)
                db.RolePermissions.Add(new RolePermission { Role = role, Permission = permission });
        await db.SaveChangesAsync();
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
        var year = await db.AcademicYears.IgnoreQueryFilters().FirstOrDefaultAsync(y => y.SchoolId == school.SchoolId);
        if (year is not null) return year;

        year = new AcademicYear
        {
            SchoolId = school.SchoolId,
            Title = "۱۴۰۴-۱۴۰۵",
            StartJalaliYear = 1404,
            StartDate = new DateTime(2025, 8, 23, 0, 0, 0, DateTimeKind.Utc),
            EndDate = new DateTime(2026, 8, 22, 0, 0, 0, DateTimeKind.Utc),
            IsCurrent = true,
        };
        db.AcademicYears.Add(year);
        await db.SaveChangesAsync();
        return year;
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
}


