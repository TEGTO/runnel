using Runnel.Window;

namespace Runnel.Tests.Window;

public sealed class KeyboardTests
{
    [TestCase("Ctrl+N", 'N', true, false, false)]
    [TestCase("Ctrl+Shift+,", 0xBC, true, true, false)]
    [TestCase("Ctrl+Alt+W", 'W', true, false, true)]
    [TestCase("Ctrl+`", 0xC0, true, false, false)]
    [TestCase("Ctrl+Backspace", 0x08, true, false, false)]
    [TestCase("F11", 0x7A, false, false, false)]
    public void Parse_ShortcutOfAMenu_GivesItsKeys(string text, int key, bool control, bool shift, bool alt) =>
        Assert.That(Keyboard.Parse(text), Is.EqualTo((key, control, shift, alt)));

    [Test]
    public void Parse_UnknownKey_ReturnsNull() => Assert.That(Keyboard.Parse("Ctrl+Nothing"), Is.Null);
}