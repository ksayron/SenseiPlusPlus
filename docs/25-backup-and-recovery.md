# Encrypted PostgreSQL backup and recovery

This implements the local backup/recovery portion of issue #28. It does not complete job monitoring, hosting, account deletion or off-host storage. The independent Windows evidence-agent store is not included.

## Install and first backup (Windows / PowerShell 7)

Prerequisites: the pinned .NET 10 SDK, Docker Desktop with the Linux engine running, the existing PostgreSQL 18 Compose service, and the root `.env` configured as described in the backend guide. These commands do not migrate or reset the working database.

```powershell
./scripts/Install-BackupAge.ps1
./scripts/Publish-Backup.ps1
./scripts/Backup.ps1 init-key --root 'D:\BSTU\Projects\TRWP_7SEM\Sensei++'
./scripts/Backup.ps1 doctor
./scripts/Backup.ps1 create
./scripts/Backup.ps1 list
```

If release-asset downloads are slow and Go is installed, `./scripts/Install-BackupAge.ps1 -BuildFromSource` installs the same pinned version from a separately pinned Go module checksum and enables Go's checksum database for dependencies. The default installer verifies SHA-256 of the official prebuilt distribution.

| Setting | Default |
| --- | --- |
| Encrypted copies | `D:\SenseiBackups` |
| Configuration | `%LOCALAPPDATA%\Sensei\Backup\backup.json` |
| Published tool | `%LOCALAPPDATA%\Sensei\Backup\tool` |
| age 1.3.2 | `%LOCALAPPDATA%\Sensei\Backup\age` |
| Public recipient | `%LOCALAPPDATA%\Sensei\Backup\recipient.txt` |
| Recovery identity | `%LOCALAPPDATA%\Sensei\Backup\keys\recovery.agekey` |
| Retention | Seven most recent completed copies, including manual copies |

**Keep an independent copy of `recovery.agekey`, separately from the backup storage.** Losing this key makes the copies unreadable. Local file permissions restrict it to the current user; the identity is portable and does not depend on Windows DPAPI. The scheduled task needs only the public recipient. `init-key` refuses existing identity/recipient paths. For key rotation choose a new identity and recipient file; retain old identities for old copies.

Options include `--directory`, `--age`, `--recipient-file`, `--identity`, `--config`, `--root` and `--env-file`. `init-key` saves a new configuration without secrets; it never silently rewrites an existing configuration. Edit that file for permanent changes. Backup storage cannot contain the repository, be inside it, or traverse symlinks/junctions. Recovery identities cannot be inside backups or the repository.

The network connection uses `ConnectionStrings__Sensei` if supplied, otherwise the root `.env` and `SENSEI_POSTGRES_*` defaults. Environment values override file values. Tools execute in the Compose `postgres` container; the network connection and container must identify the same PostgreSQL 18 cluster. `--container` and `--connection-env` support isolated test containers. The local Compose database owner has the required dump, `pg_control_system()` and database-creation privileges. Passwords pass through process environment, never command arguments or reports.

## Verification and recovery

```powershell
./scripts/Backup.ps1 verify --id BACKUP_ID
./scripts/Backup.ps1 restore --id BACKUP_ID
./scripts/Backup.ps1 verify --id BACKUP_ID --identity 'E:\Recovery\recovery.agekey'
```

`verify` fully decrypts the copy, restores into a new `sensei_verify_<random-id>` database, compares migration history and every ordinary table's row count and SHA-256 fingerprint, then removes the temporary database. `list` distinguishes the last backup from the last successful restore verification and lists interrupted `.partial-*` entries. The scheduler does not perform decrypting verification because it needs no private key.

Creation and generic verification preserve the database's actual schema, including migrations from another working branch. `doctor` reports whether that migration history matches this backend build. Preparing an operational restore has the stricter compatibility requirement below; no schema is changed to make a backup fit the current checkout.

`restore` creates `sensei_restore_<backup-id>` and refuses an existing destination. Before preparation it performs the same full comparison. It requires the exact migration set of the installed backend and never applies migrations. For another schema version, use the corresponding application revision first and plan upgrades separately.

