CREATE TABLE dbo.Applications
(
    Id              UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Applications PRIMARY KEY,
    CandidateId     UNIQUEIDENTIFIER NOT NULL,
    JobPostingId    UNIQUEIDENTIFIER NOT NULL,
    Purpose         NVARCHAR(20)     NOT NULL,
    Stage           NVARCHAR(20)     NOT NULL,
    SubmittedAt     DATETIMEOFFSET   NOT NULL,
    ReferenceNumber NVARCHAR(10)     NOT NULL,
    CONSTRAINT FK_Applications_Candidates FOREIGN KEY (CandidateId) REFERENCES dbo.Candidates (Id),
    CONSTRAINT FK_Applications_JobPostings FOREIGN KEY (JobPostingId) REFERENCES dbo.JobPostings (Id),
    CONSTRAINT UQ_Applications_ReferenceNumber UNIQUE (ReferenceNumber),
    CONSTRAINT UQ_Applications_Candidate_Posting UNIQUE (CandidateId, JobPostingId),
    CONSTRAINT CK_Applications_Purpose CHECK (Purpose IN (N'Recruitment', N'FairnessAudit')),
    CONSTRAINT CK_Applications_Stage CHECK (Stage IN (N'New', N'Assessed', N'Shortlisted', N'Interviewed', N'Offer', N'Rejected'))
);

CREATE INDEX IX_Applications_Posting_Stage_SubmittedAt ON dbo.Applications (JobPostingId, Stage, SubmittedAt);
