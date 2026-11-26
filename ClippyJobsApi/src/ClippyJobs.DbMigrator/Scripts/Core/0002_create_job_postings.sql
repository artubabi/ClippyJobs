CREATE TABLE dbo.JobPostings
(
    Id          UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_JobPostings PRIMARY KEY,
    Title       NVARCHAR(200)    NOT NULL,
    Description NVARCHAR(4000)   NOT NULL,
    Status      NVARCHAR(20)     NOT NULL,
    CreatedAt   DATETIMEOFFSET   NOT NULL,
    PublishedAt DATETIMEOFFSET   NULL,
    ClosedAt    DATETIMEOFFSET   NULL,
    CONSTRAINT CK_JobPostings_Status CHECK (Status IN (N'Draft', N'Published', N'Closed'))
);

CREATE INDEX IX_JobPostings_Status_CreatedAt ON dbo.JobPostings (Status, CreatedAt DESC);

CREATE TABLE dbo.JobRequirements
(
    Id           UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_JobRequirements PRIMARY KEY,
    JobPostingId UNIQUEIDENTIFIER NOT NULL,
    Description  NVARCHAR(500)    NOT NULL,
    Kind         NVARCHAR(20)     NOT NULL,
    Weight       INT              NOT NULL,
    Position     INT              NOT NULL,
    CONSTRAINT FK_JobRequirements_JobPostings FOREIGN KEY (JobPostingId) REFERENCES dbo.JobPostings (Id) ON DELETE CASCADE,
    CONSTRAINT CK_JobRequirements_Kind CHECK (Kind IN (N'Mandatory', N'NiceToHave')),
    CONSTRAINT CK_JobRequirements_Weight CHECK (Weight BETWEEN 1 AND 5)
);

CREATE INDEX IX_JobRequirements_JobPostingId ON dbo.JobRequirements (JobPostingId, Position);