Offline backend maintenance then rotates account security stamps, revokes CLI and Android grants and OpenIddict tokens/authorizations, clears external sign-in flows and stored identity tokens, and cancels unfinished assessment jobs with `RestoredBackupRequiresResubmission`. Account IDs, password hashes, learning history, approved revisions, finished assessments and publication states remain. Saved answers remain; optional assessments can be requested again. Maintenance starts no HTTP server, fixture seeder or worker. The preparation report retains `revokedGrants` for CLI connections and reports Android connections separately as `revokedMobileGrants`.

The report names the prepared database. Switch manually:

1. Stop the backend and retain the original database.
2. Change the `Database` component of `ConnectionStrings__Sensei` to the reported database. Without an explicit connection, adjust `SENSEI_POSTGRES_DB` in `.env` for the application connection; do not recreate the existing PostgreSQL volume.
3. Configure application/provider secrets and OAuth certificates independently.
4. Start the application, sign in again, and reconnect the agent and Android app if needed.

Failure cleanup can remove only a database created by that recovery operation. The source database and application connection configuration are never changed. If cleanup itself fails, `temporary_database_cleanup_failed` requires inspection of the documented recovery-database prefixes before deliberate manual cleanup.

For an already restored and verified destination, the same backend maintenance is also available offline:

```powershell
# ConnectionStrings__Sensei must explicitly identify the same destination.
dotnet backend/src/Sensei.Host/bin/Release/net10.0/Sensei.Host.dll --backup-recovery=finalize --target-database=sensei_restore_BACKUP_ID
```

Normal restore invokes this implementation automatically. The standalone command refuses normal database names and incompatible migration history.

## Daily Windows task

```powershell
./scripts/Backup.ps1 schedule install
./scripts/Backup.ps1 schedule status
./scripts/Backup.ps1 schedule remove
```

Task `\Sensei\SenseiBackup` runs at **20:00 Europe/Minsk (UTC+03:00)** under the current interactive user, without stored passwords or elevation and with a hidden window. It enables missed execution, ignores overlapping runs and retries failure three times at 30-minute intervals. Scheduled creation skips a day with an existing completed copy; manual creation may add copies and participates in seven-copy retention.

Docker must already run; the tool does not start it. An interactive task cannot run while the user is signed out. Windows handles missed execution when the session and scheduler are available again; this is not a guaranteed 24-hour RPO. Publish to a stable directory before installing; reinstall after moving the tool or configuration. Task status does not prove backup freshness: also inspect `list`.

## Format, diagnostics and limits

Completed UUID directories contain `database.dump.age`, `manifest.json.age` and `receipt.json`. The encrypted manifest stores format version 1, creation time, PostgreSQL version, application build, migration IDs, table fingerprints and plaintext dump checksum. The public receipt contains IDs, timestamps, format version, encrypted sizes and checksums. A public checksum is a damage check, not a signature. age authenticates decryption. PostgreSQL dumps contain executable schema definitions: restore copies from trusted sources.

The custom-format dump and fingerprints share one exported repeatable-read snapshot, including during concurrent application writes. Table hashes use ordered JSONB text and fixed PostgreSQL formatting. `pg_dump` carries sequence values; sequences are not transactional table data. Streams carry binary data directly between processes; there is no plaintext dump file. Fingerprinting reads/sorts all ordinary tables and targets a local application, not a large production cluster.

Only successful completion renames `.partial-<id>` into a published UUID directory. An exclusive lock serializes commands. Rotation follows new successful publication and deletes recognized entries with expected files only; foreign files/subdirectories are preserved. Operation reports under `operations` expire after seven days and contain IDs, result codes and duration, without raw stderr, SQL, connection strings or user text. `--json` returns structured reports. Exit codes: 0 success/scheduled skip, 2 invalid arguments, 1 other failure.

The encrypted database necessarily includes private history and credential hashes. Deployment configuration, provider client secrets, certificate/key files and the agent's DPAPI store are not bundled. Keep deployment secrets and the recovery identity separately protected. A same-disk copy does not survive disk loss; copy completed encrypted directories onto existing independent storage as needed. No remote service is provisioned.

