namespace MiddleCsharp.Users.Domain.Entities;

public static class UserConstraints
{
    public const int LoginMinLength = 3;
    public const int LoginMaxLength = 50;
    public const int PasswordMinLength = 6;
    public const int PasswordMaxLength = 100;

    // PBKDF2-хеш вместе с параметрами занимает около 100 символов; запас оставлен
    // на увеличение числа итераций без новой миграции.
    public const int PasswordHashMaxLength = 256;
}
