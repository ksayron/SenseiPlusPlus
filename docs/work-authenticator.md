# Work account: verify sensitive actions without signing out

This is **step-up verification**, not a second step at login. A Work user with a local password can pair an authenticator from the current web client. Password sign-in, Personal, mobile and CLI login are unchanged. Existing organization roles and resource permissions still apply after verification.

1. In Work security settings, enter your current password. Scan the QR code with an authenticator (or enter the setup key). The setup expires after five minutes and only works in the browser session that requested it. Starting another setup replaces it.
2. Enter the six-digit code, then save the eight recovery codes somewhere outside Sensei. Each can be used once. The enrollment code is already spent; wait for the authenticator to display a new code before using it again.
3. When prompted for an enrolled account, use a new app code or one unused recovery code. A successful check lasts five minutes in this signed-in browser only. Signing in again does **not** substitute for an enrolled factor. Recovery-code replacement and authenticator removal each require fresh, single-use factor proof, even during a verified session. Replacing recovery codes invalidates the old list and other browsers' verification.
4. If the phone is lost, use a recovery code to remove the old authenticator and enroll a new one. There is deliberately no password-only factor-reset route. With no phone and no recovery code, involve the deployment administrator; this feature provides no end-user bypass.

No public IP, SMS, external QR service or mobile callback is required. The authenticator and server clocks should be synchronized. Use HTTPS outside localhost. TOTP is not phishing-resistant.

## Deployment notes

- No migration or new service: the existing Identity user-token table holds account-specific, Data-Protection-encrypted setup/factor state. Preserve the server's Data Protection key ring together with protected backups; losing it can make enrolled factors unreadable. Do not log provisioning URIs/keys, verification codes, recovery codes or request/response bodies containing them.
- Factor state includes a last-accepted time step and hashes of high-entropy recovery codes. Transactional per-account PostgreSQL locks serialize enrollment, proof consumption, replacement and removal across host instances. Time step is 30 seconds with a one-step tolerance. Eight management/proof requests per account per minute are allowed on each host process; clustered hosting needs a shared or gateway limiter. Endpoints require the existing authenticated cookie and normal CSRF handling.
- Recovery finalization invalidates browser sessions and pending enrollment but preserves active factor state. As with any point-in-time restore, data reverts to the snapshot date: review factor changes since the snapshot and replace recovery codes before reopening access.
- Existing recent-auth gates include GitLab start/disconnect/mapping review, Work account offboarding, account linking and company model configuration. Saving GitLab instance credentials requires step-up when enrolled, without adding a password prompt for unenrolled managers. Routine reads and synchronization do not acquire new privileges.
- Users without a local password cannot start enrollment using this flow. This feature does not demand enrollment or replace sign-in MFA.
