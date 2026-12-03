using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

#nullable disable warnings

namespace PawCare.Models;

public class ServicePackage
{
    [MaxLength(7)]
    public String Id { get; set; }
    [Required, MaxLength(100)]
    public String Name { get; set; }
    [MaxLength(200)]
    public String? Description { get; set; }
    [Column(TypeName = "decimal(8, 2)")]
    public decimal Price { get; set; }
    public int Duration { get; set; } //minutes
    [Required, MaxLength(4)]
    public string CategoryId { get; set; }
    public Category Category { get; set; } 

}

