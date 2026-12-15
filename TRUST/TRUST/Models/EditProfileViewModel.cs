using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace TRUST.Models
{
    public class EditProfileViewModel
    {
        [Required(ErrorMessage = "First name is required")]
        [RegularExpression(@"^[a-zA-Z\s]{2,}$", ErrorMessage = "First name must be letters only (at least 2)")]
        public string FirstName { get; set; } = "";

        [Required(ErrorMessage = "Last name is required")]
        [RegularExpression(@"^[a-zA-Z\s]{2,}$", ErrorMessage = "Last name must be letters only (at least 2)")]
        public string LastName { get; set; } = "";

        // shown but not editable (changing it needs a separate, safer flow)
        public string? Email { get; set; }

        [Required(ErrorMessage = "Phone number is required")]
        [RegularExpression(@"^(\+27|0)[6-8][0-9]{8}$", ErrorMessage = "Enter a valid South African phone number")]
        public string PhoneNumber { get; set; } = "";

        [MaxLength(300, ErrorMessage = "Bio must be under 300 characters")]
        public string? Bio { get; set; }

        [Required(ErrorMessage = "Location is required")]
        [MinLength(3, ErrorMessage = "Enter a valid location")]
        public string Location { get; set; } = "";

        public IFormFile? ProfilePicture { get; set; }

        public string? ExistingProfileImageUrl { get; set; }
    }
}
