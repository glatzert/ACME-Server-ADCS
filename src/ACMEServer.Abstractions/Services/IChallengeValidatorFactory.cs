using Th11s.ACMEServer.Model.Challenges;

namespace Th11s.ACMEServer.Services;

public interface IChallengeValidatorFactory
{
    IChallengeValidator GetValidator(Challenge challenge);
}
