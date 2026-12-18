namespace DairyFarm.Api.Entities;

public enum StatementStatus
{
    Uploaded,
    OcrProcessing,
    ReviewRequired,
    Verified,
    Rejected
}

public enum AdjustmentGroup
{
    Unknown,
    Deduction,
    Deposit,
    Balance,
    Other
}
