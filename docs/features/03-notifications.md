# #3 Notifications

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 1 · Effort M · [issue #125](https://github.com/thinking-brain/opplat/issues/125)

Email and in-app alerts for important events.

## Already in place
- Email sending (MailKit) for invoices.
- A SignalR `NotificationsHub` on the server, not used by the web app.

## Implementation plan
- [ ] `Notification`, `NotificationPreference`, `EmailTemplate` entities + migration
- [ ] `INotificationService` and `NotificationDispatchWorker` (outbox pattern)
- [ ] es/en email templates
- [ ] Endpoints: list, mark read, preferences
- [ ] Bell dropdown and preferences page in React
- [ ] Wire first events: invoice overdue, plan limit 80/100%, Verifactu rejection

## Details
- **Channels**: email, in-app; push later ([#26](26-pwa-i18n.md)).
- **Events**: invoice overdue, quote accepted, tax deadline in 7/1 days, plan limit 80%/100%, bank sync failed, Verifactu rejection, payment received.
- **Data**: `NotificationPreference` (user, event type, channel), `Notification` (user, type, payload JSON, readAt), `EmailTemplate` (key, culture, subject, body).
- **Templates**: Razor/Liquid style.
- **API**: `GET /notifications`, `POST /notifications/{id}/read`, `GET/PUT /notifications/preferences`.
