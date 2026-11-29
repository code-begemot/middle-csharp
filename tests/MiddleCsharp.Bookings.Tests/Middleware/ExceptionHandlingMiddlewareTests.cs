using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MiddleCsharp.Bookings.Domain.Exceptions;
using MiddleCsharp.Bookings.Presentation.Middleware;

namespace MiddleCsharp.Bookings.Tests.Middleware;

public class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_AccessDenied_Returns403ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new BookingAccessDeniedException(Guid.NewGuid()));

        // Assert
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.Equal(403, problem.Status);
        Assert.Contains("do not have access", problem.Detail);
    }

    [Fact]
    public async Task InvokeAsync_NotFoundException_Returns404ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new BookingNotFoundException(Guid.NewGuid()));

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Equal(404, Deserialize(body).Status);
    }

    [Fact]
    public async Task InvokeAsync_Conflict_Returns409ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(
            new ActiveBookingLimitExceededException(Guid.NewGuid(), 10));

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        Assert.Equal(409, Deserialize(body).Status);
    }

    [Fact]
    public async Task InvokeAsync_Validation_Returns400ProblemDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new BookingValidationException("EventId is required."));

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        Assert.Equal(400, Deserialize(body).Status);
    }

    [Fact]
    public async Task InvokeAsync_UnexpectedException_Returns500WithoutInternalDetails()
    {
        // Act
        var (context, body) = await InvokeAsync(new InvalidOperationException("kafka password leaked"));

        // Assert
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        var problem = Deserialize(body);
        Assert.DoesNotContain("kafka password leaked", problem.Detail);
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
            Request = { Path = "/bookings" },
            Response = { Body = new MemoryStream() }
        };

        return context;
    }

    private static ProblemDetails Deserialize(string body) =>
        JsonSerializer.Deserialize<ProblemDetails>(
            body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
}
