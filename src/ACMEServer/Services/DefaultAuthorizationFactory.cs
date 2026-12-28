using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Th11s.ACMEServer.Configuration;
using Th11s.ACMEServer.Extensions;
using Th11s.ACMEServer.Model;
using Th11s.ACMEServer.Model.Challenges;

namespace Th11s.ACMEServer.Services;

public class DefaultAuthorizationFactory(
    TimeProvider timeProvider,
    IProfileProvider profileProvider,
    ILinkGenerator linkGenerator,
    IOptions<ACMEServerOptions> serverOptions,
    ILogger<DefaultAuthorizationFactory> logger
    ) : IAuthorizationFactory
{
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly IProfileProvider _profileProvider = profileProvider;
    private readonly ILinkGenerator _linkGenerator = linkGenerator;
    private readonly IOptions<ACMEServerOptions> _serverOptions = serverOptions;
    private readonly ILogger<DefaultAuthorizationFactory> _logger = logger;

    public void CreateAuthorizations(Order order, Dictionary<Identifier, string[]> caaAllowedChallengeTypes)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!_profileProvider.TryGetProfileConfiguration(order.Profile, out var profileConfiguration))
        {
            _logger.ProfileConfigurationNotFound(order.Profile.Value);
            throw AcmeErrors.ServerInternal().AsException();
        }

        var expiryDate = _timeProvider.GetUtcNow().Add(profileConfiguration.AuthorizationValidityPeriod);
        foreach (var identifier in order.Identifiers)
        {
            // TODO: Make allowed challenge types configurable per profile
            var authorization = new Authorization(order, identifier, expiryDate);
            List<string> allowedChallengeTypes = authorization.Identifier.Type switch
            {
                IdentifierTypes.DNS => [..profileConfiguration.AllowedChallengeTypes[IdentifierTypes.DNS]],
                IdentifierTypes.IP => [..profileConfiguration.AllowedChallengeTypes[IdentifierTypes.IP]],
                IdentifierTypes.PermanentIdentifier => [..profileConfiguration.AllowedChallengeTypes[IdentifierTypes.PermanentIdentifier]],
                IdentifierTypes.HardwareModule => [..profileConfiguration.AllowedChallengeTypes[IdentifierTypes.HardwareModule]],

                _ => throw new NotImplementedException($"Challenge for {authorization.Identifier.Type} not implemented"),
            };

            if (authorization.IsWildcard)
            {
                allowedChallengeTypes = [.. allowedChallengeTypes.Intersect(ChallengeTypes.DnsWildcardChallenges)];
            }

            if (caaAllowedChallengeTypes.TryGetValue(identifier, out var caaChallenges))
            {
                allowedChallengeTypes = [.. allowedChallengeTypes.Intersect(caaChallenges)];
            }

            CreateChallenges(authorization, allowedChallengeTypes);

            if (authorization.Challenges.Count == 0)
             {
                 _logger.NoChallengeTypesAvailable(authorization.Identifier, string.Join(",", allowedChallengeTypes));
                 throw AcmeErrors.NoChallengeTypeAvailable(authorization.Identifier, authorization.Order.Profile).AsException();
             }
        }
    }

    private void CreateChallenges(Authorization authorization, List<string> allowedChallengeTypes)
    {
        if (allowedChallengeTypes.Count == 0)
        {
            _logger.NoChallengeTypesAvailable(authorization.Identifier, string.Join(",", allowedChallengeTypes));
            throw AcmeErrors.NoChallengeTypeAvailable(authorization.Identifier, authorization.Order.Profile).AsException();
        }

        // Create the challenges
        foreach (var challengeType in allowedChallengeTypes)
        {
            if (challengeType == ChallengeTypes.DeviceAttest01)
            {
                _ = new DeviceAttestChallenge(authorization);
            }
            else if (challengeType == ChallengeTypes.DnsPersist01)
            {
                var accountUri = _linkGenerator.GetAccount(accountId: authorization.Order.AccountId);
                if ((_serverOptions.Value.CAAIdentities?.Count ?? 0) == 0)
                {
                    _logger.CAAIdentitiesNotConfigured();
                    continue;
                }

                _ = new DnsPersistChallenge(authorization, _serverOptions.Value.GetDnsPersist01IssuerDomainNames());
            }
            else if (ChallengeTypes.TokenChallenges.Contains(challengeType)) { 
                _ = new TokenChallenge(authorization, challengeType);
            }
        }
    }
}
