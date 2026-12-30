using FWork.Repository.Enum;

namespace FWork.Service.ApplicationService;

public static class ApplicationStateMachine
{
    public static readonly ApplicationStatus[] ActiveStatuses =
    [
        ApplicationStatus.SUBMITTED,
        ApplicationStatus.SCREENING,
        ApplicationStatus.ASSESSMENT,
        ApplicationStatus.INTERVIEW,
        ApplicationStatus.OFFERED
    ];

    public static readonly ApplicationStatus[] EndedStatuses =
    [
        ApplicationStatus.HIRED,
        ApplicationStatus.REJECTED,
        ApplicationStatus.WITHDRAWN,
        ApplicationStatus.NO_AGREEMENT
    ];

    private static readonly Dictionary<(ApplicationStatus From, ApplicationStatus To), RoleType[]> AllowedTransitions = new()
    {
        [(ApplicationStatus.SUBMITTED, ApplicationStatus.SCREENING)] = [RoleType.RECRUITER],
        [(ApplicationStatus.SUBMITTED, ApplicationStatus.REJECTED)] = [RoleType.RECRUITER],
        [(ApplicationStatus.SUBMITTED, ApplicationStatus.WITHDRAWN)] = [RoleType.CANDIDATE],

        [(ApplicationStatus.SCREENING, ApplicationStatus.ASSESSMENT)] = [RoleType.RECRUITER],
        [(ApplicationStatus.SCREENING, ApplicationStatus.INTERVIEW)] = [RoleType.RECRUITER],
        [(ApplicationStatus.SCREENING, ApplicationStatus.REJECTED)] = [RoleType.RECRUITER],
        [(ApplicationStatus.SCREENING, ApplicationStatus.WITHDRAWN)] = [RoleType.CANDIDATE],

        [(ApplicationStatus.ASSESSMENT, ApplicationStatus.INTERVIEW)] = [RoleType.RECRUITER],
        [(ApplicationStatus.ASSESSMENT, ApplicationStatus.REJECTED)] = [RoleType.RECRUITER],
        [(ApplicationStatus.ASSESSMENT, ApplicationStatus.WITHDRAWN)] = [RoleType.CANDIDATE],

        [(ApplicationStatus.INTERVIEW, ApplicationStatus.OFFERED)] = [RoleType.RECRUITER],
        [(ApplicationStatus.INTERVIEW, ApplicationStatus.REJECTED)] = [RoleType.RECRUITER],
        [(ApplicationStatus.INTERVIEW, ApplicationStatus.WITHDRAWN)] = [RoleType.CANDIDATE],

        [(ApplicationStatus.OFFERED, ApplicationStatus.HIRED)] = [RoleType.CANDIDATE],
        [(ApplicationStatus.OFFERED, ApplicationStatus.NO_AGREEMENT)] = [RoleType.CANDIDATE, RoleType.RECRUITER]
    };

    public static bool CanTransition(ApplicationStatus from, ApplicationStatus to, RoleType actorRole)
        => AllowedTransitions.TryGetValue((from, to), out var allowedRoles)
            && allowedRoles.Contains(actorRole);
}
