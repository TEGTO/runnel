using Runnel.People;

namespace Runnel.Tests.People;

public sealed class PersonTests
{
    [TestCase("Ada Lovelace", "AL")]
    [TestCase("ada m. lovelace", "AL")]
    [TestCase("john.doe", "JD")]
    [TestCase("Ülo", "Ü")]
    [TestCase("dependabot[bot]", "D")]
    [TestCase("Ada Lovelace (Company)", "AL")]
    [TestCase("  ", "?")]
    [TestCase("\U0001F600 \U0001D538x", "\U0001D538")]
    public void Initials_KindsOfNames_AreOfTheFirstAndLastWord(string name, string expected) =>
        Assert.That(new Person(name, "a@example.com").Initials, Is.EqualTo(expected));

    [TestCase("Ada <ada@example.com>", "Ada <ada@example.com>")]
    [TestCase("  Ada L  < ada@example.com > ", "Ada L <ada@example.com>")]
    [TestCase("Ada", null)]
    [TestCase("<ada@example.com>", null)]
    [TestCase("Ada <>", null)]
    [TestCase("", null)]
    public void Parse_Text_TakesNameAndAddress(string text, string? expected) => Assert.That(Person.Parse(text)?.ToString(), Is.EqualTo(expected));

    [TestCase("Ada", 7)]
    [TestCase("Grace", 4)]
    public void ColorOf_Name_IsAlwaysTheSame(string name, int expected) => Assert.That(new Person(name, name).ColorOf(8), Is.EqualTo(expected));
}