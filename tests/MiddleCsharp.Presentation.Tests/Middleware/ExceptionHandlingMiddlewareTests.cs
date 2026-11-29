using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Domain.Exceptions;
using MiddleCsharp.Presentation.Middleware;

namespace MiddleCsharp.Presentation.Tests.Middleware;

public class ExceptionHandlingMiddlewareTests
{
    private static readonly Guid EventId = Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6");

    [Fact]
    public async Task InvokeAsync_ValidationException_Returns400ProblemDetails()
    {
        // Arrange
        var exception = new EventValidationException("Title is required.");

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal("Validation failed", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal($"/events/{EventId}", problem.Instance);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.1", problem.Type);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task InvokeAsync_NotFoundException_Returns404ProblemDetails()
    {
        // Arrange
        var exception = new EventNotFoundException(EventId);

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
        Assert.Equal("Resource not found", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal($"/events/{EventId}", problem.Instance);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.5", problem.Type);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task InvokeAsync_BookingNotFound_Returns404ProblemDetails()
    {
        // Arrange
        var exception = new BookingNotFoundException(EventId);

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
        Assert.Equal("Resource not found", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.5", problem.Type);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task InvokeAsync_NoAvailableSeats_Returns409ProblemDetails()
    {
        // Arrange
        var exception = new NoAvailableSeatsException();

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
        Assert.Equal("Conflict", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal($"/events/{EventId}", problem.Instance);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.10", problem.Type);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task InvokeAsync_EventAlreadyStarted_Returns400ProblemDetails()
    {
        // Arrange
        var exception = new EventAlreadyStartedException(
            EventId,
            new DateTime(2025, 1, 10, 10, 0, 0));

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal("Validation failed", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.1", problem.Type);
    }

    [Fact]
    public async Task InvokeAsync_UserValidation_Returns400ProblemDetails()
    {
        // Arrange
        var exception = new UserValidationException("Invalid login or password.");

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal("Validation failed", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.1", problem.Type);
    }

    [Fact]
    public async Task InvokeAsync_InvalidCredentials_Returns400ProblemDetails()
    {
        // Arrange
        var exception = new InvalidCredentialsException();

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal("Validation failed", problem.Title);
        Assert.Equal("Invalid login or password.", problem.Detail);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.1", problem.Type);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task InvokeAsync_BookingAccessDenied_Returns403ProblemDetails()
    {
        // Arrange
        var exception = new BookingAccessDeniedException(EventId);

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.Status);
        Assert.Equal("Forbidden", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.4", problem.Type);
    }

    [Theory]
    [MemberData(nameof(ConflictExceptions))]
    public async Task InvokeAsync_BookingConflict_Returns409ProblemDetails(Exception exception)
    {
        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status409Conflict, problem.Status);
        Assert.Equal("Conflict", problem.Title);
        Assert.Equal(exception.Message, problem.Detail);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.10", problem.Type);
    }

    public static TheoryData<Exception> ConflictExceptions => new()
    {
        new ActiveBookingLimitExceededException(EventId, 10),
        new BookingAlreadyCancelledException(EventId),
        new BookingNotCancellableException(EventId, BookingStatus.Rejected),
        new NoAvailableSeatsException()
    };

    [Fact]
    public async Task InvokeAsync_UnexpectedException_Returns500WithoutInternalDetails()
    {
        // Arrange
        var exception = new InvalidOperationException("database password=secret");

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status500InternalServerError, problem.Status);
        Assert.Equal("Internal server error", problem.Title);
        Assert.Equal("An unexpected error occurred while processing the request.", problem.Detail);
        Assert.DoesNotContain("secret", problem.Detail);
        Assert.Equal($"/events/{EventId}", problem.Instance);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.6.1", problem.Type);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task InvokeAsync_RequestTooLarge_Returns413ProblemDetails()
    {
        // Arrange
        var exception = new BadHttpRequestException(
            "Request body too large.",
            StatusCodes.Status413PayloadTooLarge);

        // Act
        var (context, problem) = await InvokeAsync(exception);

        // Assert
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType!);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, problem.Status);
        Assert.Equal("Payload too large", problem.Title);
        Assert.Equal("Request body is too large.", problem.Detail);
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.14", problem.Type);
        Assert.True(problem.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task InvokeAsync_ClientCanceledRequest_DoesNotWriteErrorResponse()
    {
        // Arrange
        var context = CreateContext();
        context.RequestAborted = new CancellationToken(canceled: true);

        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(new OperationCanceledException(context.RequestAborted)),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Null(context.Response.ContentType);
        Assert.Equal(0, context.Response.Body.Length);
    }

    private static DefaultHttpContext CreateContext()
    {
        return new DefaultHttpContext
        {
            Request =
            {
                Method = HttpMethods.Get,
                Path = $"/events/{EventId}"
            },
            Response =
            {
                Body = new MemoryStream()
            }
        };
    }

    private static async Task<(HttpContext Context, ProblemDetails Problem)> InvokeAsync(Exception exception)
    {
        var context = CreateContext();

        var middleware = new ExceptionHandlingMiddleware(
            _ => Task.FromException(exception),
            NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        var problem = await JsonSerializer.DeserializeAsync<ProblemDetails>(
            context.Response.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.NotNull(problem);
        return (context, problem);
    }
}
