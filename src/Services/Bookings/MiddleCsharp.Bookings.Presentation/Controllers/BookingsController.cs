using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiddleCsharp.Bookings.Application.DTOs;
using MiddleCsharp.Bookings.Application.Services;
using MiddleCsharp.Bookings.Presentation.Authentication;

namespace MiddleCsharp.Bookings.Presentation.Controllers;

[ApiController]
[Route("bookings")]
[Authorize]
public class BookingsController : ControllerBase
{
    private readonly IBookingService _bookingService;

    public BookingsController(IBookingService bookingService)
    {
        _bookingService = bookingService;
    }

    [HttpPost("/events/{id:guid}/book")]
    [ProducesResponseType(
        typeof(BookingInfo),
        StatusCodes.Status202Accepted,
        "application/json")]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status401Unauthorized,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status409Conflict,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status500InternalServerError,
        "application/problem+json")]
    public async Task<ActionResult<BookingInfo>> Book(
        Guid id,
        CancellationToken cancellationToken)
    {
        var booking = await _bookingService.CreateBookingAsync(
            id,
            User.GetUserId(),
            cancellationToken);

        return AcceptedAtAction(
            nameof(GetById),
            new { id = booking.Id },
            booking);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(
        typeof(BookingInfo),
        StatusCodes.Status200OK,
        "application/json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status401Unauthorized,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status403Forbidden,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status404NotFound,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status500InternalServerError,
        "application/problem+json")]
    public async Task<ActionResult<BookingInfo>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var booking = await _bookingService.GetBookingByIdAsync(
            id,
            User.GetUserId(),
            User.IsAdmin(),
            cancellationToken);

        return Ok(booking);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status401Unauthorized,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status403Forbidden,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status404NotFound,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status409Conflict,
        "application/problem+json")]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status500InternalServerError,
        "application/problem+json")]
    public async Task<IActionResult> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        await _bookingService.CancelBookingAsync(
            id,
            User.GetUserId(),
            User.IsAdmin(),
            cancellationToken);

        return NoContent();
    }
}
