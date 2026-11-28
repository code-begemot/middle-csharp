namespace MiddleCsharp.Application.DTOs;

public sealed record AuthToken(string AccessToken, DateTime ExpiresAt);
