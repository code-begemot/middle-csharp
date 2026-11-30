using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MiddleCsharp.Events.Domain.Exceptions;
using MiddleCsharp.Events.Presentation.Middleware;

namespace MiddleCsharp.Events.Tests.Middleware;

public class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_ValidationException_Returns400ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new EventValidationException("Title is required."));

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.Equal(400, problem.Status);
        Assert.Equal("Title is required.", problem.Detail);
        Assert.False(string.IsNullOrWhiteSpace(problem.Extensions["traceId"]?.ToString()));
    }

    [Fact]
    public async Task InvokeAsync_NotFoundException_Returns404ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new EventNotFoundException(Guid.NewGuid()));

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.Equal(404, problem.Status);
        Assert.Contains("was not found", problem.Detail);
    }

    [Fact]
    public async Task InvokeAsync_PayloadTooLarge_Returns413ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(
            new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge));

        // Assert
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.Equal("Payload too large", problem.Title);
        Assert.Equal("Request body is too large.", problem.Detail);
    }

    [Fact]
    public async Task InvokeAsync_UnexpectedException_Returns500WithoutInternalDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new InvalidOperationException("connection string leaked"));

        // Assert
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.Equal(500, problem.Status);
        Assert.DoesNotContain("connection string leaked", problem.Detail);
        Assert.Contains("unexpected error", problem.Detail, StringComparison.OrdinalIgnoreCase);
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
            Request = { Path = "/events" },
            Response = { Body = new MemoryStream() }
        };

        return context;
    }

    private static ProblemDetails Deserialize(string body) =>
        JsonSerializer.Deserialize<ProblemDetails>(
            body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
}
