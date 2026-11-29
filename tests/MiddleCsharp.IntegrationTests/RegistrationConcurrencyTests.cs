using MiddleCsharp.Application.Exceptions;
using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Infrastructure.Persistence;
using MiddleCsharp.Infrastructure.Persistence.Repositories;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class RegistrationConcurrencyTests : RepositoryTestBase
{
    public RegistrationConcurrencyTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task TwoContextsSavingSameLogin_OneSucceedsAndOneFails()
    {
        // Arrange
        const string login = "concurrent";

        await using var firstContext = CreateContext();
        await using var secondContext = CreateContext();

        var firstRepository = new UserRepository(firstContext);
        var secondRepository = new UserRepository(secondContext);
        var firstUnitOfWork = new UnitOfWork(firstContext);
        var secondUnitOfWork = new UnitOfWork(secondContext);

        await firstRepository.AddAsync(User.Create(login, "TEST-PASSWORD-HASH"));
        await secondRepository.AddAsync(User.Create(login, "TEST-PASSWORD-HASH"));

        // Act
        await firstUnitOfWork.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<DuplicateKeyException>(
            () => secondUnitOfWork.SaveChangesAsync());

        // Assert
        Assert.Equal("IX_users_login", exception.ConstraintName);

        await using var verificationContext = CreateContext();
        var stored = await new UserRepository(verificationContext).GetByLoginAsync(login);
        Assert.NotNull(stored);
    }
}
