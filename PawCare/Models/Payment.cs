using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

#nullable disable warnings
namespace PawCare.Models;

public enum PaymentStatus
{
    Pending = 0,
    Paid = 1,
    Failed = 2,
    Refunded = 3
}

public class Payment
{
    [Key, MaxLength(7)]
    public string Id { get; set; }

    [MaxLength(7)]
    public string AppointmentId { get; set; }
    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Appointment Appointments { get; set; }

    [MaxLength(120)]
    public string StripeSessionId { get; set; }
    [MaxLength(120)]
    public string? StripePaymentIntentId { get; set; }

    [Column(TypeName = "decimal(8,2)")]
    public decimal Amount { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? PaidAt { get; set; }
}
