using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;

using PaymentGateway.Api.Models.Requests;

using Swashbuckle.AspNetCore.SwaggerGen;

namespace PaymentGateway.Api.Swagger;

public class PostPaymentRequestSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type != typeof(PostPaymentRequest))
        {
            return;
        }

        schema.Example = new OpenApiObject
        {
            ["cardNumber"] = new OpenApiString("2222405343248877"),
            ["expiryMonth"] = new OpenApiInteger(12),
            ["expiryYear"] = new OpenApiInteger(DateTime.UtcNow.Year + 2),
            ["currency"] = new OpenApiString("GBP"),
            ["amount"] = new OpenApiInteger(1050),
            ["cvv"] = new OpenApiString("123")
        };
    }
}