using Th11s.ACMEServer.Model.Primitives;

namespace Th11s.ACMEServer.Model.Challenges;

public class DnsPersistChallenge : Challenge
{
    public DnsPersistChallenge(Authorization authorization, IEnumerable<string> issuerDomainNames)
        : base(authorization, ChallengeTypes.DnsPersist01)
    {
        IssuerDomainNames = [..issuerDomainNames];
    }

    public DnsPersistChallenge(
        ChallengeId challengeId,
        ChallengeStatus status,
        string type,
        string[] issuerDomainNames,
        string? ancestorDomain,
        DateTimeOffset? validated,
        AcmeError? error
    ) : base(challengeId, status, type, validated, error)
    {
        IssuerDomainNames = issuerDomainNames;
        AncestorDomain = ancestorDomain;
    }

    public string[] IssuerDomainNames { get; }

    public string? AncestorDomain { get; set; }
}