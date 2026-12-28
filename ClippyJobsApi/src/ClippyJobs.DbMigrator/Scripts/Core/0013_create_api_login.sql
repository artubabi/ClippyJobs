IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'clippyjobs_api')
    EXEC (N'CREATE LOGIN clippyjobs_api WITH PASSWORD = N''$ApiDbPassword$'', CHECK_POLICY = OFF');
GO

CREATE USER clippyjobs_api FOR LOGIN clippyjobs_api WITH DEFAULT_SCHEMA = dbo;
GO

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO clippyjobs_api;
DENY UPDATE, DELETE ON dbo.AuditLogEntries TO clippyjobs_api;
DENY SELECT, INSERT, UPDATE, DELETE ON dbo.SchemaVersions TO clippyjobs_api;
GO
