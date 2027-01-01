# Firebase wiring / security

## What was broken
The app shipped a Firebase Admin SDK service-account key
(`Resources/Raw/admin-sdk.json`) and talked to Firestore via
`Google.Cloud.Firestore`. That key no longer authenticates
(`invalid_grant: Invalid JWT Signature`; the key id is not in Google's
published certs for the service account), so every cloud sync failed
silently. Shipping an Admin SDK key in an app is also critical: anyone
extracting the APK/IPA gets full Firestore admin.

## App-only fix (this branch, no console changes)
- Removed `admin-sdk.json` from the app and the `Google.Cloud.Firestore`
  package.
- Firestore is reached over the REST API
  (`FirestoreRestClient.cs`); no credential is embedded.
- Every query must be scoped by `MultiuserId`; unscoped collection reads
  throw. `GetAllAsync` and order updates are now scoped too (they were not).
- New MultiuserIds are the original short format `QS-####-#####`
  (user decision 2027-01-01 for easy sharing, after warning). Existing
  installs keep their id (short or 128-bit `QS-<32 hex>`) unchanged.
  Generation uses a cryptographic RNG and, when online, a bounded
  Firestore collision check (StorageEntries/Orders/Subscriptions);
  offline first install is never blocked.

## Critical residual risk (needs console change, not done per instruction)
Firestore rules are currently public read/write. Anyone who knows/guesses a
MultiuserId can read/write that user's documents via REST, and rules do not
stop enumeration attempts. Short ids (~810M possibilities) are
guessable/enumerable, so this residual risk is higher than with the
128-bit ids; it was accepted by the user for shareability. Scoping
alone does not fix public rules.

Proper fix when console changes are allowed:
1. Set Firestore rules to deny all client access.
2. Put a server-side proxy (e.g. Cloudflare Worker) in front of Firestore
   holding a *new* service-account key as a server secret, validating
   Firebase Auth ID tokens, scoping every operation to the authenticated
   user's MultiuserId, allowlisting collections/fields, rate limiting.
3. Rotate/revoke both existing service-account keys (they were shipped /
   exposed) and remove them from git history.
