using System.ComponentModel.DataAnnotations;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FourFiftyMl.ViewModels;

public static class EnglishOnly
{
    public const string Pattern = @"^[\x20-\x7E\u2018\u2019\u201C\u201D\u2013\u2014]*$";
    public const string MultiLine = @"^[\x20-\x7E\u2018\u2019\u201C\u201D\u2013\u2014\r\n]*$";
    public const string Message = "Please type in English only. (শুধু ইংরেজিতে লিখুন)";
}
public record GroupStock(BloodGroup Group, int Eligible, int Total)
{
    public bool IsLow => Eligible < 2;
}

public record AreaPin(Area Area, int Eligible, int Total, List<BloodRequest> OpenRequests, Dictionary<string, int> ByGroup);

public class WardMapModel
{
    public List<AreaPin> Pins { get; set; } = new();
    public bool Linkable { get; set; } = true;
}

public class HomeViewModel
{
    public int Donors { get; set; }
    public int EligibleNow { get; set; }
    public int OpenRequests { get; set; }
    public int BagsLast30Days { get; set; }
    public int LivesHelped { get; set; }
    public List<BloodRequest> Requests { get; set; } = new();
    public List<GroupStock> Stock { get; set; } = new();
    public WardMapModel Map { get; set; } = new();
    public List<ActivityLog> Activity { get; set; } = new();
}

public class RequestCreateViewModel
{
    [Required(ErrorMessage = "Choose the blood group the patient needs."), Display(Name = "Blood group needed")]
    public BloodGroup? BloodGroup { get; set; }
    [Required(ErrorMessage = "Enter the patient's name."), StringLength(100), RegularExpression(EnglishOnly.Pattern, ErrorMessage = EnglishOnly.Message), Display(Name = "Patient name")]
    public string PatientName { get; set; } = "";

    [Range(0, 120), Display(Name = "Patient age")]
    public int? PatientAge { get; set; }

    [Range(1, 6, ErrorMessage = "Request between 1 and 6 bags."), Display(Name = "Bags needed")]
    public int Units { get; set; } = 1;

    public bool OffersFare { get; set; }
    public bool OffersPickup { get; set; }
    public int[] Transports { get; set; } = Array.Empty<int>();

    public Urgency Urgency { get; set; } = Urgency.Urgent;

    [Display(Name = "Hospital")]
    public int? HospitalId { get; set; }
    [StringLength(150), RegularExpression(EnglishOnly.Pattern, ErrorMessage = EnglishOnly.Message), Display(Name = "Other hospital / clinic")]
    public string? HospitalOther { get; set; }

    [Required(ErrorMessage = "Choose the patient's block."), Display(Name = "Patient's block in Ward 48")]
    public int? AreaId { get; set; }

    [Required, StringLength(60)]
    public string Reason { get; set; } = "Surgery";

    [Required, Display(Name = "Needed by")]
    public DateTime NeededBy { get; set; } = BdTime.NowLocal.AddHours(3);
    [Required(ErrorMessage = "Add who donors should ask for."), StringLength(100), RegularExpression(EnglishOnly.Pattern, ErrorMessage = EnglishOnly.Message), Display(Name = "Contact person")]
    public string ContactName { get; set; } = "";

    [Required(ErrorMessage = PhoneUtil.Message), RegularExpression(PhoneUtil.Pattern, ErrorMessage = PhoneUtil.Message), Display(Name = "Contact phone")]
    public string ContactPhone { get; set; } = "";

    [StringLength(500), RegularExpression(EnglishOnly.MultiLine, ErrorMessage = EnglishOnly.Message), Display(Name = "Note for donors")]
    public string? Note { get; set; }

    public IEnumerable<SelectListItem> Hospitals { get; set; } = Array.Empty<SelectListItem>();
    public IEnumerable<SelectListItem> Areas { get; set; } = Array.Empty<SelectListItem>();

    public static readonly string[] Reasons =
        { "Surgery", "Delivery / C-section", "Thalassemia transfusion", "Dengue (platelets)", "Accident / trauma", "Anaemia", "Cancer treatment", "Other" };
}

public class TrackViewModel
{
    public BloodRequest Request { get; set; } = null!;
    public bool IsOwnerView { get; set; }
    public DonorAlert? MyAlert { get; set; }
    public bool CanVolunteer { get; set; }
    public string? VolunteerBlockedReason { get; set; }
    public string ShareText { get; set; } = "";
}

