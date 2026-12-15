using System.ComponentModel.DataAnnotations;
using TRUST.Services;

namespace TRUST.Models
{
    public class SafetyCheckerViewModel
    {
        [StringLength(3000, ErrorMessage = "That's too long. Paste up to 3000 characters.")]
        public string Text { get; set; } = "";
        public bool RequiresLogin { get; set; }
        public ScamAnalysis? Result { get; set; }
    }
}
