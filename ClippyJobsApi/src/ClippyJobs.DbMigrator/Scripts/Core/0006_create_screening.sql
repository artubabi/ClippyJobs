CREATE TABLE dbo.ScreeningRuns
(
    Id             UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ScreeningRuns PRIMARY KEY,
    JobPostingId   UNIQUEIDENTIFIER NOT NULL,
    Purpose        NVARCHAR(20)     NOT NULL,
    Mode           NVARCHAR(20)     NOT NULL,
    RequestedCount INT              NOT NULL,
    Status         NVARCHAR(20)     NOT NULL,
    MaxTurns       INT              NOT NULL,
    MaxBudgetUsd   DECIMAL(10, 4)   NOT NULL,
    CostUsd        DECIMAL(10, 4)   NOT NULL,
    Turns          INT              NOT NULL,
    CreatedAt      DATETIMEOFFSET   NOT NULL,
    StartedAt      DATETIMEOFFSET   NULL,
    FinishedAt     DATETIMEOFFSET   NULL,
    CanaryToken    NVARCHAR(100)    NOT NULL,
    Error          NVARCHAR(1000)   NULL,
    Version        INT              NOT NULL CONSTRAINT DF_ScreeningRuns_Version DEFAULT 0,
    RowVersion     ROWVERSION       NOT NULL,
    CONSTRAINT FK_ScreeningRuns_JobPostings FOREIGN KEY (JobPostingId) REFERENCES dbo.JobPostings (Id),
    CONSTRAINT CK_ScreeningRuns_Purpose CHECK (Purpose IN (N'Recruitment', N'FairnessAudit')),
    CONSTRAINT CK_ScreeningRuns_Mode CHECK (Mode IN (N'Shortlist', N'SingleAssessment')),
    CONSTRAINT CK_ScreeningRuns_Status CHECK (Status IN (N'Pending', N'Running', N'Completed', N'LimitExceeded', N'Failed', N'TimedOut'))
);

CREATE INDEX IX_ScreeningRuns_Posting_CreatedAt ON dbo.ScreeningRuns (JobPostingId, CreatedAt DESC);
CREATE INDEX IX_ScreeningRuns_Status_CreatedAt ON dbo.ScreeningRuns (Status, CreatedAt);

CREATE TABLE dbo.ScreeningRunApplications
(
    ScreeningRunId UNIQUEIDENTIFIER NOT NULL,
    ApplicationId  UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_ScreeningRunApplications PRIMARY KEY (ScreeningRunId, ApplicationId),
    CONSTRAINT FK_ScreeningRunApplications_ScreeningRuns FOREIGN KEY (ScreeningRunId) REFERENCES dbo.ScreeningRuns (Id) ON DELETE CASCADE,
    CONSTRAINT FK_ScreeningRunApplications_Applications FOREIGN KEY (ApplicationId) REFERENCES dbo.Applications (Id)
);

CREATE INDEX IX_ScreeningRunApplications_ApplicationId ON dbo.ScreeningRunApplications (ApplicationId);

CREATE TABLE dbo.Assessments
(
    Id                  UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Assessments PRIMARY KEY,
    ScreeningRunId      UNIQUEIDENTIFIER NOT NULL,
    ApplicationId       UNIQUEIDENTIFIER NOT NULL,
    Score               INT              NOT NULL,
    Recommendation      NVARCHAR(20)     NOT NULL,
    Rationale           NVARCHAR(4000)   NOT NULL,
    RequiresHumanReview BIT              NOT NULL,
    CONSTRAINT FK_Assessments_ScreeningRuns FOREIGN KEY (ScreeningRunId) REFERENCES dbo.ScreeningRuns (Id) ON DELETE CASCADE,
    CONSTRAINT FK_Assessments_Applications FOREIGN KEY (ApplicationId) REFERENCES dbo.Applications (Id),
    CONSTRAINT UQ_Assessments_Run_Application UNIQUE (ScreeningRunId, ApplicationId),
    CONSTRAINT CK_Assessments_Score CHECK (Score BETWEEN 0 AND 100),
    CONSTRAINT CK_Assessments_Recommendation CHECK (Recommendation IN (N'Shortlist', N'Hold', N'NotRecommended'))
);

CREATE INDEX IX_Assessments_ApplicationId ON dbo.Assessments (ApplicationId);

CREATE TABLE dbo.RequirementEvidence
(
    Id            UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_RequirementEvidence PRIMARY KEY,
    AssessmentId  UNIQUEIDENTIFIER NOT NULL,
    RequirementId UNIQUEIDENTIFIER NOT NULL,
    Level         NVARCHAR(20)     NOT NULL,
    CvQuote       NVARCHAR(500)    NOT NULL,
    CONSTRAINT FK_RequirementEvidence_Assessments FOREIGN KEY (AssessmentId) REFERENCES dbo.Assessments (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_RequirementEvidence_Assessment_Requirement UNIQUE (AssessmentId, RequirementId),
    CONSTRAINT CK_RequirementEvidence_Level CHECK (Level IN (N'Met', N'Partial', N'NotMet'))
);

CREATE TABLE dbo.ShortlistProposals
(
    Id             UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ShortlistProposals PRIMARY KEY,
    ScreeningRunId UNIQUEIDENTIFIER NOT NULL,
    Summary        NVARCHAR(2000)   NOT NULL,
    Status         NVARCHAR(20)     NOT NULL,
    CONSTRAINT FK_ShortlistProposals_ScreeningRuns FOREIGN KEY (ScreeningRunId) REFERENCES dbo.ScreeningRuns (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_ShortlistProposals_ScreeningRun UNIQUE (ScreeningRunId),
    CONSTRAINT CK_ShortlistProposals_Status CHECK (Status IN (N'PendingReview'))
);

CREATE TABLE dbo.ShortlistProposalItems
(
    Id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ShortlistProposalItems PRIMARY KEY,
    ShortlistProposalId UNIQUEIDENTIFIER NOT NULL,
    ApplicationId      UNIQUEIDENTIFIER NOT NULL,
    [Rank]             INT              NOT NULL,
    Justification      NVARCHAR(1000)   NOT NULL,
    CONSTRAINT FK_ShortlistProposalItems_ShortlistProposals FOREIGN KEY (ShortlistProposalId) REFERENCES dbo.ShortlistProposals (Id) ON DELETE CASCADE,
    CONSTRAINT FK_ShortlistProposalItems_Applications FOREIGN KEY (ApplicationId) REFERENCES dbo.Applications (Id),
    CONSTRAINT UQ_ShortlistProposalItems_Proposal_Application UNIQUE (ShortlistProposalId, ApplicationId),
    CONSTRAINT UQ_ShortlistProposalItems_Proposal_Rank UNIQUE (ShortlistProposalId, [Rank]),
    CONSTRAINT CK_ShortlistProposalItems_Rank CHECK ([Rank] >= 1)
);
