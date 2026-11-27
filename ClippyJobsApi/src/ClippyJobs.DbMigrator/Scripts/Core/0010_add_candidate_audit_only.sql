ALTER TABLE dbo.Candidates ADD IsAuditOnly BIT NOT NULL CONSTRAINT DF_Candidates_IsAuditOnly DEFAULT 0;
