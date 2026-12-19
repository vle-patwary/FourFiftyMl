using System.ComponentModel.DataAnnotations;
using FourFiftyMl.Models;
using FourFiftyMl.Services;
using FourFiftyMl.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FourFiftyMl.Areas.Admin;

public class AdminDashboardViewModel
{
    public int Donors { get; set; }
    public int EligibleNow { get; set; }
    public int NewDonors30 { get; set; }
    public int Unverified { get; set; }
    public int OpenRequests { get; set; }
    public int CriticalOpen { get; set; }
    public int Fulfilled30 { get; set; }
    public int Bags30 { get; set; }
    public int SmsToday { get; set; }
    public int SmsFailedToday { get; set; }
    public double? ResponseRate { get; set; }
    public double? MedianMinutesToFirstAccept { get; set; }

    public List<string> DayLabels { get; set; } = new();
    public List<int> PostedPerDay { get; set; } = new();
    public List<int> FulfilledPerDay { get; set; } = new();
    public List<GroupStock> Stock { get; set; } = new();
    public List<(string Area, int Donors, int Eligible)> ByArea { get; set; } = new();
    public int Accepted { get; set; }
    public int Declined { get; set; }
    public int NoReply { get; set; }

    public List<BloodRequest> Open { get; set; } = new();
    public List<ActivityLog> Activity { get; set; } = new();
    public List<(ApplicationUser Donor, int Count)> TopDonors { get; set; } = new();
}

public class AdminRequestListViewModel
{
    public List<BloodRequest> Items { get; set; } = new();
    public RequestStatus? Status { get; set; }
    public BloodGroup? Group { get; set; }
    public string? Q { get; set; }
    public Dictionary<RequestStatus, int> Counts { get; set; } = new();
}

public class AdminRequestDetailsViewModel
{
    public BloodRequest Request { get; set; } = null!;
    public List<DonorMatch> NotYetAlerted { get; set; } = new();
    public string ShareText { get; set; } = "";
}

public class AdminDonorListViewModel
{
    public string? Q { get; set; }
    public BloodGroup? Group { get; set; }
    public int? AreaId { get; set; }
    /// <summary>eligible, resting, paused, unverified, inactive</summary>
    public string? Filter { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public int TotalMatching { get; set; }
    public List<(ApplicationUser Donor, Eligibility Elig, bool IsAdmin)> Items { get; set; } = new();
    public IEnumerable<SelectListItem> Areas { get; set; } = Array.Empty<SelectListItem>();
    public int Pages => Math.Max(1, (int)Math.Ceiling(TotalMatching / (double)PageSize));
}

public class AdminDonorDetailsViewModel
{
    public ApplicationUser Donor { get; set; } = null!;
    public Eligibility Eligibility { get; set; } = null!;
    public bool IsAdmin { get; set; }
    public List<DonorAlert> Alerts { get; set; } = new();
    public List<Donation> Donations { get; set; } = new();
    public string? TempPassword { get; set; }
}

public class AdminDonorEditViewModel : ProfileViewModel
{
    public string Id { get; set; } = "";
    [Required(ErrorMessage = PhoneUtil.Message), RegularExpression(PhoneUtil.Pattern, ErrorMessage = PhoneUtil.Message), Display(Name = "Mobile number")]
    public string Phone { get; set; } = "";
    [Display(Name = "Receives alerts")] public bool IsAvailable { get; set; }
    [Display(Name = "Verified")] public bool IsVerified { get; set; }
}

public class RecordDonationViewModel
{
    public string DonorId { get; set; } = "";
    [Required, DataType(DataType.Date), Display(Name = "Date")]
    public DateTime DonatedOn { get; set; } = DateTime.Today;
    [StringLength(150)] public string? Place { get; set; }
    [StringLength(200)] public string? Note { get; set; }
}

public class LogsViewModel
{
    public string Tab { get; set; } = "activity";
    public List<ActivityLog> Activity { get; set; } = new();
    public List<SmsLog> Sms { get; set; } = new();
    public int Page { get; set; } = 1;
    public bool HasMore { get; set; }
    public string SmsProvider { get; set; } = "Log";
}
