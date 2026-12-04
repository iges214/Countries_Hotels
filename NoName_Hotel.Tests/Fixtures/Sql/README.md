# Guarded SQL test assets

These are the reviewed SQL artifacts exercised by the release and preservation tests. The authentication scripts come from the 2026-12-01 authentication release; `email-verification-schema.sql` is the earlier guarded schema update through migration 15; `activate-email-verification.sql` matches `scripts/Activate-EmailVerification-Offline.sql`.

The authentication scripts use `REPLACE_WITH_TEST_DATABASE_NAME` instead of the deployment database name. Tests substitute only their freshly generated isolated database name and explicit test confirmations. They assert SQL Server error numbers and preserved data for rejected operations, and exercise positive application and idempotence paths as well.

These files are test inputs, not deployment commands. Keep production scripts and their existing guards intact. Compare fixtures with the corresponding reviewed release assets whenever those assets change.
