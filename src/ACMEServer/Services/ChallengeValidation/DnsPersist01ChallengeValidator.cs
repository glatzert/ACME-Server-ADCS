using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using DnsClient;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

using Th11s.ACMEServer.Model;
using Th11s.ACMEServer.Model.Challenges;

namespace Th11s.ACMEServer.Services.ChallengeValidation;

/// <summary>
/// Validates dns-persist-01 challenges as described in the draft (https://datatracker.ietf.org/doc/draft-ietf-acme-dns-persist/01/)
/// The content generally looks like: &lt;acme-caa-identity&gt;;accountUri=&lt;account-uri&gt;;persistUntil=&lt;unix-epoch-seconds&gt;;policy=&lt;policy1&gt;...
/// </summary>
public class DnsPersist01ChallengeValidator(
    [FromKeyedServices(nameof(Dns01ChallengeValidator))] ILookupClient lookupClient,
    ILinkGenerator linkGenerator,
    TimeProvider timeProvider,
    ILogger<DnsPersist01ChallengeValidator> logger)
    : ChallengeValidator(logger)
{
    private readonly ILookupClient _lookupClient = lookupClient;
    private readonly ILinkGenerator _linkGenerator = linkGenerator;
    private readonly TimeProvider _timeProvider = timeProvider;
    private readonly ILogger<DnsPersist01ChallengeValidator> _logger = logger;

    public const string AuthorizationDomainNameLabel = "_validation-persist";
    public const string IPAuthorizationDomainNameLabel = "_ip-validation-persist";
    public const string WildcardPolicy = "wildcard";

    public override string ChallengeType => ChallengeTypes.DnsPersist01;

    public override IEnumerable<string> SupportedIdentiferTypes => [IdentifierTypes.DNS, IdentifierTypes.IP];


    protected override async Task<ChallengeValidationResult> ValidateChallengeInternalAsync(Challenge challenge, Account account, CancellationToken cancellationToken)
    {
        if (challenge is not DnsPersistChallenge dnsPersistChallenge)
        {
            _logger.LogError("Challenge is not of type DnsPersistChallenge.");
            throw new InvalidOperationException("Challenge is not of type DnsPersistChallenge.");
        }

        return challenge.Authorization.Identifier.Type switch {
            IdentifierTypes.DNS => await ValidateDNSIdentifierChallenge(challenge, account, dnsPersistChallenge, cancellationToken),
            IdentifierTypes.IP => await ValidateIPIdentifierChallenge(challenge, account, dnsPersistChallenge, cancellationToken),

            _ => throw new NotSupportedException($"Identifier type '{challenge.Authorization.Identifier.Type}' is not supported.")
        };
    }

    private async Task<ChallengeValidationResult> ValidateDNSIdentifierChallenge(Challenge challenge, Account account, DnsPersistChallenge dnsPersistChallenge, CancellationToken cancellationToken)
    {
        // If an ancestorDomain is set, we need to check that the identifier is a subdomain of the ancestorDomain
        if (dnsPersistChallenge.AncestorDomain is not null && !challenge.Authorization.Identifier.Value.EndsWith($".{dnsPersistChallenge.AncestorDomain}", StringComparison.Ordinal))
        {
            _logger.DnsPersist01ChallengeAncestorDomainMismatch(challenge.Authorization.Identifier.Value, dnsPersistChallenge.AncestorDomain);
            return ChallengeValidationResult.Invalid(
                AcmeErrors.MalformedRequest($"The identifier '{challenge.Authorization.Identifier.Value}' is not a subdomain of the ancestorDomain '{dnsPersistChallenge.AncestorDomain}'.")
            );
        }

        var dnsIdentifierValue = dnsPersistChallenge.AncestorDomain
            ?? challenge.Authorization.Identifier.Value;

        var needsWildcardPolicy = challenge.Authorization.IsWildcard || dnsPersistChallenge.AncestorDomain is not null;


        var dnsPersistRecords = await QueryAuthorizationDomain($"{AuthorizationDomainNameLabel}.{dnsIdentifierValue}", cancellationToken);
        if (dnsPersistRecords.Count > 0)
        {
            _logger.DnsPersist01ChallengeCandidates(string.Join("; ", dnsPersistRecords));
        }

        var accountUris = GetHashedAccountUris(account, dnsIdentifierValue);

        return ValidateDnsPersistRecords(dnsPersistRecords, dnsPersistChallenge, needsWildcardPolicy, accountUris);
    }

    private async Task<ChallengeValidationResult> ValidateIPIdentifierChallenge(Challenge challenge, Account account, DnsPersistChallenge dnsPersistChallenge, CancellationToken cancellationToken)
    {
        // We cannot allow ancestor domains for IP identifiers
        if (dnsPersistChallenge.AncestorDomain is not null)
        {
            _logger.DnsPersist01ChallengeAncestorDomainNotAllowed(challenge.Authorization.Identifier.Value);
            return ChallengeValidationResult.Invalid(
                AcmeErrors.MalformedRequest($"The identifier '{challenge.Authorization.Identifier.Value}' is not a subdomain of the ancestorDomain '{dnsPersistChallenge.AncestorDomain}'.")
            );
        }

        var ipAddress = IPAddress.Parse(challenge.Authorization.Identifier.Value);
        var arpaName = ipAddress.GetArpaName();

        var dnsPersistRecords = await QueryAuthorizationDomain($"{IPAuthorizationDomainNameLabel}.{arpaName}", cancellationToken);
        var accountUris = GetHashedAccountUris(account, arpaName);

        return ValidateDnsPersistRecords(dnsPersistRecords, dnsPersistChallenge, false, accountUris);
    }


    private ChallengeValidationResult ValidateDnsPersistRecords(List<DnsPersist01Record> dnsPersistRecords, DnsPersistChallenge challenge, bool needsWildcardPolicy, string[] accountUris)
    {
        if (dnsPersistRecords.Count > 0)
        {
            _logger.DnsPersist01ChallengeCandidates(string.Join("; ", dnsPersistRecords));
        }

        foreach (var record in dnsPersistRecords)
        {
            if (ValidateDnsPersistRecord(record, challenge, needsWildcardPolicy, accountUris))
            {
                _logger.DnsPersist01ChallengeCandidateValidated(record.ToString());
                return ChallengeValidationResult.Valid();
            }
            else
            {
                continue;
            }
        }

        return ChallengeValidationResult.Invalid(
            AcmeErrors.IncorrectResponse(challenge.Authorization.Identifier, $"Could not locate a valid {AuthorizationDomainNameLabel} TXT record.")
        );
    }

    private bool ValidateDnsPersistRecord(DnsPersist01Record candidate, DnsPersistChallenge challenge, bool needsWildcardPolicy, string[] accountUris)
    {
        // The record was expired
        if (candidate.ValidUntil.HasValue && candidate.ValidUntil.Value < _timeProvider.GetUtcNow())
        {
            _logger.DnsPersist01ChallengeCandidateRemoved(candidate.ToString(), "persistUntil expiry");
            return false;
        }

        // The record was not for this server
        if (!challenge.IssuerDomainNames.Contains(candidate.Issuer, StringComparer.Ordinal))
        {
            _logger.DnsPersist01ChallengeCandidateRemoved(candidate.ToString(), "issuer mismatch");
            return false;
        }

        // If the identifier is a wildcard, the TXT record needs to have a wildcard policy
        if (needsWildcardPolicy && !candidate.HasPolicy(WildcardPolicy))
        {
            _logger.DnsPersist01ChallengeCandidateRemoved(candidate.ToString(), "wildcard policy missing");
            return false;
        }


        // The account uri did not match the requirements, e.g. a hash 
        if (!accountUris.Contains(candidate.AccountUri))
        {
            _logger.DnsPersist01ChallengeCandidateRemoved(candidate.ToString(), "accountUri mismatch");
            return false;
        }


        return true;
    }

    private string[] GetHashedAccountUris(Account account, string dnsIdentifierValue)
    {
        return [
            GetAccountUriHash(account, dnsIdentifierValue),
            GetAccountUriHash(account, "*")
        ];
    }

    private string GetAccountUriHash(Account account, string domainName)
    {
        // https://datatracker.ietf.org/doc/html/draft-ietf-acme-dns-persist-02#section-4.1
        byte[] data = [
            (byte)domainName.Length,
            .. Encoding.ASCII.GetBytes(domainName),
            .. Encoding.ASCII.GetBytes(account.Jwk.KeyHash),
            .. Encoding.ASCII.GetBytes(_linkGenerator.GetAccount(account.AccountId))
        ];

        return Base64UrlEncoder.Encode(SHA256.HashData(data));
    }


    private async Task<List<DnsPersist01Record>> QueryAuthorizationDomain(string authorizationDomainName, CancellationToken cancellationToken)
    {
        var queryResults = new List<(string DomainName, string TxtContent)>();
        
        _logger.AttemptingToLoadDnsPersist01ChallengeResponse(authorizationDomainName);
        var dnsQueryResult = await _lookupClient.QueryAsync(authorizationDomainName, QueryType.TXT, cancellationToken: cancellationToken);

        var domainQueryResults = dnsQueryResult.Answers
            .OfType<DnsClient.Protocol.TxtRecord>()
            .SelectMany(r => r.Text, (record, txt) => (record.DomainName.Value, txt));

        foreach(var (domain, txtContent) in domainQueryResults)
        {
            _logger.DnsPersist01ChallengeResponseLoaded(domain, txtContent);
        }

        if (!domainQueryResults.Any())
        {
            _logger.NoDnsPersist01ChallengeResponseFound(authorizationDomainName);
        }

        queryResults.AddRange(domainQueryResults);    
        
        var dnsPersistRecords = new List<DnsPersist01Record>();
        foreach (var record in queryResults)
        {
            if (TryParseRecord(record.DomainName, record.TxtContent, out var dnsPersistRecord))
            {
                dnsPersistRecords.Add(dnsPersistRecord);
            }
        }

        return dnsPersistRecords;
    }

    internal bool TryParseRecord(string domainName, string record, [NotNullWhen(true)] out DnsPersist01Record? result)
    {
        const string AccountParameter = "accountUri";
        const string PolicyParameter = "policy";
        const string PersistUntilParameter = "persistUntil";

        result = null;

        var parts = record.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // We need the first part to be the issuer and the second part to be the account URI at minimum
        if (parts is not [var issuer, .. var parameterStrings])
        {
            _logger.DnsPersist01ChallengeResponseParseFailedForm(record);
            return false;
        }

        var parameters = parameterStrings
            .Select(x => x.Split('=', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(x => x.Length == 2)
            .ToLookup(x => x[0], x => x[1], StringComparer.OrdinalIgnoreCase);

        if (parameters[AccountParameter].Count() != 1)
        {
            _logger.DnsPersist01ChallengeResponseParseFailedAccountUri(record);
            return false;
        }

        if (parameters[PersistUntilParameter].Count() > 1)
        {
            _logger.DnsPersist01ChallengeResponseParseFailedPersistUntil(record);
            return false;
        }

        var accountUri = parameters[AccountParameter].First();
        var persistUntilUnixEpochString = parameters[PersistUntilParameter].FirstOrDefault();
        var policies = parameters[PolicyParameter].ToArray();

        DateTimeOffset? persistUntil = null;
        if (persistUntilUnixEpochString is not null)
        {
            if (!long.TryParse(persistUntilUnixEpochString, CultureInfo.InvariantCulture, out var persistUntilUnixEpoch))
            {
                _logger.DnsPersist01ChallengeResponseParseFailedPersistUntilNotLong(record, persistUntilUnixEpochString);
                return false;
            }

            persistUntil = DateTimeOffset.FromUnixTimeSeconds(persistUntilUnixEpoch);
        }


        result = new()
        {
            DomainName = domainName.TrimEnd('.'),
            Issuer = issuer,
            AccountUri = accountUri,
            Policies = policies,
            ValidUntil = persistUntil
        };

        _logger.DnsPersist01ChallengeResponseParsed(
            record, 
            result.Issuer, 
            result.AccountUri, 
            result.ValidUntil?.ToString("O"), 
            string.Join(", ", result.Policies));

        return true;
    }
}

internal class DnsPersist01Record
{
    public required string DomainName { get; set; }
    public required string Issuer { get; set; }
    public required string AccountUri { get; set; }
    public string[] Policies { get; set; } = [];

    public DateTimeOffset? ValidUntil { get; set; }


    public bool HasPolicy(string policy)
        => Policies.Contains(policy);

    public override string ToString()
    {
        var builder = new System.Text.StringBuilder();
        builder.Append(DomainName)
            .Append("[TXT]: ")
            .Append(Issuer)
            .Append("; accountUri=")
            .Append(AccountUri);

        if (ValidUntil.HasValue)
        {
            builder.Append("; persistUntil=")
                .Append(ValidUntil.Value.ToUnixTimeSeconds());
        }

        if (Policies.Any())
        {
            builder.Append("; policy=")
                .Append(string.Join(",", Policies));
        }

        return builder.ToString();
    }
}