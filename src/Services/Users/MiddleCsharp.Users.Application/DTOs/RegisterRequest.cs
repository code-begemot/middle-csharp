using System.ComponentModel.DataAnnotations;
using MiddleCsharp.Users.Domain.Entities;
using MiddleCsharp.Users.Domain.Enums;

namespace MiddleCsharp.Users.Application.DTOs;

public class RegisterRequest
{
    [Required(ErrorMessage = "Login is required.")]
    [StringLength(
        UserConstraints.LoginMaxLength,
        MinimumLength = UserConstraints.LoginMinLength,
        ErrorMessage = "Login must be between 3 and 50 characters long.")]
    public string Login { get; set; } = null!;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(
        UserConstraints.PasswordMaxLength,
        MinimumLength = UserConstraints.PasswordMinLength,
        ErrorMessage = "Password must be between 6 and 100 characters long.")]
    public string Password { get; set; } = null!;

    [EnumDataType(typeof(UserRole), ErrorMessage = "Role is invalid.")]
    public UserRole? Role { get; set; }
}
