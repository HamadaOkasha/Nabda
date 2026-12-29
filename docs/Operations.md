# Running Nabda in production

For whoever sets up and looks after the server: deployment, monitoring, backup and recovery. The settings themselves are explained in [README.md](../README.md).

**No real patient's data may be entered before every condition of spec 25.1 is met:** the company and its PDPC licence, a data protection officer, hosting and backups inside Egypt, and legal texts that a lawyer has approved.

## 1. What runs where

| Part | What it is | Needs |
|---|---|---|
| API and public site | `Nabda.Web.Host`, .NET 10. Also runs the background work: messages, reminders, expiry, deleting old records | Port 8080 behind the proxy, a folder for files, a folder for keys |
| Portal | Files that nginx serves (`Dockerfile.client`) | Nothing else |
| Database | SQL Server 2022 | An encrypted disk |
| Reverse proxy | Holds the certificate, sends `www` to the API and `portal` to nginx | A public address |

The disks of the database, the files, the keys and the backups must be encrypted (BitLocker or LUKS). Uploaded files are encrypted by the application too. The connection to the database must be encrypted: do not put `TrustServerCertificate=True` in a production connection string.

**Secrets.** Keep these in the secret store of the server and one copy in a safe outside it, never beside the backups:

- `Encryption__PassPhrase`. Without it the uploaded files, the secret settings and unsent offline work cannot be read, from a backup either. **Do not change it** once there is data.
- `Authentication__JwtBearer__SecurityKey`. Changing it signs everyone out, and does no other harm.
- The connection string, and the passwords of the message providers.

## 2. The first installation

1. Create an empty database and two logins: one that owns the database, for the Migrator, and one that can only read, write and execute, for the API.
2. Turn on read committed snapshot: `ALTER DATABASE [Nabda] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;`. Set the recovery model to `FULL`.
3. Publish: `dotnet publish src/Nabda.Migrator -c Release -o migrator`, and build the images from `src/Nabda.Web.Host/Dockerfile` (context: the repository) and `Dockerfile.client` (context: `src/Nabda.Web.Host`).
4. Run the Migrator with `ASPNETCORE_ENVIRONMENT=Production`, the two secrets, `App__InitialAdminPassword` and `App__InitialAdminUserName`: `dotnet Nabda.Migrator.dll -q`. It must end with exit code 0.
5. Start the API with the settings below. It refuses to start when an important one is missing, and says which.
6. Mount an `appconfig.production.json` with the real addresses into the portal, as `docker/ng/docker-compose.yml` does. That compose file is for local use: it has no HTTPS.
7. Sign in as the platform admin, change the password, and remove `App__InitialAdminPassword`.
8. Follow the checks in section 4, then make a backup and restore it (section 6) before the first clinic is let in.

| Setting | In production |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production`. Search engines may read the site only then |
| `App__ServerRootAddress`, `App__ClientRootAddress` | The public addresses of the site and of the portal, with `https` |
| `App__CorsOrigins`, `App__PortalOrigins`, `App__PatientOrigins` | The portal, the portal, the site |
| `App__KnownProxies` | The address of the proxy. Without it every visitor shares one limit |
| `FileStorage__RootPath`, `DataProtection__KeysPath` | Two private folders that survive a new version |
| `App__Contact__Phone`, `WhatsApp`, `Email` | How visitors reach you |
| `Notifications__*` | The real providers. `Fake` is refused outside development |

The proxy adds `Strict-Transport-Security`, passes WebSockets on `/signalr` through, and accepts uploads of 6 MB.

## 3. A new version

1. Take a version of `main` whose five checks are green.
2. Make a backup.
3. Run the Migrator of the new version. Then start the new API and the new portal.
4. Do the checks in section 4.

Do this at night: the API is away for less than a minute. Clinics with an offline device can go on meanwhile. Browsers get the new portal the next time it is opened, and clinics that keep it open all day should load the page again.

**Going back.** If nothing was entered since, start the old version again. A migration may have changed the database so that the old version does not work with it: then restore the backup of step 2, which loses what was entered since. Going forward with a fix is usually better.

## 4. After each start

- `https://<site>/health/ready` answers `Healthy`.
- The bare address of the site opens the public site, and `/ar` and `/en` show doctors.
- The portal opens, and a sign-in works. The bell does not show an error (that is SignalR through the proxy).
- `https://<site>/swagger` answers 404.
- A test booking arrives, and its message with it.
- The log has no `ERROR` line since the start.

