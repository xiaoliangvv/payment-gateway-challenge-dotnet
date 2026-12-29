using Microsoft.AspNetCore.Mvc;

using PaymentGateway.Api.Filters;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Services;

namespace PaymentGateway.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class PaymentsController : ControllerBase
{
    private readonly IPaymentService _paymentService;

    public PaymentsController(IPaymentService paymentService)
    {
        _paymentService = paymentService;
    }

    [HttpPost]
    [RejectedPaymentModelStateFilter]
    [ProducesResponseType(typeof(PostPaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(RejectedPaymentResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> ProcessPaymentAsync([FromBody] PostPaymentRequest request, CancellationToken cancellationToken)
    {
        ProcessPaymentResult result = await _paymentService.ProcessPaymentAsync(request, cancellationToken);

        return result.Outcome switch
        {
            ProcessPaymentOutcome.Processed => Ok(result.Payment),
            ProcessPaymentOutcome.Rejected => BadRequest(new RejectedPaymentResponse { Errors = result.Errors }),
            ProcessPaymentOutcome.BankUnavailable => Problem(
                title: "Bad Gateway",
                detail: "Acquiring bank is currently unavailable.",
                statusCode: StatusCodes.Status502BadGateway),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(GetPaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GetPaymentResponse>> GetPaymentAsync(Guid id, CancellationToken cancellationToken)
    {
        GetPaymentResponse? payment = await _paymentService.GetPaymentAsync(id, cancellationToken);
        if (payment is null)
        {
            return NotFound();
        }

        return Ok(payment);
    }
}