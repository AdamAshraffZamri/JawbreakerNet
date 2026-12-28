using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class User
{
    //primary key
    public int UserId { get; set; }

    // foreign key
    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;

    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    //optional phone number(user decide nak bagi atau tak)
    [MaxLength(20)]
    public string? Phone { get; set; }

    [Required, MaxLength(255)]
    public string PasswordHash { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    public string Status { get; set; } = "Active";//user default status is active

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;// using UTC because we want to store the information

    public ICollection<Notification> Notifications { get; set; } = new List<Notification>(); 
}

