using FourFiftyMl.Models;
using FourFiftyMl.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Data;

public static class DbSeeder
{
    public const string AdminRole = "Admin";
    public const string DonorRole = "Donor";

    public static async Task SeedAsync(IServiceProvider services, IConfiguration config)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var log = services.GetRequiredService<ILoggerFactory>().CreateLogger("Seeder");

        // Use migrations when the project has them, otherwise create the schema directly.
        if (db.Database.GetMigrations().Any()) await db.Database.MigrateAsync();
        else await db.Database.EnsureCreatedAsync();

        foreach (var r in new[] { AdminRole, DonorRole })
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        if (!await db.Areas.AnyAsync())
        {
            db.Areas.AddRange(
                new Area { Name = "Rail Line North", NameBn = "রেললাইন উত্তর", MapX = 705, MapY = 330 },
                new Area { Name = "Station Road East", NameBn = "স্টেশন রোড পূর্ব", MapX = 865, MapY = 495 },
                new Area { Name = "Central Block", NameBn = "কেন্দ্রীয় ব্লক", MapX = 650, MapY = 530 },
                new Area { Name = "Hasan Lane", NameBn = "হাসান লেন", MapX = 470, MapY = 615 },
                new Area { Name = "Bonomala Road", NameBn = "বনমালা রোড", MapX = 620, MapY = 670 },
                new Area { Name = "College Road Side", NameBn = "কলেজ রোড", MapX = 465, MapY = 770 },
                new Area { Name = "South Rail Gate", NameBn = "দক্ষিণ রেলগেট", MapX = 585, MapY = 790 });
            await db.SaveChangesAsync();
        }

        if (!await db.Hospitals.AnyAsync())
        {
            db.Hospitals.AddRange(
                new Hospital { Name = "Tongi Shaheed Ahsan Ullah Master General Hospital", Address = "Tongi, Gazipur", DistanceKm = 1.5 },
                new Hospital { Name = "Shaheed Tajuddin Ahmad Medical College Hospital", Address = "Gazipur Sadar", DistanceKm = 18 },
                new Hospital { Name = "Kurmitola General Hospital", Address = "Dhaka Cantonment", DistanceKm = 11 },
                new Hospital { Name = "Dhaka Medical College Hospital", Address = "Bakshibazar, Dhaka", DistanceKm = 24 },
                new Hospital { Name = "Uttara Adhunik Medical College Hospital", Address = "Uttara, Dhaka", DistanceKm = 7 });
            await db.SaveChangesAsync();
        }

        // First admin account (change the password after first login!)
        var adminPhone = config["Seed:AdminPhone"] ?? "01700000000";
        if (await users.FindByNameAsync(adminPhone) == null)
        {
            var admin = new ApplicationUser
            {
                UserName = adminPhone, PhoneNumber = adminPhone, FullName = config["Seed:AdminName"] ?? "Ward Coordinator",
                Email = config["Seed:AdminEmail"], BloodGroup = BloodGroup.OPositive, DateOfBirth = new DateTime(1990, 1, 1),
                WeightKg = 70, IsAvailable = false, IsVerified = true, HealthDeclaration = true, EmailConfirmed = true
            };
            var res = await users.CreateAsync(admin, config["Seed:AdminPassword"] ?? "Admin@450");
            if (res.Succeeded) await users.AddToRolesAsync(admin, new[] { AdminRole, DonorRole });
            else log.LogError("Could not create admin: {Errors}", string.Join("; ", res.Errors.Select(e => e.Description)));
        }

