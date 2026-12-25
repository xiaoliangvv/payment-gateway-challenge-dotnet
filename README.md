# Payment Gateway (.NET)

ASP.NET Core 8 Web API implementation for the Checkout.com Payment Gateway challenge.

## Running Locally

### Option A: Run everything with Docker Compose

```bash
docker compose up -d --build
```
The API is available at `http://localhost:5067` (Swagger UI at `http://localhost:5067/swagger`, health check at `http://localhost:5067/health`), connected to the bank simulator over the Docker network.

### Option B: Run the API locally with .NET SDK

1. Start the bank simulator:
   ```bash
   docker compose up -d bank_simulator
   ```
2. Run the API:
   ```bash
   dotnet run --project src/PaymentGateway.Api
   ```
   Swagger UI is available at `https://localhost:7092/swagger` (or `http://localhost:5067/swagger`).

### Running Automated Tests

```bash
# Unit & in-process integration tests (no Docker required)
dotnet test --filter "Category!=E2E"

# End-to-end tests against a live running API + bank simulator (default: http://localhost:5067, override via PaymentGateway__BaseUrl)
dotnet test --filter "Category=E2E"
```

## API Endpoints

- `POST /api/Payments` — Validates the payment request, forwards valid requests to the acquiring bank simulator, stores authorized/declined payments, and returns the payment summary.
  - `200 OK`: Payment processed (`Authorized` or `Declined`).
  - `400 Bad Request`: Validation failed (`Rejected` with error list; bank is not called and payment is not stored).
  - `502 Bad Gateway`: Acquiring bank simulator returned `503`, invalid payload, or was unreachable (`ProblemDetails`).
- `GET /api/Payments/{id}` — Retrieves a previously processed payment by its GUID (`200 OK` or `404 Not Found`).
- `GET /health` — Health check endpoint returning `200 OK` (`Healthy`) for liveness/readiness probes.

### Sample Requests (`curl`)

```bash
# 1. Authorized (odd last digit)
curl -k -X POST https://localhost:7092/api/Payments \
  -H "Content-Type: application/json" \
  -d '{"cardNumber":"2222405343248877","expiryMonth":12,"expiryYear":2028,"currency":"GBP","amount":1050,"cvv":"123"}'

# 2. Declined (even non-zero last digit)
curl -k -X POST https://localhost:7092/api/Payments \
  -H "Content-Type: application/json" \
  -d '{"cardNumber":"2222405343248878","expiryMonth":12,"expiryYear":2028,"currency":"USD","amount":500,"cvv":"123"}'

# 3. Rejected (validation error -> 400)
curl -k -X POST https://localhost:7092/api/Payments \
  -H "Content-Type: application/json" \
  -d '{"cardNumber":"123","expiryMonth":13,"expiryYear":2020,"currency":"JPY","amount":0,"cvv":"1"}'

# 4. Bank unavailable (last digit 0 -> 502)
curl -k -X POST https://localhost:7092/api/Payments \
  -H "Content-Type: application/json" \
  -d '{"cardNumber":"2222405343248870","expiryMonth":12,"expiryYear":2028,"currency":"EUR","amount":100,"cvv":"123"}'

# 5. Retrieve payment by ID
curl -k https://localhost:7092/api/Payments/<payment-id>
```

## Architecture

- `Controllers/PaymentsController.cs` — HTTP routing, status code mapping, and DTO responses.
- `Services/PaymentService.cs` — Orchestrates validation, bank calls, and repository persistence.
- `Validation/PaymentValidator.cs` — Validates card number, expiry month/year (via injected `TimeProvider`), currency, amount, and CVV.
- `Clients/IBankClient.cs`, `Clients/BankSimulatorClient.cs` & `Clients/BankSimulatorOptions.cs` — Acquiring bank abstraction, typed `HttpClient` implementation communicating with `POST /payments` on the Mountebank bank simulator, and strongly-typed options (`BankSimulator:BaseUrl`, `BankSimulator:TimeoutSeconds`) validated on startup (`ValidateOnStart`).
- `Repositories/PaymentsRepository.cs` — Thread-safe in-memory `ConcurrentDictionary<Guid, Payment>` repository.
- `Middleware/CorrelationIdMiddleware.cs` — Propagates or generates `X-Correlation-Id` across response headers and structured log scopes.
- `Observability/PaymentMetrics.cs` — Native .NET 8 `System.Diagnostics.Metrics.Meter` instruments (`payments.processed` counter and `bank.request.duration` histogram).

### C4 Container View

```mermaid
C4Container
    title Container Diagram - Payment Gateway

    Person(merchant, "Merchant / Swagger UI", "Calls payment APIs")

    System_Boundary(pg, "Payment Gateway System") {
        Container(api, "PaymentGateway.Api", "ASP.NET Core 8 Web API", "Exposes POST/GET /api/Payments endpoints, validates requests, and orchestrates payment flow")
        ContainerDb(store, "In-Memory Payment Store", "ConcurrentDictionary", "Test double repository storing masked Payment records in process memory")
    }

    System_Boundary(sim, "Local Docker Environment") {
        Container(bank, "Bank Simulator", "Mountebank :8080", "Simulates acquiring bank POST /payments responses")
    }

    Rel(merchant, api, "POST /api/Payments, GET /api/Payments/{id}", "HTTPS / JSON")
    Rel(api, store, "Reads & writes masked Payment records", "In-Process")
    Rel(api, bank, "POST /payments", "HTTP / JSON (snake_case)")
```

