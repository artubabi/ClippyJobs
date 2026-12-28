# ADR-020: Demo Users in Microsoft Identity, Created by the Migrator

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
The IdP kept its users in two tables of its own and provisioned them from the configuration ([ADR-005](ADR-005-openiddict-idp-jwt-roles.md)). The set-up scripts had to generate a password and its hash and write both to `.env`. ClippyJobs is a demonstration with synthetic data, so a user should be able to sign in without looking up a generated password.

## Decision
- Users, password hashes and roles are stored in the tables of Microsoft Identity (ASP.NET Core Identity) in the schema `idp`. They replace the tables `Users` and `UserRoles`.
- Passwords are hashed only by the `PasswordHasher` of Microsoft Identity with its default settings.
- The database migrator creates a fixed list of demo users with `UserManager`, in code and not from the configuration ([8.2](../08-crosscutting-concepts.md#82-persistence)). The password of a demo user is the same as the login. There is no password setup at the first sign-in and no password reset.
- Accounts from before this decision are not kept.
- The clients stay in the configuration.

Rejected: an SQL script with the users. The hashes would be made by hand and stored in the repository, the normalised names and stamps filled by hand, and a schema script would contain data ([ADR-004](ADR-004-ef-core-mapping-dbup-migrations.md)).

## Consequences
- (+) Known tables and a known API for users and roles.
- (+) No user data in `.env`, and every installation has the same accounts.
- (−) Everyone who reaches the app and knows or guesses a login can sign in, so this version must never hold real data.
- (−) The migrator depends on the infrastructure of the IdP.
