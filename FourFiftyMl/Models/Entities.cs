using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FourFiftyMl.Models;

public enum BloodGroup
{
    [Display(Name = "A+")] APositive = 1,
    [Display(Name = "A−")] ANegative = 2,
    [Display(Name = "B+")] BPositive = 3,
    [Display(Name = "B−")] BNegative = 4,
    [Display(Name = "O+")] OPositive = 5,
    [Display(Name = "O−")] ONegative = 6,
    [Display(Name = "AB+")] ABPositive = 7,
    [Display(Name = "AB−")] ABNegative = 8
}

public enum Gender { Male = 1, Female = 2 }

public enum Urgency
{
    [Display(Name = "Critical")] Critical = 1,
    [Display(Name = "Urgent")] Urgent = 2,
    [Display(Name = "Planned")] Planned = 3
}

public enum RequestStatus { Open = 1, Fulfilled = 2, Cancelled = 3, Expired = 4 }

public enum AlertResponse { Pending = 0, Accepted = 1, Declined = 2, Donated = 3 }

public enum TransportType { Rickshaw = 1, Bike = 2, Bus = 3, CNG = 4, Car = 5 }

public enum TravelChoice { NotChosen = 0, NoFare = 1, Fare = 2, Pickup = 3 }

/// <summary>One-way fare set by admin. HospitalId null = default for "Other" hospitals.</summary>
public class HospitalFare
{
    public int Id { get; set; }
    public int? HospitalId { get; set; }
    public Hospital? Hospital { get; set; }
    public TransportType Transport { get; set; }
    public int OneWay { get; set; }
}

