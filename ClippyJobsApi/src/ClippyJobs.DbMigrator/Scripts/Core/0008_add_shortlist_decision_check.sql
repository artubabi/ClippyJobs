ALTER TABLE dbo.ShortlistProposals ADD CONSTRAINT CK_ShortlistProposals_Decision CHECK (
    (Status = N'PendingReview' AND DecidedAt IS NULL AND WasModified IS NULL AND DecisionReason IS NULL)
 OR (Status = N'Accepted' AND DecidedAt IS NOT NULL AND WasModified IS NOT NULL AND DecisionReason IS NULL)
 OR (Status = N'Dismissed' AND DecidedAt IS NOT NULL AND WasModified IS NULL AND DecisionReason IS NOT NULL));
