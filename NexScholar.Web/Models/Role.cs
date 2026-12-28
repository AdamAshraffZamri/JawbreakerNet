using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.Models;

public class Role
{
    // primary key
    public int RoleId { get; set; }

    // role name unique and required
    [Required, MaxLength(30)]
    public string RoleName { get; set; } = string.Empty;

    // how the user get the role
    public ICollection<User> Users { get; set; } = new List<User>();

}