/// <summary>A registered user. Every user is a potential donor; admins also get the Admin role.</summary>
public class ApplicationUser : IdentityUser
{
    [MaxLength(100)] public string FullName { get; set; } = "";
    public BloodGroup BloodGroup { get; set; }
    public Gender Gender { get; set; } = Gender.Male;
    public DateTime DateOfBirth { get; set; }
    public int WeightKg { get; set; }
    public int? AreaId { get; set; }
    public Area? Area { get; set; }
    [MaxLength(200)] public string? Address { get; set; }
    public DateTime? LastDonationDate { get; set; }
    /// <summary>Donor wants to receive alerts.</summary>
    public bool IsAvailable { get; set; } = true;
    /// <summary>Admin has checked the donor (phone call / NID).</summary>
    public bool IsVerified { get; set; }
    /// <summary>Admin can deactivate a donor (spam, medical reasons).</summary>
    public bool IsActive { get; set; } = true;
    public bool HealthDeclaration { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Donation> Donations { get; set; } = new List<Donation>();
    public ICollection<DonorAlert> Alerts { get; set; } = new List<DonorAlert>();

    public int Age => DateOfBirth == default ? 0 : (int)((DateTime.UtcNow - DateOfBirth).TotalDays / 365.25);
}

/// <summary>A block / mahalla inside the ward. X/Y are positions on the ward map (1 unit ≈ 3.45 m).</summary>
public class Area
{
    public int Id { get; set; }
    [Required, MaxLength(80)] public string Name { get; set; } = "";
    [MaxLength(80), Display(Name = "Name (Bangla)")] public string? NameBn { get; set; }
    [Range(0, 2000), Display(Name = "Map X")] public int MapX { get; set; }
    [Range(0, 2000), Display(Name = "Map Y")] public int MapY { get; set; }
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
}

public class Hospital
{
    public int Id { get; set; }
    [Required, MaxLength(150)] public string Name { get; set; } = "";
    [MaxLength(200)] public string? Address { get; set; }
    [MaxLength(30)] public string? Phone { get; set; }
    [Display(Name = "Distance from ward (km)")] public double? DistanceKm { get; set; }
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
}

[Index(nameof(TrackingCode), IsUnique = true)]
public class BloodRequest
{
    public int Id { get; set; }
    [MaxLength(12)] public string TrackingCode { get; set; } = "";
    [MaxLength(100)] public string PatientName { get; set; } = "";
    public int? PatientAge { get; set; }
    public BloodGroup BloodGroup { get; set; }
    public int Units { get; set; } = 1;
    public Urgency Urgency { get; set; } = Urgency.Urgent;
    public int? HospitalId { get; set; }
    public Hospital? Hospital { get; set; }
    [MaxLength(150)] public string? HospitalOther { get; set; }
    public int? AreaId { get; set; }
    public Area? Area { get; set; }
    [MaxLength(60)] public string Reason { get; set; } = "";
    public DateTime NeededBy { get; set; }
    [MaxLength(100)] public string ContactName { get; set; } = "";
    [MaxLength(20)] public string ContactPhone { get; set; } = "";
    [MaxLength(500)] public string? Note { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Open;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAt { get; set; }
    public DateTime? LastEscalatedAt { get; set; }
    [MaxLength(450)] public string? RequestedByUserId { get; set; }

    public bool OffersFare { get; set; }
    public bool OffersPickup { get; set; }
    /// <summary>Bit per TransportType (1 << value) the family chose to pay for. 0 with OffersFare = older requests: all.</summary>
    public int OfferedTransports { get; set; }

    public bool OffersTransport(TransportType t) => OffersFare && (OfferedTransports == 0 || (OfferedTransports & (1 << (int)t)) != 0);

    public ICollection<DonorAlert> Alerts { get; set; } = new List<DonorAlert>();

    public string HospitalName => Hospital?.Name ?? HospitalOther ?? "Not specified";
    public int AcceptedCount => Alerts.Count(a => a.Response is AlertResponse.Accepted or AlertResponse.Donated);
}

/// <summary>One alert (SMS + in-app) sent to one donor for one request, and the donor's reply.</summary>
[Index(nameof(BloodRequestId), nameof(DonorId), IsUnique = true)]
public class DonorAlert
{
    public int Id { get; set; }
    public int BloodRequestId { get; set; }
    public BloodRequest? BloodRequest { get; set; }
    [MaxLength(450)] public string DonorId { get; set; } = "";
    public ApplicationUser? Donor { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public AlertResponse Response { get; set; } = AlertResponse.Pending;
    public DateTime? RespondedAt { get; set; }
    public int DistanceMeters { get; set; }
    public bool IsRead { get; set; }
    /// <summary>When a coordinator opened WhatsApp for this alert (not proof it was sent).</summary>
    public DateTime? WhatsAppSentAt { get; set; }

    public TravelChoice Travel { get; set; }
    public TransportType? Transport { get; set; }
    /// <summary>Round trip (2 x one-way), saved when the donor accepts.</summary>
    public int FareAmount { get; set; }
    [MaxLength(100)] public string? PickupPoint { get; set; }
    /// <summary>Donor confirmed the fare or pickup was received.</summary>
    public bool TravelReceived { get; set; }
    /// <summary>When the donation was recorded and the fare became due.</summary>
    public DateTime? FareDueAt { get; set; }
    /// <summary>When the family said they paid the fare.</summary>
    public DateTime? FamilyPaidAt { get; set; }
    /// <summary>Settled only when the family says paid and the donor says received (or the admin settled it).</summary>
    public bool FarePaid => FamilyPaidAt != null && TravelReceived;

    public string TravelText => Travel switch
    {
        TravelChoice.Fare => $"{Transport} fare {FareAmount} Tk (round trip)",
        TravelChoice.Pickup => "Pickup and drop needed",
        TravelChoice.NoFare => "No fare needed",
        _ => "-"
    };
}

public class Donation
{
    public int Id { get; set; }
    [MaxLength(450)] public string DonorId { get; set; } = "";
    public ApplicationUser? Donor { get; set; }
    public int? BloodRequestId { get; set; }
    public BloodRequest? BloodRequest { get; set; }
    public DateTime DonatedOn { get; set; } = DateTime.UtcNow;
    public int Units { get; set; } = 1;
    [MaxLength(150)] public string? Place { get; set; }
    [MaxLength(200)] public string? Note { get; set; }
}

public class ActivityLog
{
    public int Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// <summary>request, ok, info, warn</summary>
    [MaxLength(10)] public string Kind { get; set; } = "info";
    [MaxLength(400)] public string Message { get; set; } = "";
}

public class SmsLog
{
    public int Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    [MaxLength(20)] public string To { get; set; } = "";
    [MaxLength(640)] public string Message { get; set; } = "";
    public bool Success { get; set; }
    [MaxLength(300)] public string? Error { get; set; }
    [MaxLength(30)] public string Provider { get; set; } = "";
}