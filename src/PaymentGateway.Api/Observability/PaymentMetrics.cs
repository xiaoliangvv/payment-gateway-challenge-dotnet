using System.Diagnostics.Metrics;

namespace PaymentGateway.Api.Observability;

public class PaymentMetrics
{
    public const string MeterName = "PaymentGateway.Api";

    private readonly Counter<long> _paymentsProcessed;
    private readonly Histogram<double> _bankRequestDurationMs;

    public PaymentMetrics(IMeterFactory meterFactory)
    {
        Meter meter = meterFactory.Create(MeterName);
        _paymentsProcessed = meter.CreateCounter<long>(
            "payments.processed",
            unit: "{payment}",
            description: "Total number of payment requests processed.");
        _bankRequestDurationMs = meter.CreateHistogram<double>(
            "bank.request.duration",
            unit: "ms",
            description: "Duration of acquiring bank requests in milliseconds.");
    }

    public void RecordPayment(string outcome)
    {
        _paymentsProcessed.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
    }

    public void RecordBankDuration(double elapsedMs, string result)
    {
        _bankRequestDurationMs.Record(elapsedMs, new KeyValuePair<string, object?>("result", result));
    }
}
