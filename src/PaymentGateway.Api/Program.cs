using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Middleware;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Observability;
using PaymentGateway.Api.Repositories;
using PaymentGateway.Api.Services;
using PaymentGateway.Api.Validation;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    });

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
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

        return new BadRequestObjectResult(new RejectedPaymentResponse
        {
            Errors = errors
        });
    };
});

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PaymentMetrics>();
builder.Services.AddSingleton<IPaymentsRepository, PaymentsRepository>();
builder.Services.AddSingleton<IPaymentValidator, PaymentValidator>();
builder.Services.AddScoped<IPaymentService, PaymentService>();

builder.Services.AddOptions<BankSimulatorOptions>()
    .BindConfiguration(BankSimulatorOptions.SectionName)
    .ValidateDataAnnotations()
    .Validate(
        options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
        "BankSimulator:BaseUrl must be a valid absolute HTTP or HTTPS URI.")
    .ValidateOnStart();

builder.Services.AddHttpClient<IBankClient, BankSimulatorClient>((serviceProvider, client) =>
{
    BankSimulatorOptions options = serviceProvider.GetRequiredService<IOptions<BankSimulatorOptions>>().Value;
    client.BaseAddress = new Uri(options.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

if (!builder.Configuration.GetValue<bool>("DOTNET_RUNNING_IN_CONTAINER"))
{
    app.UseHttpsRedirection();
}

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();