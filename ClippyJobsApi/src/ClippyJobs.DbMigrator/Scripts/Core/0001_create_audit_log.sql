CREATE TABLE dbo.AuditLogEntries
(
    Id            UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_AuditLogEntries PRIMARY KEY,
    Actor         NVARCHAR(20)     NOT NULL,
    Action        NVARCHAR(1000)   NOT NULL,
    EntityType    NVARCHAR(100)    NOT NULL,
    EntityId      NVARCHAR(100)    NOT NULL,
    Reason        NVARCHAR(1000)   NULL,
    CorrelationId NVARCHAR(64)     NULL,
    OccurredAt    DATETIMEOFFSET   NOT NULL
);

CREATE INDEX IX_AuditLogEntries_Entity ON dbo.AuditLogEntries (EntityType, EntityId, OccurredAt);
