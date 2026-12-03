using Microsoft.AspNetCore.Mvc;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Common.Results;

namespace NoName_Hotel.api.Controllers
{
    public abstract class BaseApiController : ControllerBase
    {
        protected ActionResult<T> ToActionResult<T>(Result<T> result)
            => result.IsSuccess ? Ok(result.Value) : MapErrorsToResponse(result.Errors);

        protected ActionResult ToActionResult(Result result)
            => result.IsSuccess ? NoContent() : MapErrorsToResponse(result.Errors);

        protected ActionResult MapErrorsToResponse(Error[] errors)
        {
            if (errors is null || errors.Length == 0)
            {
                return Problem(
                    statusCode : StatusCodes.Status500InternalServerError,
                    title: "An error occurred",
                    detail: "No error details provider"
                    );
            }

            var e = errors[0];
            var errorDetails = string.Join("; ", errors.Select(a => a.Description));
            return e.Code switch
            {
                ErrorCodes.EmailConfirmationRequired => Problem(statusCode: 403, title: "Email confirmation required",
                    detail: errorDetails, extensions: new Dictionary<string, object?> { ["code"] = e.Code }),
                ErrorCodes.Unavailable => Problem(statusCode: 503, title: "Temporarily unavailable", detail: errorDetails),
                ErrorCodes.NotFound => Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Resource not found",
                    detail: errorDetails
                    ),

                ErrorCodes.Validation => ValidationProblem(
                    title: "Validation failed",
                    detail: errorDetails
                    ),

                ErrorCodes.BadRequest => Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "bad request",
                    detail: errorDetails
                    ),
                ErrorCodes.Conflict => Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: ErrorCodes.Conflict,
                    detail: errorDetails
                    ),
                ErrorCodes.Forbid => Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Frbidden",
                    detail: errorDetails
                    ),

                _ => Problem(
                    statusCode: StatusCodes.Status500InternalServerError,
                    detail: string.Join("; ", errors.Select(x => x.Description)), 
                    title: e.Code)
            };
        }
    }
}
