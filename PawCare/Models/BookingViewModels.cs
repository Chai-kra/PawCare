using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

#nullable disable warnings
namespace PawCare.Models;

public class BookingDateAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (value is DateTime d)
        {
            if (d.Date < DateTime.Today)
                return new ValidationResult("Appointment date cannot be in the past.");
            if (d.Date > DateTime.Today.AddDays(BookingRules.MaxAdvanceDays))
                return new ValidationResult($"Appointments can only be booked up to {BookingRules.MaxAdvanceDays} days ahead.");
        }
        return ValidationResult.Success;   // [Required] handles null
    }
}

public class PackageOptionVM
{
    public string Id { get; set; }
    public string Name { get; set; }
    public decimal Price { get; set; }
    public int Duration { get; set; }
}

public class BookingVM
{
    // One of the signed-in customer's own pets (ownership is re-checked on POST).
    [Required(ErrorMessage = "Please choose your buddy.")]
    [Display(Name = "Your buddy")]
    public string? PetId { get; set; }

    [Required(ErrorMessage = "Please select a service package.")]
    [Display(Name = "Service package")]
    public string? ServicePackageId { get; set; }

    [Display(Name = "Preferred staff")]
    public string? StaffId { get; set; }   // null/empty = any available

    [Required(ErrorMessage = "Please select a date.")]
    [DataType(DataType.Date)]
    [BookingDate]
    public DateTime? Date { get; set; }

    [Required(ErrorMessage = "Please select a time slot.")]
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Invalid time slot.")]
    public string? SlotTime { get; set; }   // "HH:mm", set by booking.js

    [MaxLength(300, ErrorMessage = "Notes cannot exceed 300 characters.")]
    [Display(Name = "Notes for the groomer (optional)")]
    public string? Notes { get; set; }

    public List<SelectListItem> Pets { get; set; } = [];
    public List<SelectListItem> Staff { get; set; } = [];
    public List<PackageOptionVM> Packages { get; set; } = [];
}

public class AppointmentListVM // cancelling bookings, viewing upcoming/past appointments, etc.
{
    public bool IsUpcoming => StartTime >= DateTime.Now && (Status is AppointmentStatus.PendingPayment or AppointmentStatus.Confirmed);
    public bool IsCancelled => Status is AppointmentStatus.Cancelled or AppointmentStatus.Expired;
    public bool IsPast => !IsUpcoming && !IsCancelled;
    public string Id { get; set; }
    public DateTime StartTime { get; set; }
    public string PetName { get; set; }
    public string StaffName { get; set; }
    public string Name { get; set; }
    public decimal Price { get; set; }
    public AppointmentStatus Status { get; set; }
    public bool CanCancel { get; set; }
}

public class AppointmentListPageVM
{
    public string Tab { get; set; } = "upcoming";
    public string? Q { get; set; }
    public AppointmentStatus? Status { get; set; }
    public string? Pet { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }

    [BindNever] public List<AppointmentListVM> Matches { get; set; } = [];
    [BindNever] public SelectList Pets { get; set; } = new(Array.Empty<string>());

    public int Upcoming => Matches.Count(a => a.IsUpcoming);
    public int Past => Matches.Count(a => a.IsPast);
    public int Cancelled => Matches.Count(a => a.IsCancelled);

    public bool HasFilter => !string.IsNullOrWhiteSpace(Q) || Status != null || !string.IsNullOrEmpty(Pet)
                             || FromDate != null || ToDate != null;

    public List<AppointmentListVM> Rows => (Tab switch
    {
        "past" => Matches.Where(a => a.IsPast).OrderByDescending(a => a.StartTime),
        "cancelled" => Matches.Where(a => a.IsCancelled).OrderByDescending(a => a.StartTime),
        "all" => Matches.OrderByDescending(a => a.StartTime),
        _ => Matches.Where(a => a.IsUpcoming).OrderBy(a => a.StartTime)
    }).ToList();
}

public class AppointmentDetailVM
{
    public string Id { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public string PetName { get; set; }
    public string StaffName { get; set; }
    public string Name { get; set; }
    public int Duration { get; set; }
    public decimal Price { get; set; }
    public AppointmentStatus Status { get; set; }
    public string? Notes { get; set; }
    public string? CancelReason { get; set; }
    public bool CanCancel { get; set; }
}

public class CancelVM
{
    public string Id { get; set; } = "";

    [Required(ErrorMessage = "Please tell us why you are cancelling.")]
    [StringLength(300, MinimumLength = 5, ErrorMessage = "Reason must be 5 to 300 characters.")]
    [Display(Name = "Reason for cancellation")]
    public string Reason { get; set; } = "";

    // display only (default value needed, or MVC treats it as a missing required value)
    public string PetName { get; set; } = "";
    public DateTime StartTime { get; set; }
}

public class ReceiptVM
{
    public string ReceiptNo { get; set; } = "";
    public string AppointmentId { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public string PetName { get; set; } = "";
    public string StaffName { get; set; } = "";
    public string Name { get; set; } = "";
    public int Duration { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidAt { get; set; }
}