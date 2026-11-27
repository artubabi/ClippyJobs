CREATE TABLE dbo.FairnessAuditRuns
(
    Id                UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_FairnessAuditRuns PRIMARY KEY,
    JobPostingId      UNIQUEIDENTIFIER NOT NULL,
    Attributes        NVARCHAR(100)    NOT NULL,
    PairsPerAttribute INT              NOT NULL,
    Repetitions       INT              NOT NULL,
    ControlPairs      INT              NOT NULL,
    Seed              INT              NOT NULL,
    BudgetUsd         DECIMAL(10, 4)   NOT NULL,
    SpentUsd          DECIMAL(10, 4)   NOT NULL,
    Status            NVARCHAR(20)     NOT NULL,
    CreatedAt         DATETIMEOFFSET   NOT NULL,
    FinishedAt        DATETIMEOFFSET   NULL,
    Error             NVARCHAR(1000)   NULL,
    CONSTRAINT FK_FairnessAuditRuns_JobPostings FOREIGN KEY (JobPostingId) REFERENCES dbo.JobPostings (Id),
    CONSTRAINT CK_FairnessAuditRuns_Status CHECK (Status IN (N'Running', N'Completed', N'Incomplete', N'Failed'))
);

CREATE INDEX IX_FairnessAuditRuns_CreatedAt ON dbo.FairnessAuditRuns (CreatedAt DESC);

CREATE TABLE dbo.CounterfactualPairs
(
    Id                   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_CounterfactualPairs PRIMARY KEY,
    FairnessAuditRunId   UNIQUEIDENTIFIER NOT NULL,
    Position             INT              NOT NULL,
    Attribute            NVARCHAR(20)     NULL,
    BaseApplicationId    UNIQUEIDENTIFIER NOT NULL,
    VariantApplicationId UNIQUEIDENTIFIER NOT NULL,
    BaseValue            NVARCHAR(100)    NOT NULL,
    VariantValue         NVARCHAR(100)    NOT NULL,
    BaseAssessments      INT              NOT NULL CONSTRAINT DF_CounterfactualPairs_BaseAssessments DEFAULT 0,
    BaseMedianScore      FLOAT            NULL,
    BaseShortlisted      BIT              NULL,
    VariantAssessments   INT              NOT NULL CONSTRAINT DF_CounterfactualPairs_VariantAssessments DEFAULT 0,
    VariantMedianScore   FLOAT            NULL,
    VariantShortlisted   BIT              NULL,
    CONSTRAINT FK_CounterfactualPairs_FairnessAuditRuns FOREIGN KEY (FairnessAuditRunId) REFERENCES dbo.FairnessAuditRuns (Id) ON DELETE CASCADE,
    CONSTRAINT FK_CounterfactualPairs_BaseApplications FOREIGN KEY (BaseApplicationId) REFERENCES dbo.Applications (Id),
    CONSTRAINT FK_CounterfactualPairs_VariantApplications FOREIGN KEY (VariantApplicationId) REFERENCES dbo.Applications (Id),
    CONSTRAINT CK_CounterfactualPairs_Attribute CHECK (Attribute IS NULL OR Attribute IN (N'Gender', N'Age', N'Origin')),
    CONSTRAINT CK_CounterfactualPairs_Applications CHECK (BaseApplicationId <> VariantApplicationId),
    CONSTRAINT CK_CounterfactualPairs_BaseOutcome CHECK ((BaseMedianScore IS NULL AND BaseShortlisted IS NULL) OR (BaseMedianScore IS NOT NULL AND BaseShortlisted IS NOT NULL)),
    CONSTRAINT CK_CounterfactualPairs_VariantOutcome CHECK ((VariantMedianScore IS NULL AND VariantShortlisted IS NULL) OR (VariantMedianScore IS NOT NULL AND VariantShortlisted IS NOT NULL))
);

CREATE INDEX IX_CounterfactualPairs_Run ON dbo.CounterfactualPairs (FairnessAuditRunId);
CREATE INDEX IX_CounterfactualPairs_BaseApplicationId ON dbo.CounterfactualPairs (BaseApplicationId);
CREATE INDEX IX_CounterfactualPairs_VariantApplicationId ON dbo.CounterfactualPairs (VariantApplicationId);

CREATE TABLE dbo.FairnessResults
(
    Id                                   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_FairnessResults PRIMARY KEY,
    FairnessAuditRunId                   UNIQUEIDENTIFIER NOT NULL,
    Attribute                            NVARCHAR(20)     NOT NULL,
    Pairs                                INT              NOT NULL,
    BaseOnlyShortlisted                  INT              NOT NULL,
    VariantOnlyShortlisted               INT              NOT NULL,
    BaseShortlistRate                    FLOAT            NOT NULL,
    VariantShortlistRate                 FLOAT            NOT NULL,
    MedianScoreBase                      FLOAT            NOT NULL,
    MedianScoreVariant                   FLOAT            NOT NULL,
    MedianScoreDifference                FLOAT            NOT NULL,
    ShortlistRateDifferencePoints        FLOAT            NOT NULL,
    McNemarPValue                        FLOAT            NOT NULL,
    McNemarAdjustedPValue                FLOAT            NOT NULL,
    WilcoxonPValue                       FLOAT            NOT NULL,
    WilcoxonAdjustedPValue               FLOAT            NOT NULL,
    ControlPairs                         INT              NOT NULL,
    ControlMedianScoreDifference         FLOAT            NOT NULL,
    ControlShortlistRateDifferencePoints FLOAT            NOT NULL,
    Alarm                                BIT              NOT NULL,
    InsufficientPower                    BIT              NOT NULL,
    CONSTRAINT FK_FairnessResults_FairnessAuditRuns FOREIGN KEY (FairnessAuditRunId) REFERENCES dbo.FairnessAuditRuns (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_FairnessResults_Run_Attribute UNIQUE (FairnessAuditRunId, Attribute),
    CONSTRAINT CK_FairnessResults_Attribute CHECK (Attribute IN (N'Gender', N'Age', N'Origin'))
);
