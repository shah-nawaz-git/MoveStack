using FluentValidation.Results;
using MoveStack.Application.Common;

namespace MoveStack.Api.Infrastructure;

public static class ApiResultMapper
{
    public static IResult FromError(ApplicationError error) => error.Kind switch
    {
        ErrorKind.NotFound => Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            type: ProblemTypes.NotFound,
            title: "The requested resource was not found."),
        ErrorKind.Unauthorized => Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            type: ProblemTypes.Unauthorized,
            title: "Authentication or a guest session is required."),
        ErrorKind.Conflict => Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            type: ProblemTypes.Conflict,
            title: "The resource has changed.",
            extensions: new Dictionary<string, object?> { ["currentVersion"] = error.CurrentVersion }),
        ErrorKind.Validation => Results.ValidationProblem(
            error.Errors ?? new Dictionary<string, string[]>(),
            statusCode: StatusCodes.Status400BadRequest,
            type: ProblemTypes.Validation,
            title: "One or more validation errors occurred."),
        ErrorKind.UnprocessableLayout => Results.ValidationProblem(
            error.Errors ?? new Dictionary<string, string[]>(),
            statusCode: StatusCodes.Status422UnprocessableEntity,
            type: ProblemTypes.InvalidLayout,
            title: "The layout is not valid."),
        ErrorKind.Gone => Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            type: ProblemTypes.NotFound,
            title: "This link is not available."),
        _ => throw new ArgumentOutOfRangeException(nameof(error))
    };

    public static IReadOnlyDictionary<string, string[]> ToErrors(ValidationResult validation) =>
        validation.Errors
            .GroupBy(error => ToCamelCase(error.PropertyName))
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.ErrorMessage).Distinct().ToArray());

    private static string ToCamelCase(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return char.ToLowerInvariant(value[0]) + value[1..];
    }
}
