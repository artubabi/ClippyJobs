IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Applications_Candidate_Posting' AND parent_object_id = OBJECT_ID(N'dbo.Applications'))
BEGIN
    ALTER TABLE dbo.Applications DROP CONSTRAINT UQ_Applications_Candidate_Posting;
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Applications_Candidate_Posting_Active' AND object_id = OBJECT_ID(N'dbo.Applications'))
BEGIN
    CREATE UNIQUE INDEX UX_Applications_Candidate_Posting_Active
        ON dbo.Applications (CandidateId, JobPostingId)
        WHERE Stage <> N'Rejected';
END;
