using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace TRUST.Models
{
    public class Register
    {
        // ======================
        // BASIC INFO
        // ======================

        [Required(ErrorMessage = "First name is required")]
        [MinLength(2, ErrorMessage = "First name must be at least 2 characters")]
        [RegularExpression(@"^[a-zA-Z\s]+$", ErrorMessage = "First name must contain only letters")]
        public string FirstName { get; set; }

        [Required(ErrorMessage = "Last name is required")]
        [MinLength(2, ErrorMessage = "Last name must be at least 2 characters")]
        [RegularExpression(@"^[a-zA-Z\s]+$", ErrorMessage = "Last name must contain only letters")]
        public string LastName { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Enter a valid email address")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Phone number is required")]
        [RegularExpression(@"^(\+27|0)[6-8][0-9]{8}$", ErrorMessage = "Enter a valid South African phone number")]
        public string PhoneNumber { get; set; }


        // ======================
        // PASSWORD
        // ======================

        [Required(ErrorMessage = "Password is required")]
        [DataType(DataType.Password)]
        [MinLength(8, ErrorMessage = "Password must be at least 8 characters")]
        public string Password { get; set; }

        [Required(ErrorMessage = "Confirm your password")]
        [DataType(DataType.Password)]
        [Compare("Password", ErrorMessage = "Passwords do not match")]
        public string ConfirmPassword { get; set; }


        // ======================
        // PROFILE
        // ======================

        public IFormFile? ProfilePicture { get; set; }

        [MaxLength(300, ErrorMessage = "Bio must be under 300 characters")]
        public string? Bio { get; set; }


        // ======================
        // IDENTITY VERIFICATION
        // ======================

      //  [Required(ErrorMessage = "Choose an ID type")]
      //  public string IdType { get; set; }   // "SA_ID", "Passport" or "None"

       // public string? IdNumber { get; set; }

      //  [Required(ErrorMessage = "Selfie with ID is required")]
       // public IFormFile SelfieWithId { get; set; }

        // Optional extra ID upload
       // public IFormFile? IdDocument { get; set; }


        // ======================
        // STORAGE URLS
        // ======================

        public string? ProfileImageUrl { get; set; }

       // public string? SelfieImageUrl { get; set; }

       // public string? IdDocumentUrl { get; set; }


        // ======================
        // AI VERIFICATION
        // ======================

        [Range(0, 100)]
        public double FaceMatchScore { get; set; } = 0;

        public bool IsVerified { get; set; } = false;

        public string UserRole { get; set; }
        // ======================
        // LOCATION
        // ======================

        [Required(ErrorMessage = "Location is required")]
        [MinLength(3, ErrorMessage = "Enter a valid location")]
        public string Location { get; set; }
    }
}
