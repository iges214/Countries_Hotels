using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations.Schema;

namespace NoName_Hotel.Domain.Entities.Models
   
{
    public class ApplicationUser : IdentityUser
    {
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        // Null preserves old sessions; set only after this account changes credentials.
        public DateTime? CredentialsChangedAtUtc { get; set; }

        [NotMapped]
        public string FullName => $"{LastName}, {FirstName}";
    }
}
