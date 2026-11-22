# Trial provisioning API (contract for product teams)

When a LlanSys staff member provisions a qualified free-trial request, the website either records details staff typed
(**Manual**) or calls the product's provisioning endpoint (**Api**). This page is the contract a product
(LlanEd, LlanPay, …) implements to support **Api** mode. Until a product implements it, keep it on Manual.

## Configuration (website)

```env
# Per product slug. Products not listed are Manual.
Trials__Products__llaned__Mode=Api
Trials__Products__llaned__Endpoint=https://api.llaned.example/v1/trials
Trials__Products__llaned__Secret=<at least 32 random characters, shared with the product>
Trials__Products__llaned__TrialDays=14          # optional, else Trials__DefaultDays (14)
Trials__Products__llaned__TimeoutSeconds=30     # optional

Trials__DefaultDays=14
Trials__ReminderDaysBefore=3
Trials__LifecycleWorkerEnabled=true             # hourly reminders and expiry
```

The site refuses to start if an Api product has no https endpoint or a secret shorter than 32 characters.

## Request

`POST {Endpoint}` with `Content-Type: application/json`:

```json
{
  "requestId": "0193f0c2-6a1e-7b9c-9d4e-2f1a3b4c5d6e",
  "product": "llaned",
  "organisationName": "Acme Academy",
  "contactName": "Jane Doe",
  "contactEmail": "jane@acme.example",
  "contactPhone": "+254700000000",
  "organisationSize": "Small",
  "trialDays": 14,
  "trialEndsAt": "2026-12-06T09:00:00+00:00"
}
```

Headers:

| Header | Value |
| --- | --- |
| `X-LlanSys-Timestamp` | Unix time in seconds when the request was signed |
| `X-LlanSys-Signature` | `sha256=` + lowercase hex HMAC-SHA256 of `"{timestamp}.{raw body}"` with the shared secret |
| `Idempotency-Key` | the `requestId`; the same value is sent on every retry |

### The product must

1. **Verify the signature** with a constant-time comparison, and reject timestamps older than 5 minutes (replay).
2. **Be idempotent:** if an account already exists for this `Idempotency-Key`, return the same response again
   (staff may retry after a timeout; a second account must never be created).
3. Create the organisation and an owner account for `contactEmail`, **without a password in the response**.
   The `accessUrl` should let the customer set their own password (an invitation or set-up link) or be the normal
   sign-in page if the product emails credentials itself.

## Response

`200` or `201`:

```json
{
  "accessUrl": "https://acme.llaned.example/setup?token=…",
  "reference": "org_8f2c1",
  "trialEndsAt": "2026-12-06T09:00:00+00:00"
}
```

- `accessUrl` (required) must be an absolute **https** URL. It is emailed to the customer and shown to staff.
- `reference` (optional) is the product's account/tenant id, shown to staff.
- `trialEndsAt` (optional) overrides the website's end date (e.g. if the product applies its own rules).

Errors: any non-2xx status. A JSON body `{"error": "Organisation already exists"}` is shown to staff (first 200
characters). The request stays **Qualified**, the attempt is counted, and staff can retry or switch the product to
Manual.

## After provisioning

- The customer receives **"Your … trial is ready"** with the `accessUrl` button.
- `Trials__ReminderDaysBefore` days before the end: **"Your … trial ends on …"**.
- At the end the request becomes **Expired** and the customer gets **"Your … trial has ended"** with a link to talk to
  sales. The product should also stop or downgrade the account at `trialEndsAt` on its own side.
- Staff mark conversions (Active → Converted) in **Admin → Trial requests**.

## Example verification (C#)

```csharp
var expected = "sha256=" + Convert.ToHexStringLower(
    HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
var valid = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signatureHeader))
    && Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - long.Parse(timestamp)) <= 300;
```
