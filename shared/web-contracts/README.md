# Shared web contracts

The learner and admin apps use this private, type-only package for HTTP payloads they both consume. Import with `import type` from `@sensei/web-contracts`. The package adds no runtime bundle or framework dependency. Account and invitation objects describe payloads; they do not grant permissions.

Change common transport shapes here. Keep routing, request functions, authorization checks and component state in their owning app. After changing declarations, refresh the local file dependency in both consumers (a clean `npm ci` in each app uses the current source), then run both builds. The learner-facing modules re-export these types for their existing callers.
