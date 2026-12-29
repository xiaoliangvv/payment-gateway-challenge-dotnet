using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Validation;

namespace PaymentGateway.Api.Filters;

public sealed class RejectedPaymentModelStateFilterAttribute : ActionFilterAttribute
{
    public RejectedPaymentModelStateFilterAttribute()
    {
        // Run before ASP.NET Core's built-in ModelStateInvalidFilter (Order = -2000).
        Order = -3000;
    }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.ModelState.IsValid)
        {
            return;
        }

        List<ValidationError> errors = context.ModelState
            .Where(kvp => kvp.Value?.Errors.Count > 0)
            .Select(kvp =>
            {
                string field = kvp.Key.TrimStart('$', '.');
                return string.IsNullOrWhiteSpace(field) || field == "request"
                    ? new ValidationError(
                        "request",
                        ValidationErrorCodes.InvalidPayload,
                        "Invalid request payload. Ensure the body is valid JSON with expected field types.")
                    : new ValidationError(
                        field,
                        ValidationErrorCodes.InvalidFieldFormat,
                        $"Invalid value for field '{field}'.");
            })
            .Distinct()
            .ToList();

        if (errors.Count == 0)
        {
            errors.Add(new ValidationError("request", ValidationErrorCodes.InvalidPayload, "Invalid request payload."));
        }

        context.Result = new BadRequestObjectResult(new RejectedPaymentResponse
        {
            Errors = errors
        });
    }
}
