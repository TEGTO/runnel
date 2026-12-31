using Runnel.Syntax;

namespace Runnel.Tests.Syntax;

public sealed class ScannerTests
{
    private static readonly string[] Endings = ["cs", "ts", "tsx", "js", "json", "sql", "xml", "html", "yml", "tf", "md", "ps1", "sh", "py", "css", "scss", "toml"];

    [TestCase("cs", "public class Foo // x", "Keyword:public Keyword:class Definition:Foo Comment:// x")]
    [TestCase("cs", "var s = @\"a\"\"b\" + $\"{x}\\\"\" + 'c';", "Type:var Variable:s String:@\"a\"\"b\" String:$\"{x}\\\"\" String:'c'")]
    [TestCase("cs", "x.default = null; return 0x1F;", "Variable:x Variable:default Atom:null Keyword:return Number:0x1F")]
    [TestCase("ts", "const a = b / c / d; x = /[/]\\/x/g;", "Keyword:const Definition:a String:/[/]\\/x/g")]
    [TestCase("ts", "let s = `a ${b} c`;", "Keyword:let Definition:s String:`a ${b} c`")]
    [TestCase("ts", "if (a < b) return a > c;", "Keyword:if Keyword:return")]
    [TestCase("tsx", "return <Foo.Bar on={x => 'a'} b=\"c\">don't {y ? 1 : 2}</Foo.Bar>; let z", "Keyword:return Tag:<Foo.Bar Attribute:on String:'a' Attribute:b String:\"c\" Tag:> Number:1 Number:2 Tag:</Foo.Bar Tag:> Keyword:let Definition:z")]
    [TestCase("tsx", "x = <><a/></>; var", "Tag:< Tag:> Tag:<a Tag:/> Tag:</ Tag:> Keyword:var")]
    [TestCase("json", "{ \"a\": \"b\", \"c\" : -1.5, \"d\": true }", "Property:\"a\" String:\"b\" Property:\"c\" Number:-1.5 Property:\"d\" Atom:true")]
    [TestCase("sql", "select N'it''s' FROM t -- x", "Keyword:select String:N'it''s' Keyword:FROM Comment:-- x")]
    [TestCase("csproj", "<!-- a --><A b=\"1\" c='2'/>&amp;", "Comment:<!-- a --> Tag:<A Attribute:b String:\"1\" Attribute:c String:'2' Tag:/> Atom:&amp;")]
    [TestCase("html", "<script>let a</script><style>b { c: d }</style>", "Tag:<script Tag:> Keyword:let Definition:a Tag:</script Tag:> Tag:<style Tag:> Tag:b Property:c Atom:d Tag:</style Tag:>")]
    [TestCase("yml", "- name: it's # x\n  on: true\n  u: http://a#b", "Property:name Comment:# x Property:on Atom:true Property:u")]
    [TestCase("tf", "resource \"a\" \"b\" {\n  c = var.d == 1\n}", "Keyword:resource String:\"a\" String:\"b\" Property:c Number:1")]
    [TestCase("ps1", "<# a #> if ($Env:X -eq \"b`\"\") { Get-Item }", "Comment:<# a #> Keyword:if Variable:$Env Keyword:-eq String:\"b`\"\"")]
    [TestCase("sh", "if [ $# -gt 0 ]; then echo \"${A}\" # x", "Keyword:if Variable:$ Number:0 Keyword:then Type:echo String:\"${A}\" Comment:# x")]
    [TestCase("py", "@app\ndef f(a): self.b; return f'x' + \"\"\"b\nc\"\"\"", "Variable:@app Keyword:def Definition:f Variable:a Keyword:return String:f'x' String:\"\"\"b String:c\"\"\"")]
    [TestCase("css", "a:hover, .b { color: #fff; width: 10px }", "Tag:a Tag:hover Attribute:.b Property:color Atom:#fff Property:width Number:10px")]
    [TestCase("scss", "$x: 1; @media { &:hover { a: $x } } // y", "Variable:$x Number:1 Keyword:@media Tag:hover Property:a Variable:$x Comment:// y")]
    [TestCase("toml", "[a.b] # x\nc-d = 'e'", "Heading:[a.b] Comment:# x Property:c-d String:'e'")]
    [TestCase("md", "# T\n- a `b` [c](d) **e**\n```cs\nnull\n```\n> q", "Heading:# T Variable:- String:`b` Link:[c] String:(d) Keyword:**e** Atom:```cs Atom:null Atom:``` Comment:> q")]
    [TestCase("txt", "class", "")]
    public void Read_CodeOfALanguage_FindsWhatGetsAColour(string ending, string code, string expected)
    {
        var colors = Scanner.Read(code, Languages.Of($"src/file.{ending}"));

        var found = Enumerable.Range(1, colors.Count).SelectMany(line => colors.Tokens(line).ToArray().Select(t => $"{t.Kind}:{colors.Line(line).Slice(t.Start, t.Length)}"));
        Assert.That(string.Join(' ', found), Is.EqualTo(expected));
    }

    [Test]
    public void Read_CommentOverSeveralLines_IsInEachOfThem()
    {
        var colors = Scanner.Read("a\r\n/* b\r\n\r\nc */ d", Languages.Of("a.cs"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Enumerable.Range(1, colors.Count).Select(l => colors.Tokens(l).Length), Is.EqualTo([1, 1, 0, 2]));
            Assert.That(colors.Line(2).ToString(), Is.EqualTo("/* b"));
        }
    }

    // What is cut in half, wrongly closed or no code at all must not matter.
    [TestCaseSource(nameof(Endings))]
    public void Read_AnyText_GivesTokensInOrder(string ending)
    {
        string[] parts = ["<", ">", "</", "/>", "<a", "{", "}", "\"", "'", "`", "\\", "/", "/*", "*/", "//", "#", "$", "@", "@\"", "\"\"\"", "${", "\n", "\r\n", " ", "a", "if", "0", "é", ":", "=", ";", "```", "**", "[", "](", ")", "<!--", "-->", "<script>", "-", ".", "&", "\ud83d", "_"];
        var random = new Random(7);
        for (var i = 0; i < 400; i++)
        {
            var code = string.Concat(Enumerable.Range(0, random.Next(60)).Select(_ => parts[random.Next(parts.Length)]));

            var colors = Scanner.Read(code, Languages.Of(ending));

            for (var line = 1; line <= colors.Count; line++)
            {
                var end = 0;
                foreach (var token in colors.Tokens(line))
                {
                    Assert.That(token.Start >= end && token.Length > 0, Is.True, code);
                    end = token.Start + token.Length;
                }
            }

            Assert.That(string.Concat(Enumerable.Range(1, colors.Count).Select(l => colors.Line(l).ToString())), Is.EqualTo(code.Replace("\r\n", string.Empty).Replace("\n", string.Empty)), code);
        }
    }

    [Test, CancelAfter(2000)]
    public void Read_DeepOrLongCode_EndsSoon([Values("<a b={", "[", "a:", "/")] string part, [ValueSource(nameof(Endings))] string ending) =>
        Assert.That(Scanner.Read(string.Concat(Enumerable.Repeat(part, 100_000)), Languages.Of(ending)).Count, Is.EqualTo(1));
}