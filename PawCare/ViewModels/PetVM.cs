#nullable disable warnings
namespace PawCare.ViewModels;

public class PetVM
{
    public string? Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; }

    [Required, RegularExpression("^(Dog|Cat)$", ErrorMessage = "Please choose dog or cat.")]
    public string Type { get; set; }

    [Required, RegularExpression("^(Male|Female)$", ErrorMessage = "Please choose male or female.")]
    public string Gender { get; set; }

    [Required, MaxLength(50)]
    public string Breed { get; set; }

    // New photos (the file input is multi-select)
    [Display(Name = "Photos")]
    public List<IFormFile> Photos { get; set; } = [];

    // Edit page only: ids of existing photos ticked "remove"
    public List<int> RemovePhotoIds { get; set; } = [];
}