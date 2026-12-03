# Production configuration checklist

Sending domain: `igeshotel.online`. Do not substitute `igeshotel.com` or a localhost URL.
You report the domain and real local delivery are verified; production connectivity and delivery
still require a manual post-deployment check. No DNS change is part of this update.

## Preserve before adding settings

- Preserve the EXISTING production SQL connection, JWT signing key, issuer/audience, API-key
  authentication configuration, application identity, cookie scheme and security stamps.
- Preserve Data Protection key files and their access/encryption context. Do not set a new
  empty key directory or a different application discriminator casually. Account/session data
  lives in SQL; access JWTs require the same signing configuration after deployment.
- Preserve the site's private root `appsettings.Production.json` and customized `web.config`.
  The merge example is NOT a replacement for either file.
- Ensure `ASPNETCORE_ENVIRONMENT` and `DOTNET_ENVIRONMENT`, if set, both select `Production`.
  No User Secrets or development configuration should be used by the hosted application.

## Recommended SmarterASP environment settings

Current control panel: **Advanced Tools → Pool Manager → Actions → Environment Variables**.
Older panel: **Advance → Pool Manager → Actions → Environment Variables**.
Use the pool serving THIS website. Variables are shared with every site in that pool; confirm
isolation before adding common names, or use site-scoped private configuration below.
[Provider reference](https://www.smarterasp.net/support/kb/a2437/how-to-set-environment-variable-for-your-account.aspx).

| Name | Value/action |
| --- | --- |
| `HotelMail__Provider` | `Resend` |
| `Resend__SendingDomain` | `igeshotel.online` |
| `Resend__From` | `IGES Hotel and Suites <no-reply@igeshotel.online>` |
| `Resend__ApiKey` | Enter your real PRODUCTION sending key privately in the hosting panel |
| `EmailVerification__FrontendUrl` | `https://igeshotel.online` |
| `PasswordReset__FrontendUrl` | `https://igeshotel.online` |
| `Registration__Enabled` | `false` during update/initial checks; `true` only at the reopening step |
| `Monitoring__EnableHealthChecksUI` | `false` |

The public package already supplies the non-secret domain/origin defaults and conservative mail
limits. Hosting/private overrides win, so inspect them for stale SMTP or localhost values.
Existing production connection/JWT settings stay as they are; do not replace them with blanks
from public `appsettings.json` or generate a new JWT key for this update.

Create a separate key in Resend **API Keys → Create API Key → Sending access**, restricted to
the verified domain. Copy it directly into your hosting secret setting. Never paste the value
into chat, commit it, add it to `VITE_*`, a ZIP, SQL, logs or this checklist.
Save configuration and recycle/restart the correct application pool as needed.

If your plan does not expose pool environment settings, ask SmarterASP support for the supported
site-scoped setting. ASP.NET Core also supports editing the EXISTING root
`appsettings.Production.json` privately, OUTSIDE `wwwroot`, with strict hosting file permissions
and private backups. Merge `configuration/appsettings.Production.merge-example.json` into it
without removing existing connection/JWT sections, then add the `Resend:ApiKey` property privately.
This is plaintext-at-rest configuration, not an encrypted vault. Never download/repackage that
private file into this release or expose it as a static resource. A customized `web.config`
may also already hold site-scoped environment variables; preserve them when updating.

## Mail/network checks

The host must resolve `api.resend.com` and connect outbound over HTTPS. DNS/socket failures
are separate from domain verification. Authentication emails use a 15-second submission bound
and no automatic retry. Provider acceptance is not proof of inbox delivery; check Resend events.

Defaults shared across all outgoing messages: 90 attempts per UTC day, 2500 per UTC calendar
month, at least one second between submissions; per-account verification cooldown 60 seconds
and five attempts/hour. Password recovery and admin replies also consume the shared budget.
Compare these limits with your real account plan and any other apps using that account.
