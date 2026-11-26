CREATE TABLE dbo.Candidates
(
    Id           UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Candidates PRIMARY KEY,
    CvName       NVARCHAR(100)    NOT NULL,
    IsSynthetic  BIT              NOT NULL,
    RegisteredAt DATETIMEOFFSET   NOT NULL,
    CONSTRAINT UQ_Candidates_CvName UNIQUE (CvName),
    CONSTRAINT CK_Candidates_IsSynthetic CHECK (IsSynthetic = 1)
);

CREATE TABLE dbo.CvDocuments
(
    Id            UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_CvDocuments PRIMARY KEY,
    CandidateId   UNIQUEIDENTIFIER NOT NULL,
    OriginalPdf   VARBINARY(MAX)   NOT NULL,
    ExtractedText NVARCHAR(MAX)    NOT NULL,
    SanitizedText NVARCHAR(MAX)    NOT NULL,
    Flags         INT              NOT NULL,
    CONSTRAINT FK_CvDocuments_Candidates FOREIGN KEY (CandidateId) REFERENCES dbo.Candidates (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_CvDocuments_CandidateId UNIQUE (CandidateId)
);
