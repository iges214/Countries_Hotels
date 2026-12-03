# Backup and recovery

## Before replacement

Download a private backup of the EXISTING website root using SmarterASP Files/FTP. Include
custom `web.config`, private root production settings, `wwwroot/uploads`, and current Data
Protection key storage, including storage outside the site root if applicable. Record the
website/pool and actual SQL database. Keep these backups outside the public website and this
public release folder. Do not delete/recreate the website directory to update it.

For SQL, current SmarterASP control panel: **Databases → select database → Backup → Create
Backup**. Monitor **Work Queue**, then download the completed backup from **Files → /db**.
Verify its size/completion and keep a secure local copy. Take a final backup after requests
drain for maintenance; a previous automatic backup may omit recent bookings.
[Provider backup instructions](https://www.smarterasp.net/support/kb/a2372/how-to-create-and-download-a-database-backup.aspx).

Never overwrite from the ZIP: `appsettings.Production.json`, production JWT/connection/API
secrets, Data Protection keys, uploads, or custom site/pool configuration. Preserve private
web.config environment entries when merging the generated generic hosting file.

## Failure paths

| Failure | Safe action |
| --- | --- |
| Backend will not start | Keep/reinstall root app_offline.htm. Check correct root/DLL/runtime, preserved private configuration, pool environment and logs. Do not switch public hosting to Development. Compare generated/hosted web.config before replacing anything. |
| Schema SQL fails | Keep maintenance. The supplied single transaction rolls back on failure. Inspect error and history using read-only queries; correct the cause and rerun the reviewed script. Do not continue to activation or insert fake migration-history rows. |
| Resend DNS/API/quota outage | Set Registration__Enabled=false and recycle as needed. Keep confirmation enforcement active. Existing users can continue using the site. Repair networking/key/domain/budget, then let pending users resend. Do not manually confirm them or repeat the legacy backfill. |
| Activation fails | Keep all account writers stopped. Read marker/user counts. The SQL is transactional; a failed operation must not leave a partial backfill. Correct configuration/count/permissions and retry the SAME guarded operation. If marker is already non-null, rerun is a no-op; never clear it. |
| Post-activation application regression | Retain a verification-aware backend with registration disabled while repairing. Restore compatible public assets/React if needed. An old backend that ignores EmailConfirmed is NOT a safe rollback. |

Before first activation, old application binaries/assets can be restored from your private
file backup while leaving compatible additive schema in place, with registration still stopped
until the old site's behavior has been deliberately assessed. After activation, do not restore
the old authentication binary merely because it starts: it could admit unverified new users.
Restore frontend assets only when they remain compatible with the retained backend contracts.

Do not casually run EF Down, drop tables/columns, delete the activation row, reset passwords,
rotate JWT keys or replace the key ring. New records may have been created after deployment;
restoring an older database over them loses bookings/accounts. Database restore is a separate,
operator-reviewed disaster-recovery decision requiring reconciliation of newer transactions,
not a routine rollback step for this update. No accounts are deleted by the release scripts.

To keep registration closed while the site is otherwise usable, leave the hosted override
`Registration__Enabled=false`. To stop ALL requests and release locked DLLs, use the root
maintenance file. Reopening requires the activation marker, admin/guest access, data checks
and mail verification checks in the deployment guide, not just a successful homepage load.
