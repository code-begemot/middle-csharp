using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiddleCsharp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeUserLogins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Logins are compared and stored in lower case from now on. Existing rows
            // from earlier runs may still contain upper-case characters.
            migrationBuilder.Sql("UPDATE users SET login = lower(login);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The original letter case cannot be restored; nothing to do.
        }
    }
}
