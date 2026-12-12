using SpaceSnoop.Core;

namespace SpaceSnoop.Tests;

[TestFixture]
public class SizeFormatterTests
{
    [TestCase(0L, "0 B")]
    [TestCase(1536L, "1.5 KB")]
    [TestCase(-1536L, "-1.5 KB")]
    [SetCulture("ru-RU")]
    [SetUICulture("ru-RU")]
    public void Машинный_размер_не_зависит_от_культуры(long bytes, string expected)
    {
        Assert.That(SizeFormatter.FormatEnglish(bytes), Is.EqualTo(expected));
    }
}
