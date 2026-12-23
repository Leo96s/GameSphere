using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using GameSphere_backend.ServicesResponses;
using Microsoft.AspNetCore.Mvc;

namespace GameSphere_backend.Features.Shared;

/// <summary>
/// Base for the feature endpoints: always works on the authenticated user and answers errors as
/// Problem Details with a stable <c>code</c> that the interface translates.
/// </summary>
public abstract class FeatureController : ControllerBase
{
    protected int CurrentUserId => int.Parse(
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)
        ?? throw new InvalidOperationException("The authenticated user has no identifier."));

    protected IActionResult ToActionResult<T>(ServiceResponse<T> response) =>
        response.Success ? Ok(response.Data) : ToProblem(response);

    protected IActionResult ToNoContent<T>(ServiceResponse<T> response) =>
        response.Success ? NoContent() : ToProblem(response);

    /// <summary>For failed feature responses, <see cref="ServiceResponse{T}.Message"/> holds the error code.</summary>
    protected IActionResult ToProblem<T>(ServiceResponse<T> response) => ToProblem(
        response.Type switch
        {
            "NotFound" => StatusCodes.Status404NotFound,
            "BadRequest" => StatusCodes.Status400BadRequest,
            "Conflict" => StatusCodes.Status409Conflict,
            "TooLarge" => StatusCodes.Status413PayloadTooLarge,
            "TooMany" => StatusCodes.Status429TooManyRequests,
            "Unavailable" => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        },
        response.Message);

    protected IActionResult ToProblem(int status, string? code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
