namespace MiddleCsharp.Users.Application.DTOs;

public class LoginResponse
{
    public string AccessToken { get; init; } = null!;
    public string TokenType { get; init; } = "Bearer";
    public DateTime ExpiresAt { get; init; }
}
