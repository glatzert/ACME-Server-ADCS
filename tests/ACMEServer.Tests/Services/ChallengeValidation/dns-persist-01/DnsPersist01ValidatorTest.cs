using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;

using Th11s.ACMEServer.Model;
using Th11s.ACMEServer.Model.Challenges;
using Th11s.ACMEServer.Model.JWS;
using Th11s.ACMEServer.Model.Primitives;
using Th11s.ACMEServer.Services;
using Th11s.ACMEServer.Services.ChallengeValidation;
using Th11s.ACMEServer.Tests.Utils;
using Th11s.ACMEServer.Tests.Utils.Fakes;

namespace Th11s.ACMEServer.Tests.Services.ChallengeValidation.dns_persist_01;

public class DnsPersist01ValidatorTest
{
    private static readonly AccountId _accountId = new();
    private static readonly Account _account = new Account(
            _accountId,
            AccountStatus.Valid,
            new Jwk(JsonWebKeyConverter.ConvertFromRSASecurityKey(new (RSA.Create(2048))).ExportPublicJwkJson()),
            ["example@th11s.de"],
            DateTimeOffset.UtcNow,
            null,
            1L
        );


    [Theory,
        MemberData(nameof(DnsTxtRecordContentsData))]
    public async Task DnsPersist01_generally_works_with_DNS_identifiers(Identifier identifier, string txtRecordName, string[] txtRecordContents, bool shouldBeValid)
    {
        var lookupClient = new FakeLookupClient();
        lookupClient.TxtRecords.Add(txtRecordName, txtRecordContents);

        var sut = new DnsPersist01ChallengeValidator(
            lookupClient,
            new FakeLinkGenerator(),
            TimeProvider.System, 
            NullLogger<DnsPersist01ChallengeValidator>.Instance) as IChallengeValidator;

        

        var order = new Order(_accountId, [identifier]);
        var authz = new Authorization(
            order, identifier,
            DateTimeOffset.Now.AddDays(1)
        );

        var challenge = new DnsPersistChallenge(
            authz,
            ["acme.th11s.de"]
        );

        var result = await sut.ValidateChallengeAsync(challenge, _account, CancellationToken.None);
        Assert.NotNull(result);
        Assert.True(lookupClient.HasAnsweredQuestion);

        if (shouldBeValid)
            Assert.Equal(ChallengeResult.Valid, result.Result);
        else
            Assert.Equal(ChallengeResult.Invalid, result.Result);
    }

    // Data: <identifier>, <TXT record name>, <TXT record contents>, <expected validity>
    // TXT record contents mapped by record name, expected validity
    // TXT record should look like: <acme-caa-identity>;accountDigest=<account-digest>;persistUntil=<unix-epoch-seconds>;policy=<policy1>...
    public static TheoryData<Identifier, string, string[], bool> DnsTxtRecordContentsData()
        => new()
        {
            //  The default case - all values are valid and match the identifier
            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest()};persistUntil=4105421562;policy=some-policy",
                ],
                true
            },

            // using * as the domain_name for the account digest
            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest(domainName: "*")};persistUntil=4105421562;policy=some-policy",
                ],
                true
            },

            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest()};persistUntil=4105421562;policy=some-policy",
                    $"invalid.th11s.de;accountDigest={CalculateAccountDigest()};persistUntil=4105421562;policy=some-policy"
                ],
                true
            },

            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"invalid.th11s.de;accountDigest={CalculateAccountDigest()};persistUntil=4105421562;policy=some-policy"
                ],
                false
            },

            // Using a wildcard domain name for the TXT record is valid, as long as the record name matches the identifier
            {
                new Identifier("dns", "*.th11s.de"),
                "th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest(domainName: "th11s.de")};persistUntil=4105421562;policy=wildcard",
                ],
                true
            },

            // wrong DNS record name
            {
                new Identifier("dns", "example.th11s.de"),
                "invalid.th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest()};persistUntil=4105421562;policy=some-policy",
                ],
                false
            },

            // invalid authority identity
            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"invalid.th11s.de;accountDigest={CalculateAccountDigest()};persistUntil=4105421562;policy=some-policy",
                ],
                false
            },

            // invalid account digest
            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest()}/invalid;persistUntil=4105421562;policy=some-policy",
                ],
                false
            },

            // expired record
            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest()};persistUntil=0;policy=some-policy",
                ],
                false
            },

            // missing wildcard policy
            {
                new Identifier("dns", "*.th11s.de"),
                "th11s.de",
                [
                    $"acme.th11s.de;accountDigest={CalculateAccountDigest(domainName: "th11s.de")};persistUntil=4105421562;policy=some-policy",
                ],
                false
            },

            // fancy casing and whitespace
            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"  acme.th11s.de  ;  aCcOuNtDigEST = {CalculateAccountDigest()}  ;  persistUNTIL = 4105421562  ;  policy = some-policy  ",
                ],
                true
            },
            {
                new Identifier("dns", "example.th11s.de"),
                "example.th11s.de",
                [
                    $"  aCmE.TH11s.De  ;  aCcOuNtDigEST = {CalculateAccountDigest()}  ;  persistUNTIL = 4105421562  ;  policy = some-policy  ",
                ],
                false
            },
        };

    private static string CalculateAccountDigest(string? domainName = null)
    {
        domainName ??= "example.th11s.de";

        // https://datatracker.ietf.org/doc/html/draft-ietf-acme-dns-persist-02#section-4.1
        byte[] data = [
            (byte)domainName.Length,
            .. Encoding.ASCII.GetBytes(domainName),
            .. Encoding.ASCII.GetBytes(_account.Jwk.KeyHash),
            .. Encoding.ASCII.GetBytes(new FakeLinkGenerator().GetAccount(_account.AccountId))
        ];

        return $"sha-256/{Base64UrlEncoder.Encode(SHA256.HashData(data))}";
    }
}