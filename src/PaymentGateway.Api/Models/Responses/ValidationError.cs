namespace PaymentGateway.Api.Models.Responses;

public sealed record ValidationError(string Field, string Code, string Message);
