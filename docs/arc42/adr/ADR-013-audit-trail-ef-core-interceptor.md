# ADR-013: Audit Trail Through an EF Core SaveChanges Interceptor

[← Back to architecture decisions](../09-architecture-decisions.md)

**Status:** Accepted

## Context
Every application submission, recruiter decision and agent action must be recorded (F8). If every application service wrote audit entries explicitly, the code would repeat itself and a new use case could easily forget the entry.

## Decision
- An EF Core `SaveChangesInterceptor` (`AuditSaveChangesInterceptor` in `Core.Infrastructure`) inspects the change tracker and writes `AuditLogEntry` rows in the same transaction.
- The actor comes from the `ICurrentActorAccessor` port, and the reason comes from entities that implement `IHasAuditReason`.
- Details: [8.11](../08-crosscutting-concepts.md#811-auditing).

## Consequences
- (+) Auditing does not depend on service code, so it cannot be forgotten.
- (+) Audit entries and changes are committed atomically.
- (−) Entries describe data changes (entity, property, old → new) rather than intentions. The reason must be stored on the entity when it matters (e.g. rejection).
- (−) Changes made outside EF Core (raw SQL) are not audited. Raw SQL writes are not allowed in Core.
