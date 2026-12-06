using SpaceSnoop.Core.Localization;
using SpaceSnoop.Wpf.Localization;

namespace SpaceSnoop.Wpf.Tests;

[SetUpFixture]
public class TestCultureFixture
{
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        LocalizationSource.Instance.Apply(AppLanguage.Russian);
    }
}
