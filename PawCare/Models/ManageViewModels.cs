using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Text.RegularExpressions;

namespace PawCare.Models;

public static class Ids
{
    // "C000012" -> "C000013". last == null means no rows yet.
    public static string Next(string? last, char prefix)
    {
        var n = last == null ? 0 : int.Parse(last[1..]);
        return $"{prefix}{n + 1:D6}";
    }
}

public static class PasswordCheck
{
    public static string? Validate(string? pw, bool required)
    {
        if (string.IsNullOrEmpty(pw)) return required ? "Password is required." : null;
        if (pw.Length < 8 || pw.Length > 100) return Rules.PasswordLengthMessage;
        if (!Regex.IsMatch(pw, Rules.PasswordPattern)) return Rules.PasswordMessage;
        return null;
    }
}

public class AppointmentRowVM
{
    public string Id { get; set; } = "";
    public DateTime StartTime { get; set; }
    public string CustomerName { get; set; } = "";
    public string PetName { get; set; } = "";
    public string StaffName { get; set; } = "";
    public string Service { get; set; } = "";
    public decimal Price { get; set; }
    public AppointmentStatus Status { get; set; }
}

public class DashboardVM
{
    public int Customers { get; set; }
    public int Pets { get; set; }
    public int Staff { get; set; }
    public int Products { get; set; }
    public int TodayAppointments { get; set; }
    public int PendingPayments { get; set; }
    public decimal RevenueThisMonth { get; set; }
    public List<AppointmentRowVM> Next { get; set; } = [];
    public decimal ServiceRevenueThisMonth { get; set; }
    public decimal ProductRevenueThisMonth { get; set; }
}

public class CustomerRowVM
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public bool EmailConfirmed { get; set; }
    public int PetCount { get; set; }
    public int AppointmentCount { get; set; }
}

public class CustomerFormVM
{
    public string? Id { get; set; }

    [Required, StringLength(50, MinimumLength = 3)]
    [RegularExpression(Rules.UsernamePattern, ErrorMessage = Rules.UsernameMessage)]
    public string Name { get; set; } = "";

    [Required, EmailAddress, StringLength(100)]
    public string Email { get; set; } = "";

    [StringLength(20, ErrorMessage = "Phone number is too long.")]
    [RegularExpression(@"^[+0-9 \-]*$", ErrorMessage = "Use digits, spaces, - and a leading + only.")]
    public string? Phone { get; set; }

    [Display(Name = "Email verified")]
    public bool EmailConfirmed { get; set; } = true;

    [DataType(DataType.Password)]
    public string? Password { get; set; }
}

public class ManagePetVM
{
    public string? Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = "";

    [Required, RegularExpression("^(Dog|Cat)$", ErrorMessage = "Please choose dog or cat.")]
    public string Type { get; set; } = "";

    [Required, RegularExpression("^(Male|Female)$", ErrorMessage = "Please choose male or female.")]
    public string Gender { get; set; } = "";

    [Required, MaxLength(50)]
    public string Breed { get; set; } = "";

    [Required(ErrorMessage = "Please choose an owner.")]
    [Display(Name = "Owner")]
    public string? CustomerId { get; set; }

    public string? OwnerName { get; set; }
    public List<SelectListItem> Owners { get; set; } = [];
}

public class StaffFormVM
{
    public string? Id { get; set; }

    [Required, StringLength(100, MinimumLength = 2)]
    [Display(Name = "Full name")]
    public string Name { get; set; } = "";

    [Required, EmailAddress, StringLength(100)]
    public string Email { get; set; } = "";

    [StringLength(20, ErrorMessage = "Phone number is too long.")]
    [RegularExpression(@"^[+0-9 \-]*$", ErrorMessage = "Use digits, spaces, - and a leading + only.")]
    public string? Phone { get; set; }

    [Required, RegularExpression("^(Staff|Admin)$", ErrorMessage = "Invalid role.")]
    public string Role { get; set; } = AppRoles.Staff;

    [DataType(DataType.Password)]
    public string? Password { get; set; }

    public bool CanSetRole { get; set; }
}

public class AppointmentFormVM
{
    public string? Id { get; set; }

    [Required(ErrorMessage = "Please choose a pet.")]
    [Display(Name = "Pet")]
    public string? PetId { get; set; }

    [Required(ErrorMessage = "Please choose a service.")]
    [Display(Name = "Service package")]
    public string? ServicePackageId { get; set; }

    [Required(ErrorMessage = "Please choose a staff member.")]
    [Display(Name = "Staff")]
    public string? StaffId { get; set; }

    [Required(ErrorMessage = "Please choose a date and time.")]
    [Display(Name = "Start time")]
    public DateTime? StartTime { get; set; }

    public AppointmentStatus Status { get; set; } = AppointmentStatus.Confirmed;

    [MaxLength(300)]
    public string? Notes { get; set; }

    [MaxLength(300)]
    [Display(Name = "Cancellation reason")]
    public string? CancelReason { get; set; }

    // edit mode: read-only labels
    public string? PetLabel { get; set; }
    public string? PackageLabel { get; set; }

    public List<SelectListItem> Pets { get; set; } = [];
    public List<SelectListItem> Packages { get; set; } = [];
    public List<SelectListItem> Staff { get; set; } = [];
}

public class ManageAppointmentDetailVM
{
    public string Id { get; set; } = "";
    public string CustomerId { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public string? CustomerPhone { get; set; }
    public string PetName { get; set; } = "";
    public string StaffName { get; set; } = "";
    public string Service { get; set; } = "";
    public int Duration { get; set; }
    public decimal Price { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public AppointmentStatus Status { get; set; }
    public string? Notes { get; set; }
    public string? CancelReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public PaymentStatus? PaymentStatus { get; set; }
}

public class ProductFormVM
{
    public string? Id { get; set; }

    [Required, StringLength(100, MinimumLength = 2)]
    [Display(Name = "Product name")]
    public string Name { get; set; } = "";

    [MaxLength(200)]
    public string? Description { get; set; }

    [Range(0.01, 100000, ErrorMessage = "Price must be at least 0.01.")]
    [DataType(DataType.Currency)]
    public decimal Price { get; set; }

    [Range(0, 100000, ErrorMessage = "Stock cannot be negative.")]
    public int Stock { get; set; }

    [Required(ErrorMessage = "Please choose a category.")]
    [Display(Name = "Category")]
    public string? CategoryId { get; set; }

    [Display(Name = "Product image (PNG/JPG, optional)")]
    public IFormFile? Photo { get; set; }

    [Display(Name = "3D model (.glb, optional)")]
    public IFormFile? ModelFile { get; set; }

    public List<SelectListItem> Categories { get; set; } = [];
}