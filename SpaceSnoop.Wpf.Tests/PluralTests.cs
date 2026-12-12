using SpaceSnoop.Wpf.Bootstrap;
using SpaceSnoop.Wpf.Localization;

namespace SpaceSnoop.Wpf.Tests;

[TestFixture]
public class PluralTests
{
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(11)]
    [TestCase(14)]
    [TestCase(21)]
    [TestCase(102)]
    [TestCase(111)]
    public void Заметка_скана_берёт_форму_по_числу_непрочитанных_каталогов(int count)
    {
        Assert.That(ScanUnreadNote.Describe(count), Is.EqualTo(Strings.Format_ScanNote_Unread_Dir(count)));
    }

    [Test]
    public void Без_непрочитанных_каталогов_заметка_скана_скрыта()
    {
        Assert.That(ScanUnreadNote.Describe(0), Is.Null);
    }
}
