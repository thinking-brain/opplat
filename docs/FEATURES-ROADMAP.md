# Opplat features

The central list of Opplat features, for self-employed people and small companies (1–25 people). Spain first, then the EU.

Each feature links to its details and implementation plan. Rules that apply to all of them are in [Shared guidelines](features/shared-guidelines.md).

**Keeping it up to date:** tick `[x]` when a feature is implemented, merged and verified, and close its GitHub issue. Keep the task list in the detail file in step with the issue.

Priority: P0 blocker or legal, P1 core value, P2 differentiator, P3 later. Effort for one developer: S ≤1 week, M 1–3, L 3–6, XL >6 weeks.

## Done

### Platform and account
- [x] [Multi-tenancy and provisioning](features/multi-tenancy.md): an isolated data schema for each business.
- [x] [Authentication](features/authentication.md): single sign-on with roles.
- [x] [Business self-registration](features/tenant-registration.md): sign up and get a ready workspace.
- [x] [User management](features/user-management.md): add and manage a business's users.
- [x] [Subscription plans and billing](features/subscription-billing.md): card payments, renewals and invoices.
- [x] [Platform admin portal](features/admin-portal.md): manage client businesses.

### Business operations
- [x] [Product catalog](features/product-catalog.md): products, groups and pictures.
- [x] [Inventory](features/inventory.md): warehouses, stock and movements.
- [x] [Point of sale](features/point-of-sale.md): counter sales, shifts and Z report.
- [x] [Invoicing](features/invoicing.md): full and simplified invoices, PDF and email.
- [x] [Verifactu fiscal records](features/verifactu-records.md): chained records and QR (AEAT submission: see #9).

### Online store
- [x] [Online store add-on](features/online-store-addon.md): publish products, manage domains and orders.
- [x] [Public storefront](features/storefront.md): catalog, cart and checkout.
- [x] [Store card payments](features/store-card-payments.md): shoppers pay the business by card.
- [x] [Shopper accounts](features/shopper-accounts.md): social sign-in and saved data.

## Planned

"Partial" means some of it already exists.

### Phase 0: legal compliance
- [x] [#1 Onboarding and business profile](features/01-onboarding-business-profile.md): guided setup and one business profile. Partial · P0 · M
- [x] [#9 AEAT Verifactu submission](features/09-verifactu-submission.md): send fiscal records to the tax agency. Partial · P0 · L
- [ ] [#10 Rectifying invoices](features/10-rectifying-invoices.md): correct or replace issued invoices. Partial · P0 · M

### Phase 1: daily operations
- [ ] [#2 Roles, permissions and seats](features/02-roles-permissions-seats.md): invitations and accountant access. Partial · P1 · M
- [ ] [#3 Notifications](features/03-notifications.md): email and in-app alerts. P1 · M
- [ ] [#4 Document storage](features/04-document-storage.md): attach files to documents. P1 · M
- [ ] [#5 Audit trail and GDPR](features/05-audit-gdpr.md): change history, data export and anonymization. Partial · P1 · M
- [ ] [#6 Customers and suppliers](features/06-contacts.md): one contact list with history. Partial · P1 · M
- [ ] [#7 Services and price lists](features/07-products-price-lists.md): services, several prices and discounts. Partial · P1 · M
- [ ] [#8 Quotes, orders and delivery notes](features/08-quotes-orders-delivery.md): from quote to invoice. P1 · L
- [ ] [#11 Recurring invoices](features/11-recurring-invoices.md): repeat invoices automatically. P1 · M
- [ ] [#12 Payments and reminders](features/12-invoice-payments-reminders.md): track and chase unpaid invoices. P1 · M
- [ ] [#14 Expenses](features/14-expenses.md): supplier invoices, receipts and deductibility. P1 · L

### Phase 2: money and taxes
- [ ] [#15 Receipt OCR](features/15-receipt-ocr.md): pre-fill expenses from a photo. P2 · M
- [ ] [#16 Bank reconciliation](features/16-bank-reconciliation.md): match bank movements. P1 · XL
- [ ] [#17 Tax estimators](features/17-tax-estimators.md): VAT and IRPF figures by tax form. P1 · XL
- [ ] [#18 Tax calendar and accountant export](features/18-tax-calendar-gestor-export.md): deadlines and one export pack. P1 · M
- [ ] [#19 Accounting-lite](features/19-accounting-lite.md): books generated from your data. P2 · L
- [ ] [#20 Payment links and SEPA](features/20-customer-payments.md): get invoices paid online. Partial · P1 · L
- [ ] [#24 Dashboards and cash flow](features/24-dashboards-reporting.md): profit and forecast. P1 · L

### Phase 3: growth
- [ ] [#13 E-invoicing](features/13-einvoicing.md): Facturae and B2B formats. Partial · P2 · L
- [ ] [#21 Projects and time tracking](features/21-projects-time.md): invoice the time worked. P2 · L
- [ ] [#22 Appointments and booking](features/22-appointments-booking.md): online booking. P2 · L
- [ ] [#23 Retail production gaps](features/23-retail-gaps.md): image storage, domains and store emails. Partial · P1 · XL
- [ ] [#25 API, webhooks and import/export](features/25-api-webhooks-import.md): connect other tools. P2 · M
- [ ] [#26 Mobile app and languages](features/26-pwa-i18n.md): installable PWA and translations. P2 · M

### Phase 4: scale
- [ ] [#27 Later ideas](features/27-later.md): AI assistant, payroll, accountant portal, multi-company. P3 · XL

Build shared pieces first (files #4, notifications #3, plan limits), since later features depend on them.
