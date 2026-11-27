ALTER TABLE dbo.ShortlistProposals ADD
    WasModified    BIT              NULL,
    DecisionReason NVARCHAR(1000)   NULL,
    DecidedAt      DATETIMEOFFSET   NULL;

ALTER TABLE dbo.ShortlistProposals DROP CONSTRAINT CK_ShortlistProposals_Status;
ALTER TABLE dbo.ShortlistProposals ADD CONSTRAINT CK_ShortlistProposals_Status CHECK (Status IN (N'PendingReview', N'Accepted', N'Dismissed'));
