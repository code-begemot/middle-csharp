namespace MiddleCsharp.Users.Application.Options;

public sealed class AdminSeedOptions
{
    public const string SectionName = "AdminSeed";
    public const int PasswordMinLength = 12;

    public string Login { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Login) && !string.IsNullOrWhiteSpace(Password);
}