Restore returns historical data. Reapplying deletions after the backup timestamp requires a separate deletion ledger; this increment does not implement it or claim to prevent resurrection of later-deleted data. Restored databases are never promoted automatically.

## Automated acceptance

```powershell
$env:SENSEI_BACKUP_INTEGRATION = '1'
$env:SENSEI_BACKUP_TEST_REPORT = Join-Path (Get-Location) '.tmp/backup-results/recovery.json'
dotnet test backend/tests/Sensei.Backup.Tests/Sensei.Backup.Tests.csproj -c Release --logger 'trx;LogFileName=backup.trx' --results-directory .tmp/backup-results
./scripts/Publish-Backup.ps1 -OutputDirectory (Join-Path $env:TEMP 'Sensei backup test tool')
./scripts/Test-BackupSchedule.ps1 -ToolDirectory (Join-Path $env:TEMP 'Sensei backup test tool') -ReportPath .tmp/backup-results/schedule.json
```

Tests use a disposable PostgreSQL 18 container and temporary keys/directories, never the development database. Docker cases explicitly skip without `SENSEI_BACKUP_INTEGRATION=1`. CI runs recovery on Linux and real disabled-task registration/removal on Windows. Uploaded artifacts contain reports/TRX only, never copies or identities. Local acceptance evidence is recorded after execution.

### Local acceptance — 10 November 2026

Release solution build passed with zero warnings/errors; locked restore passed. Existing suites passed: 62 unit, four architecture and 95 PostgreSQL/API integration tests. The final backup suite passed all 17 cases without skips, including real encryption/restoration, wrong/truncated/tampered data, mismatch detection, two-account API isolation, session/token revocation, cancellation, concurrent writes and preservation of another branch's migration history. Local reports are under `.tmp/backup-results`; the rest of the backend was checked separately under `.tmp/backend-acceptance`.

Real Windows disabled-task registration/removal passed. The persistent `\Sensei\SenseiBackup` task was installed and manually launched; its last result was 0 (today's existing copy was correctly skipped). Its next scheduled execution was 11 November 2026 at 20:00 Minsk time. age 1.3.2 was installed through the checksum-pinned Go source option because release-asset downloads were slow.

A real encrypted copy was created in `D:\SenseiBackups`, then fully verified in a temporary database: backup ID `1acbb37861c94311b2ed4f56682369a3`. The verification database was removed. The source uses the existing Compose volume and was not migrated. Its history includes `20261003161149_WorkContextSnapshots`, absent from this checkout, and lacks this checkout's `20261105090353_ReviewedLearningPacks`. Generic backup/verification succeeds; operational restore preparation deliberately requires a matching backend build. The new CI workflow has not been run remotely.

### Android recovery regression — 15 November 2026

Recovery now explicitly revokes Android grants, so restored connections are reported as revoked alongside CLI connections. Security-stamp rotation already denied the old Android credentials; this change also makes the stored grant state and connection list accurate. No migration is required.

Locked restore and the Release test build passed. All 18 backup tests passed with real PostgreSQL 18 and age encryption enabled, with no skips. The new regression first failed on the unrevised Android grant. It now verifies CLI/Android grant flags and preparation counts, rejected old cookies/access/refresh tokens, the connection list after password sign-in, and a working fresh Android authorization. The host and its OAuth keys stay unchanged throughout this regression, so key replacement cannot explain token rejection. The encrypted round-trip case also includes an Android connection and verifies that the original database's Android access still works.

Evidence: `.tmp/recovery-mobile-validation/backup-final.trx`, `.tmp/recovery-mobile-validation/mobile-recovery-before.trx`, `.tmp/recovery-mobile-validation/recovery.json` and `.tmp/recovery-mobile-final.log`. Tests used disposable databases and keys; the working database was unchanged. Remote CI was not run.

The installed backup tool was updated through a separate staging directory. Its host/backup assemblies match the test output by SHA-256, and the installed executable passed its launch check. Configuration and the scheduled task XML remained unchanged. The previous installation is retained at `%LOCALAPPDATA%\Sensei\Backup\tool-before-20261115-mobile-recovery` for rollback; `.tmp/recovery-mobile-validation/installation.json` records the checks. This update does not migrate the development database or remove the exact-schema recovery requirement.
