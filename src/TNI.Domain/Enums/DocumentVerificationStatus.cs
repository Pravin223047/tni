namespace TNI.Domain.Enums;

public enum DocumentVerificationStatus
{
    Pending = 1,
    Processing = 2,
    Verified = 3,
    Rejected = 4,
    RequiresReview = 5,
    Failed = 6
}