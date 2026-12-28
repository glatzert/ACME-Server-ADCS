using System.Text.Json.Serialization;

namespace Th11s.ACMEServer.HttpModel.Payloads;

/// <summary>
/// This class marks challenge http-post payloads, which might be used by some challenge types.
/// </summary>
public abstract class ChallengePayload { }

public class DnsPersist01ChallengePayload : ChallengePayload
{
    [JsonPropertyName("ancestorDomain")]
    public string? AncestorDomain { get; init; }
}

public class DeviceAttest01ChallengePayload : ChallengePayload
{
    public required string? Payload { get; init; }
}