        if (config.GetValue<bool>("Seed:DemoData") && !await db.BloodRequests.AnyAsync())
            await SeedDemoAsync(db, users);
    }

    private static async Task SeedDemoAsync(ApplicationDbContext db, UserManager<ApplicationUser> users)
    {
        var areas = await db.Areas.ToListAsync();
        var hospitals = await db.Hospitals.ToListAsync();
        int AreaId(string name) => areas.First(a => a.Name == name).Id;
        var now = DateTime.UtcNow;
        var raw = new (string Name, BloodGroup G, Gender S, int Age, int W, string Area, int? DaysAgo)[]
        {
            ("Md. Rahim Uddin", BloodGroup.OPositive, Gender.Male, 29, 68, "Bonomala Road", 200),
            ("Fatema Akter", BloodGroup.BPositive, Gender.Female, 24, 52, "Hasan Lane", null),
            ("Sajib Hossain", BloodGroup.APositive, Gender.Male, 31, 72, "Central Block", 60),
            ("Nusrat Jahan", BloodGroup.ONegative, Gender.Female, 27, 54, "Bonomala Road", 300),
            ("Tanvir Ahmed", BloodGroup.ABPositive, Gender.Male, 35, 80, "Station Road East", 150),
            ("Rubina Khatun", BloodGroup.ANegative, Gender.Female, 33, 56, "College Road Side", null),
            ("Arif Hasan", BloodGroup.BNegative, Gender.Male, 26, 65, "Rail Line North", 400),
            ("Mim Akter", BloodGroup.OPositive, Gender.Female, 22, 51, "South Rail Gate", 90),
            ("Shakil Mia", BloodGroup.BPositive, Gender.Male, 28, 70, "Hasan Lane", 130),
            ("Jannatul Ferdous", BloodGroup.APositive, Gender.Female, 25, 53, "Rail Line North", null),
            ("Habibur Rahman", BloodGroup.OPositive, Gender.Male, 40, 75, "Central Block", 180),
            ("Sumaiya Islam", BloodGroup.ABNegative, Gender.Female, 30, 55, "Station Road East", 250),
            ("Imran Kabir", BloodGroup.ONegative, Gender.Male, 34, 77, "College Road Side", 140),
            ("Rokeya Begum", BloodGroup.BPositive, Gender.Female, 38, 58, "South Rail Gate", 20),
            ("Mahmudul Hasan", BloodGroup.APositive, Gender.Male, 27, 66, "Bonomala Road", 125),
            ("Taslima Nasrin", BloodGroup.OPositive, Gender.Female, 29, 55, "Hasan Lane", null),
            ("Rasel Mahmud", BloodGroup.BPositive, Gender.Male, 23, 62, "Station Road East", 160),
            ("Farhana Yasmin", BloodGroup.APositive, Gender.Female, 26, 50, "Central Block", 45),
            ("Kamrul Islam", BloodGroup.OPositive, Gender.Male, 36, 71, "Rail Line North", 210),
            ("Sharmin Sultana", BloodGroup.ABPositive, Gender.Female, 31, 57, "Bonomala Road", null),
            ("Alamgir Hossain", BloodGroup.ANegative, Gender.Male, 42, 74, "Hasan Lane", 300),
            ("Nadia Rahman", BloodGroup.BNegative, Gender.Female, 28, 52, "Central Block", 100),
            ("Jahid Hasan", BloodGroup.OPositive, Gender.Male, 25, 64, "College Road Side", 135),
            ("Shirin Akter", BloodGroup.APositive, Gender.Female, 30, 56, "South Rail Gate", 1),
        };
        var ops = new[] { "017", "018", "019", "015", "013", "016" };
        var donors = new List<ApplicationUser>();
        for (int i = 0; i < raw.Length; i++)
        {
            var r = raw[i];
            var phone = ops[i % ops.Length] + (10000000 + (i * 7919 % 89999999)).ToString()[..8];
            var u = new ApplicationUser
            {
                UserName = phone, PhoneNumber = phone, FullName = r.Name, BloodGroup = r.G, Gender = r.S,
                DateOfBirth = now.AddYears(-r.Age).AddDays(-40), WeightKg = r.W, AreaId = AreaId(r.Area),
                LastDonationDate = r.DaysAgo is int d ? now.AddDays(-d) : null, IsAvailable = i != 10,
                IsVerified = i % 3 != 2, HealthDeclaration = true, CreatedAt = now.AddDays(-60 + i)
            };
            var res = await users.CreateAsync(u, "Donor@450");
            if (!res.Succeeded) continue;
            await users.AddToRoleAsync(u, DonorRole);
            donors.Add(u);
            if (r.DaysAgo is int days)
                db.Donations.Add(new Donation { DonorId = u.Id, DonatedOn = now.AddDays(-days), Place = hospitals[i % hospitals.Count].Name });
        }
        ApplicationUser D(string name) => donors.First(d => d.FullName == name);

        var r1 = new BloodRequest
        {
            TrackingCode = "450A7K2Q", PatientName = "Ayesha Siddika", PatientAge = 32, BloodGroup = BloodGroup.ONegative, Units = 2,
            Urgency = Urgency.Critical, HospitalId = hospitals[0].Id, AreaId = AreaId("Bonomala Road"), Reason = "Delivery / C-section",
            NeededBy = now.AddHours(2), ContactName = "Karim (husband)", ContactPhone = "01711234567",
            Note = "Maternity ward, 3rd floor", CreatedAt = now.AddMinutes(-40), LastEscalatedAt = now.AddMinutes(-40)
        };
        var r2 = new BloodRequest
        {
            TrackingCode = "450B3M9X", PatientName = "Rafi Islam", PatientAge = 9, BloodGroup = BloodGroup.BPositive, Units = 1,
            Urgency = Urgency.Urgent, HospitalId = hospitals[1].Id, AreaId = AreaId("Hasan Lane"), Reason = "Thalassemia transfusion",
            NeededBy = now.AddHours(20), ContactName = "Selina (mother)", ContactPhone = "01819876543",
            Note = "Regular transfusion every month.", CreatedAt = now.AddHours(-3), LastEscalatedAt = now.AddHours(-3)
        };
        var r3 = new BloodRequest
        {
            TrackingCode = "450C8P4L", PatientName = "Abdul Malek", PatientAge = 61, BloodGroup = BloodGroup.APositive, Units = 1,
            Urgency = Urgency.Planned, HospitalId = hospitals[0].Id, AreaId = AreaId("South Rail Gate"), Reason = "Surgery",
            NeededBy = now.AddHours(-6), ContactName = "Sohel (son)", ContactPhone = "01912345678",
            CreatedAt = now.AddHours(-30), Status = RequestStatus.Fulfilled, ClosedAt = now.AddDays(-1)
        };
        db.BloodRequests.AddRange(r1, r2, r3);
        await db.SaveChangesAsync();

        void Alert(BloodRequest r, string name, AlertResponse resp, int minutesAfter) => db.DonorAlerts.Add(new DonorAlert
        {
            BloodRequestId = r.Id, DonorId = D(name).Id, SentAt = r.CreatedAt, Response = resp,
            RespondedAt = resp == AlertResponse.Pending ? null : r.CreatedAt.AddMinutes(minutesAfter), DistanceMeters = 500
        });
        Alert(r1, "Nusrat Jahan", AlertResponse.Accepted, 12);
        Alert(r1, "Imran Kabir", AlertResponse.Pending, 0);
        Alert(r2, "Fatema Akter", AlertResponse.Accepted, 25);
        Alert(r2, "Shakil Mia", AlertResponse.Declined, 40);
        Alert(r2, "Rasel Mahmud", AlertResponse.Pending, 0);
        Alert(r2, "Taslima Nasrin", AlertResponse.Pending, 0);
        Alert(r3, "Shirin Akter", AlertResponse.Donated, 30);
        var shirinId = D("Shirin Akter").Id;
        var shirinDonation = await db.Donations.FirstOrDefaultAsync(d => d.DonorId == shirinId);
        if (shirinDonation != null) shirinDonation.BloodRequestId = r3.Id;

        db.ActivityLogs.AddRange(
            new ActivityLog { At = now.AddDays(-1), Kind = "ok", Message = "Abdul Malek's A+ request fulfilled. Shirin Akter donated." },
            new ActivityLog { At = r2.CreatedAt, Kind = "request", Message = "B+ request posted for Rafi Islam (thalassemia). 4 donors alerted." },
            new ActivityLog { At = r2.CreatedAt.AddMinutes(25), Kind = "ok", Message = "Fatema Akter (B+) accepted Rafi Islam's request." },
            new ActivityLog { At = r1.CreatedAt, Kind = "request", Message = "Critical O− request posted for Ayesha Siddika. 2 donors alerted." },
            new ActivityLog { At = r1.CreatedAt.AddMinutes(12), Kind = "ok", Message = "Nusrat Jahan (O−) accepted Ayesha Siddika's request." },
            new ActivityLog { At = r1.CreatedAt.AddMinutes(15), Kind = "warn", Message = "O− is short: only 2 eligible donors in the ward." });
        await db.SaveChangesAsync();
    }
}