## 5. Monitoring

Use any service that can call an address, watch the server and send a message to a phone. Hosting it in Egypt matters only if the logs go there, because they can hold names of users.

| Watch | How often | Alarm when |
|---|---|---|
| `/health/ready` from outside | 1 minute | It fails 3 times |
| `/health/live` on the server | 1 minute | It fails 3 times. Restart the API |
| The certificate | Daily | Fewer than 14 days are left |
| Free space on every disk | 5 minutes | Below 20% |
| Processor and memory | 1 minute | Above 85% for 10 minutes |
| `complete.txt` in the newest backup | Daily | It is older than 26 hours |
| `ERROR` and `FATAL` in `App_Data/Logs/Logs.txt` | 5 minutes | Any new line |

The log keeps the last 11 files of 10 MB, so collect it elsewhere if you need more. These errors come from Nabda itself and always need someone:

- a message that failed for good (`IOutboxAlert`): the provider, its balance or a template is wrong,
- few codes confirmed by those who asked for one: codes do not arrive, or someone is abusing them,
- an offline operation that failed: the log has its number, and the clinic sees it under "Needs a decision".

These questions to the database show trouble early. Give a login that can only read to whoever runs them:

```sql
-- Messages that wait too long. More than a few means that the background work or a provider stands still
SELECT COUNT(*) FROM OutboxMessages WHERE ProcessedAt IS NULL AND FailedAt IS NULL AND NextAttemptAt < DATEADD(MINUTE, -15, GETUTCDATE());
-- Messages that failed for good
SELECT TOP 20 Id, EventType, FailedAt FROM OutboxMessages WHERE FailedAt IS NOT NULL ORDER BY FailedAt DESC;
```

**The targets** (spec 3.6) and how to measure them again are in [test/load](../test/load/README.md).

## 6. Backup

| | |
|---|---|
| What | The database, the folder of files and the folder of keys, together |
| Full backup | Every night: `ops/Backup-Nabda.ps1` |
| Log backup | Every 15 minutes: the same script with `-LogOnly`. At most 15 minutes of work are lost |
| Kept | 14 days, then deleted by the script. Keep one backup of each month for a year if the lawyer agrees |
| Second copy | In another building, in Egypt, that the server can write to but not delete from |
| Encryption | An encrypted disk on both sides. SQL Server Standard can also encrypt the backup itself |
| Checked | Every month: `ops/Test-NabdaRestore.ps1` on another server. It restores under another name, checks the database, looks for each file, and deletes it again |

```powershell
.\Backup-Nabda.ps1 -Server localhost -Database Nabda -FilesPath D:\Nabda\Files -KeysPath D:\Nabda\Keys -TargetPath E:\Backup
.\Test-NabdaRestore.ps1 -Server localhost -BackupFolder E:\Backup\full-20270101-010000
```

The scripts need `sqlcmd` and Windows. SQL Server writes the backup itself, so run them on its machine, with an account that both SQL Server and the script may use. On Linux, do the same three steps with `BACKUP DATABASE ... WITH CHECKSUM`, `RESTORE VERIFYONLY` and `rsync`, in this order: files are only added, so each row of the backup then has its file.

A patient who had data deleted may still be in backups until these are too old. After a restore, deletions made since the backup have to be done again: the list of requests in the portal shows them.

## 7. Recovery

| What happened | What to do | Away for |
|---|---|---|
| The API does not answer | Restart it. Read the log for the first error | Minutes |
| A bad version | Section 3, "Going back" | Minutes |
| Data were changed or deleted by mistake | Restore the backup and the logs until just before (`STOPAT`) **under another name**, and copy back what is missing | Hours |
| The database is damaged | Back up the log if that still works, restore the last full backup `WITH NORECOVERY`, then each log, the last one `WITH RECOVERY` | About an hour |
| The server is gone | A new server: section 2 without the Migrator, the secrets from the safe, then the database, files and keys from the second copy | Up to 4 hours |
| Someone got in | Take the API off the net, keep the logs and disks as they are, change the signing key and all passwords, and start the record in the portal under data breaches: the PDPC must know within 72 hours | |

After a restore, tell the clinics to compare their day with their own notes. Offline devices do not send again what they have sent already.

## 8. Every month

- Restore a backup on another server.
- Install the updates of Windows or Linux, SQL Server, .NET and nginx.
- Look at the `Dependency audit` check on GitHub.
- Look through the platform's users, and stop those who left.
