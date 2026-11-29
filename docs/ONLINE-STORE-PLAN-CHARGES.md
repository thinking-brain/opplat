# Online Store Add-on: Plans and Additional Charges

Status: implemented in the backend (billing, store domain, domains, traffic metering, public API). The public storefront web app, a production domain registrar and online card payment for store customers are pending (see [Open items](#open-items)).

All prices are in EUR and **exclude VAT**. Values below are the seeded defaults; they live in the database (`store_traffic_plans`, `plan_add_ons`) and in configuration (`OnlineStore` section), so they can change without a release.

## 1. What the client gets

A tenant can enable an online store that:

- publishes only the products the client selects (`StoreProduct`), each with its own pictures;
- sells only what is in stock: availability is on-hand inventory minus live reservations, checked under a lock at checkout;
- runs on a free `*.shop.opplat.com` address, or on the client's own domain.

Enabling the store adds charges to the tenant's subscription. They are billed separately from the base plan, always **monthly**, even when the base plan is annual.

## 2. Charge types

| Charge | Type (`AddOnChargeType`) | When | Amount |
|---|---|---|---|
| Store plan fee | `StorePlanFee` | Enabling, then at the start of every cycle | Add-on base price (0) + traffic plan monthly price |
| Custom domain fee | `CustomDomainFee` | Every cycle while a custom domain (owned or purchased) is active | `CustomDomainMonthlyFee` (5.00) |
| Domain registration | `DomainRegistration` | When Opplat buys a domain for the client | Registrar yearly cost × (1 + markup) + handling fee |
| Domain renewal | `DomainRenewal` | 30 days before expiry, once per year | Same formula as registration, stored as `ClientYearlyPrice` |
| Traffic overage | `TrafficOverage` | In arrears, when a cycle closes | See [section 4](#4-traffic-plans) |
| Prorations | `PlanChangeProration` | Upgrading the traffic plan, or activating a custom domain mid-cycle | Price difference × remaining share of the cycle |
| Credits | `DomainRegistration` (negative) | Registrar failed after the client paid | Minus what was charged; netted on the next collection |

### Domain scenarios

| Scenario | Who registers and pays | What Opplat charges |
|---|---|---|
| Free subdomain (`mi-tienda.shop.opplat.com`) | Opplat | Nothing extra |
| Client already owns a domain | Client, at their registrar | Custom domain fee (5.00/month) after DNS verification |
| Client needs a domain | Opplat registers it and pays the registrar | Registration (yearly, prepaid) + custom domain fee (5.00/month); renewed and re-billed every year while `AutoRenew` is on |

Domain price formula:

```
ClientYearlyPrice = round(RegistrarYearlyCost × (1 + DomainMarkupPercent / 100) + DomainHandlingFee, 2)
```

With the defaults (20% markup, 2.00 handling), a 12.00 `.com` is billed at **16.40 per year**.

Rules:

- one custom domain per store; the free subdomain stays available as a secondary address;
- the client pays **before** Opplat spends money at the registrar; if registration then fails, the client is credited;
- a purchased domain is not transferred automatically if the client cancels; auto-renew is switched off and it expires at term;
- a client-owned domain is verified by DNS: it must resolve (CNAME or A) to `OnlineStore:StorefrontTargetHost`.

## 3. Billing lifecycle

Each store has its own monthly cycle, starting the day the store is enabled. The `AddOnBillingWorker` (default tick: hourly) does three things:

1. **Cycle rollover** (`NextChargeDate` reached): closes the ending cycle's traffic (overage in arrears), applies a pending downgrade, and adds the fees for the new cycle (plan fee, custom domain fee). If the client asked to cancel, the store is cancelled instead and nothing new is charged.
2. **Domain renewals**: renews purchased domains expiring within 30 days at the registrar and adds the renewal charge.
3. **Collection**: sums the tenant's pending charges and charges the stored card once (`IPaymentGatewayService.ChargeAsync`, merchant-initiated through the existing Redsys flow). A subscription invoice is recorded and appears in the billing history. A total of 0 needs no payment method (free plan); a negative total is a credit and is carried forward.

Every charge has a unique `ReferenceKey` (tenant + type + cycle), so a retried tick never bills twice.

```mermaid
stateDiagram-v2
    [*] --> Active: Enable (first charge collected)
    Active --> Active: Cycle rollover, charges collected
    Active --> Suspended: Collection failed after 3 retries
    Suspended --> Active: Client pays outstanding charges (reactivate)
    Active --> Cancelled: Cancel requested, cycle ends
    Suspended --> Cancelled: Client cancels
    Cancelled --> Active: Enable again
```

### Failed payments

| Attempt | Action |
|---|---|
| 1st failure | Retry after 1 day |
| 2nd failure | Retry after 3 days |
| 3rd failure | Retry after 7 days |
| 4th failure | Store **suspended** (offline, data kept); retried only when the client asks to reactivate |

Only the store is suspended; the tenant's main subscription is not affected by add-on failures.

### Changing plan

- **Upgrade** (higher monthly price): takes effect immediately; the client is charged the price difference for the remaining part of the cycle. If the payment fails, the change is reverted.
- **Downgrade or same price**: applied at the next cycle start (`PendingTrafficPlanId`), so the paid features stay until the cycle ends.
- **Cancel**: the store stays online until the end of the paid cycle (`CancelAtCycleEnd`).

## 4. Traffic plans

Traffic is what makes the store cost Opplat money (hosting, CDN, bandwidth), so it is metered and priced per tier.

**Metric**: storefront *page views* per billing cycle. A page view is one call to the catalog list or product detail endpoint. Orders are counted separately. Counters are buffered in memory and flushed every 30 seconds, so there is no database write per request.

| Plan | Price / month | Page views | Orders | Picture storage | Overage | At the limit |
|---|---|---|---|---|---|---|
| **Free** | 0.00 | 2,000 | 50 | 1 GB | none | Hard cap: store pauses until the next cycle; "Powered by Opplat" badge |
| **Starter** | 9.00 | 20,000 | 300 | 5 GB | 1.50 per started block of 10,000 views | Keeps running; overage billed |
| **Growth** | 29.00 | 100,000 | 1,500 | 20 GB | 1.20 per started block of 10,000 views | Keeps running; overage billed |
| **Scale** | 79.00 | 500,000 | unlimited | 100 GB | 1.00 per started block of 10,000 views | Keeps running; overage billed |

Rules:

- **Free never increases Opplat's cost**: it has a hard page-view cap and a hard order cap. Visitors see an "unavailable" message once the cap is hit.
- **Order caps are always firm** on every plan (there is no overage price for orders). At 80% and 100% of the page-view limit a warning is logged (client e-mail notification is an open item).
- **Overage** = `ceil((views − limit) / blockViews) × blockPrice`, billed in arrears when the cycle closes.
- **Overage ceiling**: overage in one cycle never exceeds **3 × the plan price** (`OverageCapMultiplier`), so a traffic spike (or an attack) cannot produce a surprise bill. Beyond that, the client should upgrade; hard abuse is limited by per-IP rate limiting (120 requests/min browsing, 10/min orders).
- Picture storage is enforced at upload time (`MaxImageStorageGb` of the plan), with at most 6 pictures of 5 MB each per product.

## 5. Worked example

Client on the Growth plan, buys `mojocafe.com` ten days into the cycle, and the cycle ends with 130,000 page views.

| When | Line | Amount |
|---|---|---|
| Day 0 (enable) | Growth traffic plan | 29.00 |
| Day 10 | Domain registration `mojocafe.com` (12.00 × 1.20 + 2.00) | 16.40 |
| Day 10 | Custom domain, prorated (5.00 × 20/30) | 3.33 |
| | **Collected on day 10** | **19.73** |
| Day 30 (rollover) | Growth traffic plan | 29.00 |
| Day 30 | Custom domain fee | 5.00 |
| Day 30 | Traffic overage: 30,000 extra views = 3 blocks × 1.20 | 3.60 |
| | **Collected on day 30** | **37.60** |

A year later (30 days before expiry) a domain renewal line of 16.40 is added to that month's collection.

## 6. Configuration (`OnlineStore` section)

| Key | Default | Meaning |
|---|---|---|
| `SubdomainRoot` | `shop.opplat.local` | Parent domain of free store addresses |
| `StorefrontTargetHost` | `stores.opplat.local` | Host client domains must point to |
| `SkipDomainVerification` | `false` | Development only |
| `CustomDomainMonthlyFee` | `5` | Monthly fee for any custom domain |
| `DomainMarkupPercent` | `20` | Markup on the registrar price |
| `DomainHandlingFee` | `2` | Flat fee per registration/renewal |
| `MaxChargeRetries` | `3` | Failed collections before suspension |
| `MaxImagesPerProduct` / `MaxImageBytes` | `6` / `5 MB` | Picture limits |
| `BillingInterval` | `01:00:00` | Billing worker tick |
| `TrafficFlushInterval` | `00:00:30` | Traffic counter flush |

Traffic plans and the add-on base price are rows in `store_traffic_plans` / `plan_add_ons` (seeded by migration `AddOnlineStoreAddOn`).

## 7. Data model

Central catalog database (`AdminTenantCatalogDbContext`):

| Table | Purpose |
|---|---|
| `plan_add_ons` | Add-on catalog (`online-store`) and base price |
| `store_traffic_plans` | Traffic tiers and their limits/prices |
| `tenant_add_ons` | Which tenant has the add-on, status, cycle dates, plan, pending plan, retry state |
| `tenant_store_domains` | Free subdomain and custom domains, verification/registration status, registrar cost and client price |
| `tenant_store_usage` | Page views and orders per tenant and cycle |
| `tenant_add_on_charges` | Charge ledger (pending, paid, credits) linked to the `subscription_invoices` row that collected them |

Tenant schema (`OpplatDbContext`, migration `AddOnlineStore`): `StoreSettings`, `StoreProducts`, `StoreProductImages`, `OnlineOrders`, `OnlineOrderLines`, `StockReservations`.

## 8. API

Tenant billing (tenant admin, under `/billing/add-ons/online-store`): `GET /` (status, estimated monthly total, pending charges, usage, plans), `POST /` (enable with plan and subdomain), `PUT /traffic-plan`, `POST /cancel`, `POST /reactivate`, `GET /domains/search?name=`, `POST /domains/purchase`, `POST /domains` (own domain), `POST /domains/{id}/verify`.

Store administration (tenant admin, `/store`): settings, catalog, publish/unpublish products, picture upload/delete, orders (list, confirm payment, fulfill, cancel).

Public storefront (anonymous, rate-limited, `/public/store`): `GET /resolve?host=` (host to tenant), then with the `X-Tenant-Identifier` header: store info, products, product detail, place order, order status; pictures at `/images/{tenant}/{file}`.

The Redsys charge for add-ons reuses the card already stored for the subscription. A tenant without a stored card can only use the Free plan with a free subdomain.

## 9. Stock integrity

- Available stock = sum of `ProductInventory.Quantity` (the warehouse chosen in the store settings, or all warehouses) minus active, unexpired `StockReservation` rows.
- Checkout runs under a per-tenant advisory lock (PostgreSQL `pg_advisory_xact_lock`), so two buyers cannot take the last unit.
- **Pay on pickup**: the order is confirmed at once and stock is taken (`ProductMovement` of type `IndependentSale`).
- **Bank transfer**: stock is reserved for `ReservationHours` (default 48); confirming payment takes the stock, expiry frees it automatically.
- Cancelling a confirmed order puts the stock back in the same warehouses.
- Products without an inventory link are treated as unlimited stock (services, made-to-order); the admin catalog marks them as not stock-tracked.

## Open items

- Public storefront web application (host-based tenant resolution, catalog, cart, checkout) consuming the public API.
- Production `IDomainRegistrarService` (Azure App Service Domains/Azure DNS or another registrar) and certificate provisioning; today `MockDomainRegistrarService` is registered.
- Production image store (blob storage with CDN) behind `IStoreImageStorage`; today images are stored on local disk.
- Online card payment for store customers using the tenant's own merchant account.
- E-mail notifications at 80%/100% of the traffic limit, on suspension and on order events.
- VAT lines and fiscal invoices for add-on charges (the subscription invoice PDF shows the total only).
- Sharing the traffic meter across several API replicas (counters are per instance and flushed to the database).
