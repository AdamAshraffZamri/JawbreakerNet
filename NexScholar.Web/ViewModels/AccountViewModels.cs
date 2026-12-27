using System.ComponentModel.DataAnnotations;

namespace NexScholar.Web.ViewModels;

public class LoginViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
}

public class RegisterViewModel
{
    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(8), DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required, Compare(nameof(Password)), DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ProfileViewModel
{
    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Phone { get; set; }

    [MinLength(8), DataType(DataType.Password)]
    public string? NewPassword { get; set; }

    [Compare(nameof(NewPassword)), DataType(DataType.Password)]
    public string? ConfirmNewPassword { get; set; }
}

public class UserManageViewModel
{
    public int? UserId { get; set; }

    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(150)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Phone { get; set; }

    [Required]
    public int RoleId { get; set; }

    [MinLength(8), DataType(DataType.Password)]
    public string? TempPassword { get; set; }

    [Required]
    public string Status { get; set; } = "Active";
}
