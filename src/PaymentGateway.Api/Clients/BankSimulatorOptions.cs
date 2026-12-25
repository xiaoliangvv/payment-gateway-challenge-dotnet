using System.ComponentModel.DataAnnotations;

namespace PaymentGateway.Api.Clients;

public sealed class BankSimulatorOptions
{
    public const string SectionName = "BankSimulator";

    [Required]
    public string BaseUrl { get; set; } = string.Empty;

    [Range(1, 300)]
    public int TimeoutSeconds { get; set; } = 10;
}
