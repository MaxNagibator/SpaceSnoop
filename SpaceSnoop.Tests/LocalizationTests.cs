using SpaceSnoop.Core.Localization;
using System.Globalization;

namespace SpaceSnoop.Tests;

[TestFixture]
public class LocalizationTests
{
    private string _originalCode = null!;

    [SetUp]
    public void SetUp()
    {
        _originalCode = CoreLoc.CurrentCode;
    }

    [TearDown]
    public void TearDown()
    {
        CoreLoc.SetLanguageCode(_originalCode);
    }

    [TestCase(AppLanguage.English, "ru-RU", LanguageResolver.EnglishCode)]
    [TestCase(AppLanguage.Russian, "en-US", LanguageResolver.RussianCode)]
    [TestCase(AppLanguage.System, "ru-RU", LanguageResolver.RussianCode)]
    [TestCase(AppLanguage.System, "ru", LanguageResolver.RussianCode)]
    [TestCase(AppLanguage.System, "en-US", LanguageResolver.EnglishCode)]
    [TestCase(AppLanguage.System, "de-DE", LanguageResolver.EnglishCode)]
    [TestCase(AppLanguage.System, "uk-UA", LanguageResolver.EnglishCode)]
    public void LanguageResolver_resolves_expected_code(AppLanguage setting, string osCultureName, string expected)
    {
        var osCulture = CultureInfo.GetCultureInfo(osCultureName);

        Assert.That(LanguageResolver.ResolveCode(setting, osCulture), Is.EqualTo(expected));
    }

    [Test]
    public void CoreStrings_have_matching_keys_for_english_and_russian()
    {
        var englishKeys = CoreLoc.KeysFor(LanguageResolver.EnglishCode);
        var russianKeys = CoreLoc.KeysFor(LanguageResolver.RussianCode);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(englishKeys, Is.Not.Empty);
            Assert.That(russianKeys, Is.EquivalentTo(englishKeys));
        }
    }

    [Test]
    public void CoreLoc_switches_language_and_falls_back_to_key_when_missing()
    {
        var changed = 0;
        EventHandler handler = (_, _) => changed++;
        CoreLoc.LanguageChanged += handler;

        try
        {
            CoreLoc.SetLanguage(AppLanguage.Russian);
            Assert.That(CoreLoc.Get("Size.GB"), Is.EqualTo("ГБ"));

            CoreLoc.SetLanguage(AppLanguage.English);
            Assert.That(CoreLoc.Get("Size.GB"), Is.EqualTo("GB"));
            Assert.That(CoreLoc.Get("Missing.Key.For.Test"), Is.EqualTo("Missing.Key.For.Test"));
            Assert.That(changed, Is.GreaterThanOrEqualTo(1));
        }
        finally
        {
            CoreLoc.LanguageChanged -= handler;
        }
    }

    [TestCase(0, LanguageResolver.EnglishCode, "files")]
    [TestCase(1, LanguageResolver.EnglishCode, "file")]
    [TestCase(2, LanguageResolver.EnglishCode, "files")]
    [TestCase(21, LanguageResolver.EnglishCode, "files")]
    [TestCase(1, LanguageResolver.RussianCode, "файл")]
    [TestCase(2, LanguageResolver.RussianCode, "файла")]
    [TestCase(5, LanguageResolver.RussianCode, "файлов")]
    [TestCase(11, LanguageResolver.RussianCode, "файлов")]
    [TestCase(21, LanguageResolver.RussianCode, "файл")]
    public void SelectPluralForm_handles_english_and_russian_rules(long count, string languageCode, string expected)
    {
        string[] forms = languageCode == LanguageResolver.RussianCode
            ? ["файл", "файла", "файлов"]
            : ["file", "files"];

        Assert.That(CoreLoc.SelectPluralForm(count, languageCode, forms), Is.EqualTo(expected));
    }
}
