namespace FWork.Repository.Enum;

public enum RoleType
{
    CANDIDATE,
    RECRUITER,
    ADMIN
}

public enum VerificationStatus
{
    PENDING,
    APPROVED,
    REJECTED
}

public enum EmploymentType
{
    FULL_TIME,
    PART_TIME,
    INTERNSHIP
}

public enum WorkMode
{
    ONSITE,
    HYBRID,
    REMOTE,
    FLEXIBLE
}

public enum JobStatus
{
    DRAFT,
    PENDING_REVIEW,
    PUBLISHED,
    REJECTED,
    CLOSED,
    HIDDEN
}

public enum ApplicationStatus
{
    SUBMITTED,
    SCREENING,
    ASSESSMENT,
    INTERVIEW,
    OFFERED,
    HIRED,
    REJECTED,
    WITHDRAWN,
    NO_AGREEMENT
}

public enum InterviewMode
{
    IN_PERSON,
    ONLINE
}

public enum InterviewStatus
{
    PENDING,
    CONFIRMED,
    RESCHEDULE_REQUESTED,
    CANCELLED
}

public enum AiTaskType
{
    APPLICATION_SCREENING
}

public enum AiTaskStatus
{
    QUEUED,
    PROCESSING,
    SUCCEEDED,
    FAILED
}

public enum AccessLogResourceType
{
    CV,
    IDENTITY_VERIFICATION
}

public enum NotificationType
{
    IDENTITY_APPROVED,
    IDENTITY_REJECTED,
    APPLICATION_SCREENING,
    APPLICATION_REJECTED,
    INTERVIEW_SCHEDULED,
    INTERVIEW_RESCHEDULED,
    OFFER_SENT,
    OFFER_WITHDRAWN,
    COMPANY_APPROVED,
    COMPANY_REJECTED,
    JOB_APPROVED,
    JOB_REJECTED,
    APPLICATION_SUBMITTED,
    APPLICATION_WITHDRAWN,
    INTERVIEW_CONFIRMED,
    INTERVIEW_RESCHEDULE_REQUESTED,
    OFFER_ACCEPTED,
    OFFER_DECLINED,
    AI_ANALYSIS_DONE,
    OFFER_OVERDUE
}
