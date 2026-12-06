using SpaceSnoop.Core.Localization;

namespace SpaceSnoop.Tests;

[SetUpFixture]
public class TestCultureFixture
{
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        CoreLoc.SetLanguage(AppLanguage.Russian);
    }
}
