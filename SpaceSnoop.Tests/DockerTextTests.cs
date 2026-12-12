using SpaceSnoop.Core.Docker;
using SpaceSnoop.Core.Localization;

namespace SpaceSnoop.Tests;

[TestFixture]
public class DockerTextTests
{
    private static IEnumerable<TestCaseData> AgeCases()
    {
        yield return new("7 weeks ago", Ago(Strings.Format_Docker_Unit_Week(7)));
        yield return new("18 hours ago", Ago(Strings.Format_Docker_Unit_Hour(18)));
        yield return new("1 day ago", Ago(Strings.Format_Docker_Unit_Day(1)));
        yield return new("2 days ago", Ago(Strings.Format_Docker_Unit_Day(2)));
        yield return new("11 days ago", Ago(Strings.Format_Docker_Unit_Day(11)));
        yield return new("21 hours ago", Ago(Strings.Format_Docker_Unit_Hour(21)));
        yield return new("3 months ago", Ago(Strings.Format_Docker_Unit_Month(3)));
        yield return new("2 years ago", Ago(Strings.Format_Docker_Unit_Year(2)));
        yield return new("About a minute ago", Ago(Strings.Docker_Duration_AboutMinute));
        yield return new("About an hour ago", Ago(Strings.Docker_Duration_AboutHour));
        yield return new("Less than a second ago", Ago(Strings.Docker_Duration_LessThanSecond));
    }

    [TestCaseSource(nameof(AgeCases))]
    public void Age_TranslatesDockerDuration(string since, string expected)
    {
        Assert.That(DockerText.Age(since), Is.EqualTo(expected));
    }

    [TestCase("", "")]
    [TestCase("сегодня", "сегодня")]
    [TestCase("42 parsecs ago", "42 parsecs ago")]
    public void Age_UnknownFormat_StaysAsIs(string since, string expected)
    {
        Assert.That(DockerText.Age(since), Is.EqualTo(expected));
    }

    private static IEnumerable<TestCaseData> CategoryCases()
    {
        yield return new("Images", Strings.Docker_Category_Images);
        yield return new("Containers", Strings.Docker_Category_Containers);
        yield return new("Local Volumes", Strings.Docker_Category_Volumes);
        yield return new("Build Cache", Strings.Docker_Category_BuildCache);
        yield return new("Something Else", "Something Else");
    }

    [TestCaseSource(nameof(CategoryCases))]
    public void Category_TranslatesKnownBuckets(string type, string expected)
    {
        Assert.That(DockerText.Category(type), Is.EqualTo(expected));
    }

    [TestCase("ce337cbe340c74c43d96e5191279aceae151c1f56c81570b52ded6bed85dfdd3", "ce337cbe340c")]
    [TestCase("data-vol", "data-vol")]
    [TestCase("0d4ccd469bdd", "0d4ccd469bdd")]
    public void ShortName_TrimsAnonymousVolumeOnly(string name, string expected)
    {
        Assert.That(DockerText.ShortName(name), Is.EqualTo(expected));
    }

    private static IEnumerable<TestCaseData> StatusCases()
    {
        yield return new("Up 2 hours", Running(Strings.Format_Docker_Unit_Hour(2)));
        yield return new("Up About an hour", Running(Strings.Docker_Duration_AboutHour));
        yield return new("Up 5 minutes (healthy)", $"{Running(Strings.Format_Docker_Unit_Minute(5))}, {Strings.Docker_Health_Healthy}");
        yield return new("Up 3 days (unhealthy)", $"{Running(Strings.Format_Docker_Unit_Day(3))}, {Strings.Docker_Health_Unhealthy}");
        yield return new("Up 4 hours (Paused)", $"{Running(Strings.Format_Docker_Unit_Hour(4))}, {Strings.Docker_Health_Paused}");
        yield return new("Exited (0) 3 days ago", $"{Strings.Docker_Status_Stopped} (0), {Ago(Strings.Format_Docker_Unit_Day(3))}");
        yield return new("Exited (137) 2 days ago", $"{Strings.Docker_Status_Stopped} (137), {Ago(Strings.Format_Docker_Unit_Day(2))}");
        yield return new("Restarting (1) 5 seconds ago", $"{Strings.Docker_Status_Restarting} (1), {Ago(Strings.Format_Docker_Unit_Second(5))}");
        yield return new("Created", Strings.Docker_Status_Created);
        yield return new("Paused", Strings.Docker_Status_Paused);
        yield return new("Removal In Progress", Strings.Docker_Status_RemovalInProgress);
        yield return new("", "");
        yield return new("Weird status", "Weird status");
    }

    private static string Ago(string duration) => Strings.Format_Docker_Status_Ago(duration);

    private static string Running(string duration) => Strings.Format_Docker_Status_RunningFor(duration);

    [TestCaseSource(nameof(StatusCases))]
    public void Status_TranslatesContainerState(string status, string expected)
    {
        Assert.That(DockerText.Status(status), Is.EqualTo(expected));
    }
}