### C4 Component View (`PaymentGateway.Api`)

```mermaid
C4Component
    title Component Diagram - PaymentGateway.Api

    Person(merchant, "Merchant")

    Container_Boundary(api, "PaymentGateway.Api") {
        Component(controller, "PaymentsController", "ASP.NET Core Controller", "Handles HTTP routing, status codes (200/400/404/502), and DTO serialization")
        Component(service, "PaymentService", "IPaymentService", "Orchestrates validation, bank call, masking (last 4 digits), and persistence")
        Component(validator, "PaymentValidator", "IPaymentValidator", "Validates card number, expiry (via TimeProvider), 3 currencies, amount, and CVV")
        Component(bankClient, "BankSimulatorClient", "IBankClient (Typed HttpClient)", "Maps snake_case payload and handles HTTP errors/timeouts")
        ComponentDb(repo, "PaymentsRepository", "IPaymentsRepository", "Thread-safe ConcurrentDictionary storing immutable Payment records")
    }

    System_Ext(bank, "Bank Simulator", "Mountebank :8080")

    Rel(merchant, controller, "Calls API", "HTTPS / JSON")
    Rel(controller, service, "Delegates business logic")
    Rel(service, validator, "1. Validates request")
    Rel(service, bankClient, "2. Requests authorization")
    Rel(bankClient, bank, "POST /payments", "HTTP / JSON")
    Rel(service, repo, "3. Saves & queries Payment")
```

## Key Design Decisions & Assumptions

- **Supported currencies**: Validates against 3 uppercase ISO 4217 currency codes: `GBP`, `USD`, and `EUR`.
- **Expiry date**: A card expiring in the current month and year is considered valid through the end of that month (`(year > now.Year) || (year == now.Year && month >= now.Month)`).
- **Amount**: Must be a positive integer (`> 0`) in the minor currency unit; zero and negative amounts are rejected.
- **Card number & CVV types**: Stored/accepted as `string` rather than `int` to avoid integer overflow and preserve leading zeros (e.g., `CardNumberLastFour = "0015"`, `Cvv = "012"`).
- **Security / PCI-DSS awareness**: Full card numbers and CVVs are never stored, returned in responses, or written to logs.
- **Enum serialization**: `PaymentStatus` is serialized as string (`"Authorized"`, `"Declined"`, `"Rejected"`) via `JsonStringEnumConverter`.
- **Synchronous `200 OK` response for `POST /api/Payments`**: Treated as a synchronous payment processing command whose outcome may be `Authorized` or `Declined`, returning `200 OK` with the created payment `id` and final `status` (rather than `201 Created`, which can be ambiguous for a `Declined` payment).
- **Error contract separation (`400` vs `502`)**: Validation failures return `400 Bad Request` with `RejectedPaymentResponse` (`status: "Rejected"`, structured `errors: [{ field, code, message }]` with stable machine-readable error codes) to represent the domain `Rejected` state explicitly, while upstream bank unavailability/timeouts have no payment domain state and return standard RFC 7807 `ProblemDetails` (`502 Bad Gateway`). Model-binding/JSON parsing failures are sanitized into structured error codes (`INVALID_PAYLOAD` / `INVALID_FIELD_FORMAT`) so internal .NET/serializer type details are not exposed to callers.
- **Upstream bank failure**: When the bank simulator returns `503` or times out, the gateway returns `502 Bad Gateway` and does not store an incomplete transaction.

## Future Improvements

The current implementation is intentionally kept lightweight for the challenge scope. For a production payment gateway, the following evolutions would be prioritized:

- **Persistent storage**: Replace the in-memory `PaymentsRepository` test double with a relational database (e.g., PostgreSQL) for ACID transactions, unique idempotency constraints, multi-instance horizontal scaling, and financial reconciliation queries.
- **Idempotency**: Support an `Idempotency-Key` header persisted alongside request hashes and responses to prevent duplicate charges on client retries or network timeouts.
- **Security & multi-tenant isolation**: Add merchant authentication/authorization (API keys or OAuth 2.0 JWT) with strict `MerchantId` scoping so merchants can only retrieve their own payments, plus rate limiting and card tokenization/vaulting to further reduce PCI-DSS scope.
- **Resilience & bank routing**: Add timeout and circuit-breaker policies around `IBankClient` (e.g., via `Microsoft.Extensions.Http.Resilience` / Polly) while avoiding blind retries on non-idempotent `POST` payment requests, and extend `IBankClient` to support multi-acquirer routing.
- **Observability & operations**: Export the existing `PaymentGateway.Api` `Meter` (`payments.processed`, `bank.request.duration`) and ASP.NET Core traces/logs via OpenTelemetry (OTLP/Prometheus) to a centralized backend, and split `/health` into `/health/live` and `/health/ready` (checking downstream dependencies) for Kubernetes probes.
- **CI/CD quality gates**: Extend the existing GitHub Actions CI workflow (`.github/workflows/ci.yml` — restore, Release build, unit/integration tests, and Docker build) with a staging deployment and `Category=E2E` smoke gate (`PaymentGateway__BaseUrl`) before promoting to production.