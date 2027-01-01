namespace TNI.Blazor.Models.Admin;

public sealed class AdminPagedResult<T>
{
    public List<T> Items { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

public sealed class AdminDashboardModel
{
    public int Users { get; set; }
    public int HrReviewers { get; set; }
    public int ClaimsTotal { get; set; }
    public int ClaimsLast30Days { get; set; }
    public List<AdminStatusCount> ByStatus { get; set; } = [];
    public decimal TotalClaimed { get; set; }
    public decimal TotalApproved { get; set; }
    public int Documents { get; set; }
    public int DocumentsTotal { get; set; }
    public int DocumentsAwaitingReview { get; set; }
    public int MailSent { get; set; }
    public int MailFailed { get; set; }
    public int JobsPending { get; set; }
    public int PendingClaims { get; set; }
    public int FailedJobs { get; set; }
    public List<AdminMonthlyTrend> MonthlyTrend { get; set; } = [];
    public List<AdminAlert> Alerts { get; set; } = [];
    public List<AdminRecentClaim> RecentClaims { get; set; } = [];
    public List<AdminAuditRow> RecentAudit { get; set; } = [];
    public int RecentClaimsTotal { get; set; }
    public int RecentAuditTotal { get; set; }
}

public sealed class AdminTimelineModel
{
    public string Range { get; set; } = "6m";
    public string Label { get; set; } = "";
    public string Granularity { get; set; } = "month";
    public int TzOffsetMinutes { get; set; }
    public List<AdminTimelineBucket> Buckets { get; set; } = [];
}
public sealed class AdminTimelineBucket
{
    public string Label { get; set; } = "";
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public int Claims { get; set; }
    public decimal Claimed { get; set; }
    public decimal Approved { get; set; }
    public int Users { get; set; }
    public int Documents { get; set; }
}
public sealed class AdminTimelineDrillModel
{
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public int PageSize { get; set; } = 10;
    public int ClaimsTotal { get; set; }
    public int UsersTotal { get; set; }
    public int DocumentsTotal { get; set; }
    public decimal Claimed { get; set; }
    public decimal Approved { get; set; }
    public int ClaimsPage { get; set; } = 1;
    public int UsersPage { get; set; } = 1;
    public int DocumentsPage { get; set; } = 1;
    public List<AdminTimelineDrillClaim> Claims { get; set; } = [];
    public List<AdminTimelineDrillUser> Users { get; set; } = [];
    public List<AdminTimelineDrillDocument> Documents { get; set; } = [];
}
public sealed class AdminTimelineDrillClaim
{
    public Guid Id { get; set; } public string ApplicationNumber { get; set; } = "";
    public string CertificationName { get; set; } = ""; public string ExamCode { get; set; } = "";
    public string Status { get; set; } = ""; public decimal ActualAmountPaid { get; set; }
    public DateTime CreatedAt { get; set; } public string EmployeeName { get; set; } = "";
    public string? EmployeeEmail { get; set; } public string EmployeeId { get; set; } = "";
}
public sealed class AdminTimelineDrillUser
{
    public Guid Id { get; set; } public string FullName { get; set; } = "";
    public string? Email { get; set; } public string? EmployeeId { get; set; }
    public DateTime CreatedAt { get; set; } public bool EmailConfirmed { get; set; }
    public bool IsCompanyEmailVerified { get; set; }
}
public sealed class AdminTimelineDrillDocument
{
    public Guid Id { get; set; } public Guid ApplicationId { get; set; }
    public string ApplicationNumber { get; set; } = ""; public string EmployeeId { get; set; } = "";
    public string CertificationName { get; set; } = ""; public string Type { get; set; } = "";
    public string OriginalFileName { get; set; } = ""; public int VersionNumber { get; set; }
    public bool IsCurrent { get; set; } public string Verification { get; set; } = "";
    public DateTime UploadedAt { get; set; }
}

public sealed class AdminStatusCount { public string Status { get; set; } = ""; public int Count { get; set; } }
public sealed class AdminMonthlyTrend { public string Month { get; set; } = ""; public int Claims { get; set; } public decimal Claimed { get; set; } public decimal Approved { get; set; } }
public sealed class AdminAlert { public string Label { get; set; } = ""; public int Count { get; set; } public string Href { get; set; } = "/admin"; }
public sealed class AdminRecentClaim
{
    public Guid Id { get; set; } public string ApplicationNumber { get; set; } = "";
    public string CertificationName { get; set; } = ""; public string ExamCode { get; set; } = "";
    public string Status { get; set; } = ""; public decimal ActualAmountPaid { get; set; } public DateTime CreatedAt { get; set; }
}

public sealed class AdminUserRow
{
    public Guid Id { get; set; } public string FullName { get; set; } = ""; public string Email { get; set; } = "";
    public string? EmployeeId { get; set; } public bool EmailConfirmed { get; set; }
    public bool IsCompanyEmailVerified { get; set; } public DateTimeOffset? LockoutEnd { get; set; }
    public List<string> Roles { get; set; } = []; public bool IsAdmin { get; set; }
}

public sealed class AdminClaimRow
{
    public Guid Id { get; set; } public string ApplicationNumber { get; set; } = ""; public string EmployeeId { get; set; } = "";
    public string CertificationName { get; set; } = ""; public string ExamCode { get; set; } = ""; public string Status { get; set; } = "";
    public decimal ActualAmountPaid { get; set; } public decimal? HrApprovedAmount { get; set; }
    public DateTime CreatedAt { get; set; } public DateTime UpdatedAt { get; set; }
}

public sealed class AdminDocumentRow
{
    public Guid Id { get; set; } public Guid ApplicationId { get; set; } public string ApplicationNumber { get; set; } = "";
    public string EmployeeId { get; set; } = ""; public string CertificationName { get; set; } = ""; public string Type { get; set; } = "";
    public string OriginalFileName { get; set; } = ""; public int VersionNumber { get; set; } public bool IsCurrent { get; set; }
    public string Verification { get; set; } = ""; public DateTime UploadedAt { get; set; }
}

public sealed class AdminMailModel
{
    public List<AdminDeliveryRow> Deliveries { get; set; } = [];
    public List<AdminDispatchJobRow> DispatchJobs { get; set; } = [];
    public List<AdminFinalJobRow> FinalDecisionJobs { get; set; } = [];
    public int TotalDeliveries { get; set; } public int TotalDispatchJobs { get; set; } public int TotalFinalDecisionJobs { get; set; } public int Page { get; set; } public int PageSize { get; set; }
}
public sealed class AdminDeliveryRow
{
    public Guid Id { get; set; } public Guid ReportId { get; set; } public string ReportType { get; set; } = "";
    public string Status { get; set; } = ""; public int AttemptCount { get; set; }
    public DateTime? SentAtUtc { get; set; } public DateTime CreatedAtUtc { get; set; }
}
public sealed class AdminDispatchJobRow
{
    public Guid Id { get; set; } public Guid ApplicationId { get; set; } public string ApplicationNumber { get; set; } = ""; public string Status { get; set; } = "";
    public int AttemptCount { get; set; } public DateTime NextAttemptAtUtc { get; set; } public DateTime CreatedAtUtc { get; set; }
}
public sealed class AdminFinalJobRow
{
    public Guid Id { get; set; } public Guid ApplicationId { get; set; } public string ApplicationNumber { get; set; } = ""; public string DecisionType { get; set; } = "";
    public string Status { get; set; } = ""; public int AttemptCount { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; } public DateTime CreatedAtUtc { get; set; }
}

public sealed class AdminAuditModel
{
    public List<AdminAuditRow> AdminAudit { get; set; } = [];
    public List<string> Actions { get; set; } = [];
    public List<AdminWorkflowRow> WorkflowEvents { get; set; } = [];
    public int WorkflowTotal { get; set; }
    public int AdminAuditTotal { get; set; }
    public int Total { get; set; } public int Page { get; set; } public int PageSize { get; set; }
    public string AdminIdentity { get; set; } = "";
}
public sealed class AdminAuditRow
{
    public Guid Id { get; set; } public string Action { get; set; } = ""; public string Details { get; set; } = "";
    public string ActorEmail { get; set; } = ""; public DateTime OccurredAtUtc { get; set; }
}
public sealed class AdminWorkflowRow
{
    public Guid ApplicationId { get; set; } public string ApplicationNumber { get; set; } = ""; public string EventType { get; set; } = "";
    public string FromStatus { get; set; } = ""; public string ToStatus { get; set; } = "";
    public string ActorRole { get; set; } = ""; public DateTime OccurredAtUtc { get; set; }
}

public sealed class AdminHealthModel
{
    public string Database { get; set; } = ""; public List<string> PendingMigrations { get; set; } = [];
    public DateTime ServerTimeUtc { get; set; }
    public List<AdminStatusCount> ProcessingJobs { get; set; } = [];
    public List<AdminStatusCount> DispatchJobs { get; set; } = [];
    public List<AdminStatusCount> FinalDecisionJobs { get; set; } = [];
    public List<AdminProcessingJobRow> RecentProcessingJobs { get; set; } = [];
    public List<AdminDispatchJobRow> RecentDispatchJobs { get; set; } = [];
    public List<AdminFinalJobRow> RecentFinalDecisionJobs { get; set; } = [];
    public int ProcessingTotal { get; set; }
    public int DispatchTotal { get; set; }
    public int FinalTotal { get; set; }
}
public sealed class AdminProcessingJobRow
{
    public Guid Id { get; set; } public Guid ApplicationId { get; set; } public string ApplicationNumber { get; set; } = ""; public string Status { get; set; } = "";
    public int AttemptCount { get; set; } public int MaxAttempts { get; set; } public int ProgressPercent { get; set; }
    public string ProgressStage { get; set; } = ""; public DateTime NextAttemptAtUtc { get; set; } public DateTime UpdatedAtUtc { get; set; }
}

public sealed class AdminSettingRow { public string Key { get; set; } = ""; public string? Value { get; set; } }

public sealed class AdminExportCounts
{
    public int Claims { get; set; }
    public int Users { get; set; }
    public int Documents { get; set; }
    public int DocumentsTotal { get; set; }
    public int Audit { get; set; }
}
