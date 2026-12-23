# Backups and access hardening — design

Date: 2026-12-23. Approved by Ricardo.

## 1. Backups

- Copies are made with SQLite's online backup API, never by copying `gamer.db`: committed data may still live in `gamer.db-wal`.
- Triggers: daily (at startup and then hourly, when the last copy is older than 24 h), manual, before applying migrations, before a restore.
- A failed copy before a migration aborts startup; the error is written to `data/startup-error.log`.
- Location: `%LOCALAPPDATA%\Gamer\Backups` (`Backups:Directory` overrides it). Debug builds use `Gamer-Debug` so development data never mixes with the real library.
- Retention: the 10 newest daily/manual copies plus the 5 newest safety copies (before migration/restore).
- Restore: refuses while a price or Steam refresh runs (409), checks integrity and rejects copies from a newer app version, saves the current state, copies the backup into the live database, applies pending migrations and seeds. If anything fails, the saved state is put back.
- API (authorized): `GET /api/backups`, `POST /api/backups`, `GET /api/backups/{id}/file`, `POST /api/backups/{id}/restore`.
- UI: "Cópias de segurança" card in Settings, with a confirmation that states what will be lost.

## 2. Access

- `data/auth.json` holds a random JWT key (generated on first start) and the password hash. It is separate from the database so that restoring a backup never brings back an old password.
- `Auth:Password` in `appsettings.json` is only the initial password. While it is still the default (`gamer`), login works only from the PC running the API and returns `MustChangePassword` instead of a token.
- `PUT /api/auth/password` verifies the current password, stores the new hash (8+ characters), rotates the JWT key (signing out every other device) and returns a new token.
- Login and password changes share a limit of 5 attempts per minute per address (429).
- Forgotten password: delete `data/auth.json` on the PC and start again.
- Out of scope: HTTPS.

## 3. Dependency

- Packages that bring `Microsoft.Extensions.Validation` 10.0.14 move to 10.0.16 (CVE-2026-136568).

## Testing

Copy with data still in the WAL, retention, restore (including an older schema), corrupted copy, first login, password change, session invalidation and attempt limit.
