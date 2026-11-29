using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MiddleCsharp.Application.DTOs;

namespace MiddleCsharp.Tests.DTOs;

public class UtcDateTimeJsonConverterTests
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("2026-11-28T19:46:54Z")]
    [InlineData("2026-11-28T22:46:54+03:00")]
    [InlineData("2026-11-28T19:46:54")]
    public void StartAt_SameInstantInDifferentFormats_IsNormalizedToUtc(string startAt)
    {
        // Act
        var request = Deserialize(startAt, "2026-11-29T00:00:00Z");

        // Assert
        Assert.NotNull(request.StartAt);
        Assert.Equal(DateTimeKind.Utc, request.StartAt.Value.Kind);
        Assert.Equal(
            new DateTime(2026, 11, 28, 19, 46, 54, DateTimeKind.Utc),
            request.StartAt.Value);
    }

    [Fact]
    public void StartAt_InvalidValue_Throws()
    {
        // Act & Assert
        Assert.Throws<JsonException>(() => Deserialize("not-a-date", "2026-11-29T00:00:00Z"));
    }

    [Fact]
    public void MixedFormats_EndAfterStart_IsValid()
    {
        // Arrange: 2026-11-28T22:46:54+03:00 is 19:46:54Z, earlier than 20:00:00Z.
        var request = Deserialize(
            startAt: "2026-11-28T22:46:54+03:00",
            endAt: "2026-11-28T20:00:00Z");

        // Act
        var results = Validate(request);

        // Assert
        Assert.Empty(results);
    }

    [Fact]
    public void MixedFormats_EndBeforeStart_IsInvalid()
    {
        // Arrange: 2026-11-28T22:46:54+03:00 is 19:46:54Z, later than 18:00:00Z.
        var request = Deserialize(
            startAt: "2026-11-28T22:46:54+03:00",
            endAt: "2026-11-28T18:00:00Z");

        // Act
        var results = Validate(request);

        // Assert
        Assert.Contains(
            results,
            result => result.ErrorMessage == "EndAt must be later than StartAt.");
    }

    private static CreateEventRequest Deserialize(string startAt, string endAt)
    {
        var json = $$"""
        {
            "title": "Meeting",
            "startAt": "{{startAt}}",
            "endAt": "{{endAt}}",
            "totalSeats": 10
        }
        """;

        var request = JsonSerializer.Deserialize<CreateEventRequest>(json, JsonOptions);
        Assert.NotNull(request);

        return request;
    }

    private static List<ValidationResult> Validate(CreateEventRequest request)
    {
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            results,
            validateAllProperties: true);

        return results;
    }
}
