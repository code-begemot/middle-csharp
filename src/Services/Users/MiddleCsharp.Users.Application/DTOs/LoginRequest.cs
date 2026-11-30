using System.ComponentModel.DataAnnotations;

namespace MiddleCsharp.Users.Application.DTOs;

public class LoginRequest
{
    [Required(ErrorMessage = "Login is required.")]
    public string Login { get; set; } = null!;

    [Required(ErrorMessage = "Password is required.")]
    public string Password { get; set; } = null!;
}
