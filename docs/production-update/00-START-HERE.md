# IGES Hotel production update — read first

This is a MANUAL update for the existing `https://igeshotel.online` SmarterASP website.
No deployment, hosted configuration change, production database connection, or production
activation was performed by preparing this release. Your reported successful real local email
test is accepted; no additional real verification email is sent by packaging tests.

Upload **only `NoNameHotel-SmarterASP-Update.zip`** as the application package. It combines the
API and React just like the earlier ZIP. Extract its CONTENTS into the existing website root
beside the current `web.config`, not inside `wwwroot` and not inside a new wrapper directory.
The release folder itself is not a website; SQL, reports and guides stay off the public site.

Read these in order:

1. `05-TEST-BUILD-REPORT.md`: test outcomes and unresolved release limitations.
2. `04-BACKUP-ROLLBACK.md`: backups, preserve list, recovery boundaries.
3. `03-DATABASE-REVIEW.md`: compare actual production history before selecting SQL.
4. `02-CONFIGURATION-CHECKLIST.md`: preserve existing secrets and configure Resend privately.
5. `01-MANUAL-DEPLOYMENT.md`: maintenance, upload, schema update, activation and checks.

The package deliberately starts new registration CLOSED (`Registration:Enabled=false`).
Existing logins/bookings are unaffected by this switch. Set `Registration__Enabled=true`
privately in the hosting application-pool environment only after the checks in the guide.
Email verification activation is separate and must be done on the production DATABASE;
the local activation does not transfer with files.

Do not replace the hosted `appsettings.Production.json`, JWT signing key, security stamps,
Data Protection key ring, uploaded photos, or customized environment variables with examples.
No API key or production connection/JWT secret is contained in the application ZIP.
Compare the supplied generic `web.config` with the hosted file before replacing it.

The schema SQL supports complete history through at least `BrowserSessionRenewal`, with no
unknown IDs or gaps. Older/drifted histories need a separate review. No full historical
bootstrap script is supplied for blind execution against a live database.
