ALTER TABLE dbo.FairnessAuditRuns ADD
    AssessmentsPlanned INT        NOT NULL CONSTRAINT DF_FairnessAuditRuns_AssessmentsPlanned DEFAULT 0,
    AssessmentsDone    INT        NOT NULL CONSTRAINT DF_FairnessAuditRuns_AssessmentsDone DEFAULT 0,
    RowVersion         ROWVERSION NOT NULL;
