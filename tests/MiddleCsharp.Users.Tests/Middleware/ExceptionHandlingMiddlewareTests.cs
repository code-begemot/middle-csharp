using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MiddleCsharp.Users.Application.Exceptions;
using MiddleCsharp.Users.Domain.Exceptions;
using MiddleCsharp.Users.Presentation.Middleware;

namespace MiddleCsharp.Users.Tests.Middleware;

public class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_ValidationException_Returns400ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new UserValidationException("Login is already taken."));

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.Equal(400, problem.Status);
        Assert.Equal("Login is already taken.", problem.Detail);
    }

    [Fact]
    public async Task InvokeAsync_InvalidCredentials_Returns400ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new InvalidCredentialsException());

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("Invalid login or password.", Deserialize(body).Detail);
    }

    [Fact]
    public async Task InvokeAsync_DuplicateKey_Returns409ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new DuplicateKeyException("IX_users_login"));

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        Assert.Equal(409, Deserialize(body).Status);
    }

    [Fact]
    public async Task InvokeAsync_UnexpectedException_Returns500WithoutInternalDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new InvalidOperationException("pbkdf2 key leaked"));

        // Assert
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.DoesNotContain("pbkdf2 key leaked", problem.Detail);
    }

    [Fact]
    public async Task InvokeAsync_ClientCancellation_WritesNoResponse()
    {
        // Arrange
        var context = CreateContext();
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();
        context.RequestAborted = cancellationTokenSource.Token;

        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new OperationCanceledException(),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        Assert.Equal(0, context.Response.Body.Length);
    }

    private static async Task<(HttpContext Context, string Body)> InvokeAsync(Exception exception)
    {
        var context = CreateContext();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw exception,
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return (context, await reader.ReadToEndAsync());
    }

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext
        {
            Request = { Path = "/auth/login" },
            Response = { Body = new MemoryStream() }
        };

        return context;
    }

    private static ProblemDetails Deserialize(string body) =>
        JsonSerializer.Deserialize<ProblemDetails>(
            body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
}
