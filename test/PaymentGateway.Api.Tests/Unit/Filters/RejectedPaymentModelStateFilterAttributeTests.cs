using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

using PaymentGateway.Api.Filters;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Validation;

namespace PaymentGateway.Api.Tests.Unit.Filters;

[Trait("Category", "Unit")]
public class RejectedPaymentModelStateFilterAttributeTests
{
    private readonly RejectedPaymentModelStateFilterAttribute _filter = new();

    private static ActionExecutingContext CreateContext(ModelStateDictionary modelState)
    {
        ActionContext actionContext = new(
            new DefaultHttpContext(),
            new RouteData(),
            new ActionDescriptor(),
            modelState);

        return new ActionExecutingContext(
            actionContext,
            new List<IFilterMetadata>(),
            new Dictionary<string, object?>(),
            controller: new object());
    }

    [Fact]
    public void OnActionExecuting_ValidModelState_DoesNotShortCircuit()
    {
        ActionExecutingContext context = CreateContext(new ModelStateDictionary());

        _filter.OnActionExecuting(context);

        Assert.Null(context.Result);
    }

    [Fact]
    public void OnActionExecuting_FieldDeserializationError_NormalizesJsonPathAndSanitizesMessage()
    {
        ModelStateDictionary modelState = new();
        modelState.AddModelError("$.amount", "The JSON value could not be converted to System.Int32. Path: $.amount");
        ActionExecutingContext context = CreateContext(modelState);

        _filter.OnActionExecuting(context);

        BadRequestObjectResult badRequest = Assert.IsType<BadRequestObjectResult>(context.Result);
        RejectedPaymentResponse response = Assert.IsType<RejectedPaymentResponse>(badRequest.Value);
        Assert.Equal(PaymentStatus.Rejected, response.Status);
        ValidationError error = Assert.Single(response.Errors);
        Assert.Equal("amount", error.Field);
        Assert.Equal(ValidationErrorCodes.InvalidFieldFormat, error.Code);
        Assert.DoesNotContain("System.Int32", error.Message);
    }

    [Fact]
    public void OnActionExecuting_RootOrRequestKeys_MapsToInvalidPayloadAndDeduplicates()
    {
        ModelStateDictionary modelState = new();
        modelState.AddModelError(string.Empty, "Unexpected end of JSON.");
        modelState.AddModelError("$", "Invalid JSON token.");
        modelState.AddModelError("request", "The request field is required.");
        ActionExecutingContext context = CreateContext(modelState);

        _filter.OnActionExecuting(context);

        BadRequestObjectResult badRequest = Assert.IsType<BadRequestObjectResult>(context.Result);
        RejectedPaymentResponse response = Assert.IsType<RejectedPaymentResponse>(badRequest.Value);
        ValidationError error = Assert.Single(response.Errors);
        Assert.Equal("request", error.Field);
        Assert.Equal(ValidationErrorCodes.InvalidPayload, error.Code);
    }

    [Fact]
    public void OnActionExecuting_MultipleInvalidFields_ReturnsAllErrors()
    {
        ModelStateDictionary modelState = new();
        modelState.AddModelError("$.amount", "Invalid int");
        modelState.AddModelError("$.expiryMonth", "Invalid int");
        ActionExecutingContext context = CreateContext(modelState);

        _filter.OnActionExecuting(context);

        BadRequestObjectResult badRequest = Assert.IsType<BadRequestObjectResult>(context.Result);
        RejectedPaymentResponse response = Assert.IsType<RejectedPaymentResponse>(badRequest.Value);
        Assert.Equal(2, response.Errors.Count);
        Assert.Contains(response.Errors, e => e.Field == "amount" && e.Code == ValidationErrorCodes.InvalidFieldFormat);
        Assert.Contains(response.Errors, e => e.Field == "expiryMonth" && e.Code == ValidationErrorCodes.InvalidFieldFormat);
    }
}