public class DonorSearchViewModel
{
    public string? Q { get; set; }
    public BloodGroup? Group { get; set; }
    public BloodGroup? ForPatient { get; set; }
    public int? AreaId { get; set; }
    public bool EligibleOnly { get; set; }
    public List<(ApplicationUser Donor, Eligibility Elig)> Results { get; set; } = new();
    public int Total { get; set; }
    public IEnumerable<SelectListItem> Areas { get; set; } = Array.Empty<SelectListItem>();
}

public class RegisterViewModel
{
    [Required(ErrorMessage = "Enter your name."), StringLength(100), RegularExpression(EnglishOnly.Pattern, ErrorMessage = EnglishOnly.Message), Display(Name = "Full name")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = PhoneUtil.Message), RegularExpression(PhoneUtil.Pattern, ErrorMessage = PhoneUtil.Message), Display(Name = "Mobile number")]
    public string Phone { get; set; } = "";

    [EmailAddress, Display(Name = "Email (optional)")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Choose your blood group."), Display(Name = "Blood group")]
    public BloodGroup? BloodGroup { get; set; }

    public Gender Gender { get; set; } = Gender.Male;

    [Required, DataType(DataType.Date), Display(Name = "Date of birth")]
    public DateTime? DateOfBirth { get; set; }

    [Required, Range(30, 200), Display(Name = "Weight (kg)")]
    public int? WeightKg { get; set; }

    [Required(ErrorMessage = "Choose your block."), Display(Name = "Block in Ward 48")]
    public int? AreaId { get; set; }

    [StringLength(200), RegularExpression(EnglishOnly.Pattern, ErrorMessage = EnglishOnly.Message), Display(Name = "House / road (optional)")]
    public string? Address { get; set; }

    [DataType(DataType.Date), Display(Name = "Last donation date")]
    public DateTime? LastDonationDate { get; set; }

    [Display(Name = "Health declaration")]
    public bool HealthDeclaration { get; set; }

    [Display(Name = "Receive alerts")]
    public bool ConsentAlerts { get; set; } = true;

    [Required, StringLength(100, MinimumLength = 6, ErrorMessage = "Use at least 6 characters."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords don't match."), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";

    public IEnumerable<SelectListItem> Areas { get; set; } = Array.Empty<SelectListItem>();
}

public class LoginViewModel
{
    [Required(ErrorMessage = PhoneUtil.Message), Display(Name = "Mobile number")]
    public string Phone { get; set; } = "";
    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";
    [Display(Name = "Keep me signed in")]
    public bool RememberMe { get; set; } = true;
    public string? ReturnUrl { get; set; }
}

public class ProfileViewModel
{
    [Required, StringLength(100), RegularExpression(EnglishOnly.Pattern, ErrorMessage = EnglishOnly.Message), Display(Name = "Full name")]
    public string FullName { get; set; } = "";
    [EmailAddress, Display(Name = "Email (optional)")]
    public string? Email { get; set; }
    [Required, Display(Name = "Blood group")]
    public BloodGroup BloodGroup { get; set; }
    public Gender Gender { get; set; }
    [Required, DataType(DataType.Date), Display(Name = "Date of birth")]
    public DateTime DateOfBirth { get; set; }
    [Range(30, 200), Display(Name = "Weight (kg)")]
    public int WeightKg { get; set; }
    [Required, Display(Name = "Block in Ward 48")]
    public int? AreaId { get; set; }
    [StringLength(200), RegularExpression(EnglishOnly.Pattern, ErrorMessage = EnglishOnly.Message), Display(Name = "House / road")]
    public string? Address { get; set; }
    [DataType(DataType.Date), Display(Name = "Last donation date")]
    public DateTime? LastDonationDate { get; set; }
    [Display(Name = "Health declaration")]
    public bool HealthDeclaration { get; set; }
    public IEnumerable<SelectListItem> Areas { get; set; } = Array.Empty<SelectListItem>();
}

public class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";
    [DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "Passwords don't match."), Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}

public class DonorDashboardViewModel
{
    public ApplicationUser Donor { get; set; } = null!;
    public Eligibility Eligibility { get; set; } = null!;
    public List<DonorAlert> Alerts { get; set; } = new();
    public List<Donation> Donations { get; set; } = new();
    public List<BloodRequest> OpenCompatible { get; set; } = new();
    public int MinDays { get; set; }
}