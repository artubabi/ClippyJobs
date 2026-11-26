IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'clippyjobs_idp')
    EXEC (N'CREATE LOGIN clippyjobs_idp WITH PASSWORD = N''$IdpDbPassword$'', CHECK_POLICY = OFF');
GO

EXEC (N'CREATE SCHEMA idp');
GO

CREATE USER clippyjobs_idp FOR LOGIN clippyjobs_idp WITH DEFAULT_SCHEMA = idp;
GO

GRANT CONTROL ON SCHEMA::idp TO clippyjobs_idp;
GO
