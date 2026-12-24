using System.Net;

namespace PaymentGateway.Api.Clients;

public class BankClientException : Exception
{
    public HttpStatusCode? StatusCode { get; }

    public BankClientException(string message, HttpStatusCode? statusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }
}