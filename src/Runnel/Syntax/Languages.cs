namespace Runnel.Syntax;

// The languages with colours. Words are separated by spaces.
internal static class Languages
{
    private static readonly (string, string) Slashes = ("/*", "*/");
    private static readonly Quote Double = new("\"", "\"", '\\');
    private static readonly Quote Single = new("'", "'", '\\');
    private static readonly Quote Template = new("`", "`", '\\', IsMultiLine: true);

    private static readonly Language CSharp = new(Dialect.Code)
    {
        LineComments = ["//"],
        BlockComment = Slashes,
        Quotes =
        [
            new("$$\"\"\"", "\"\"\"", '\0', IsMultiLine: true), new("$\"\"\"", "\"\"\"", '\0', IsMultiLine: true), new("\"\"\"", "\"\"\"", '\0', IsMultiLine: true),
            new("$@\"", "\"", '"', IsMultiLine: true), new("@$\"", "\"", '"', IsMultiLine: true), new("@\"", "\"", '"', IsMultiLine: true), new("$\"", "\"", '\\'), Double, Single,
        ],
        Keywords = Words("abstract as async await base break case catch checked class const continue default delegate do else enum event explicit extern finally fixed for foreach get global goto if implicit in init interface internal is lock nameof namespace new not and or operator out override params partial private protected public readonly record ref required return sealed set sizeof stackalloc static struct switch this throw try typeof unchecked unsafe using virtual volatile when where while with yield"),
        Atoms = Words("true false null"),
        Types = Words("bool byte char decimal double dynamic float int long nint nuint object sbyte short string uint ulong ushort var void"),
        Definers = Words("class struct interface enum record namespace delegate"),
        ColorsNames = true,
    };

    private static readonly Language TypeScript = new(Dialect.Script)
    {
        LineComments = ["//"],
        BlockComment = Slashes,
        Quotes = [Double, Single, Template],
        Keywords = Words("abstract as asserts async await break case catch class const continue debugger declare default delete do else enum export extends finally for from function get if implements import in infer instanceof interface is keyof let module namespace new of override private protected public readonly return satisfies set static super switch this throw try type typeof var while with yield"),
        Atoms = Words("true false null undefined NaN Infinity"),
        Types = Words("any bigint boolean never number object string symbol unknown void"),
        Definers = Words("class interface enum type function const let var namespace module"),
        NameLetters = "$",
        HasRegex = true,
    };

    private static readonly Language Tsx = TypeScript with { HasTags = true };

    private static readonly Language JavaScript = Tsx with
    {
        Keywords = Words("async await break case catch class const continue debugger default delete do else export extends finally for from function get if import in instanceof let new of return set static super switch this throw try typeof var void while with yield"),
        Types = Words(string.Empty),
        Definers = Words("class function const let var"),
    };

    private static readonly Language Json = new(Dialect.Data)
    {
        LineComments = ["//"],
        BlockComment = Slashes,
        Quotes = [Double],
        Atoms = Words("true false null"),
        Separator = ':',
    };

    private static readonly Language Sql = new(Dialect.Code)
    {
        LineComments = ["--"],
        BlockComment = Slashes,
        Quotes = [new("N'", "'", '\'', IsMultiLine: true), new("'", "'", '\'', IsMultiLine: true), new("$$", "$$", '\0', IsMultiLine: true)],
        Keywords = AnyCase("add all alter and any as asc authorization begin between by cascade case check clustered column commit constraint create cross current cursor database declare default delete desc distinct drop else end escape except exec execute exists explain fetch for foreign from full function go grant group having if in index inner insert instead intersect into is join key left like limit merge nonclustered not of off offset on or order outer over partition primary print proc procedure raise references replace return returning returns revoke right rollback row rows schema select sequence set table then to top transaction trigger truncate union unique update use using values view when where while with"),
        Atoms = AnyCase("true false null"),
        Types = AnyCase("bigint binary bit blob boolean bytea char character date datetime datetime2 datetimeoffset decimal double float int integer interval json jsonb money nchar numeric nvarchar real serial smallint text time timestamp timestamptz tinyint uniqueidentifier uuid varbinary varchar xml"),
        Sigils = "@",
    };

    private static readonly Language Yaml = new(Dialect.Data)
    {
        LineComments = ["#"],
        Quotes = [Double, new("'", "'", '\'')],
        Atoms = AnyCase("true false null yes no on off ~"),
        NameLetters = "-./$",
        Sigils = "&*!",
        Separator = ':',
    };

    private static readonly Language Toml = new(Dialect.Data)
    {
        LineComments = ["#"],
        Quotes = [new("\"\"\"", "\"\"\"", '\\', IsMultiLine: true), new("'''", "'''", '\0', IsMultiLine: true), Double, new("'", "'", '\0')],
        Atoms = Words("true false inf nan"),
        NameLetters = "-.",
        Separator = '=',
    };

    private static readonly Language Terraform = new(Dialect.Data)
    {
        LineComments = ["#", "//"],
        BlockComment = Slashes,
        Quotes = [Double],
        Keywords = Words("resource data variable output locals module provider terraform for in if else endif endfor dynamic moved import check"),
        Atoms = Words("true false null"),
        Types = Words("string number bool list map set object tuple any"),
        NameLetters = "-",
        Separator = '=',
    };

    private static readonly Language PowerShell = new(Dialect.Code)
    {
        LineComments = ["#"],
        BlockComment = ("<#", "#>"),
        Quotes = [new("@\"", "\n\"@", '\0', IsMultiLine: true), new("@'", "\n'@", '\0', IsMultiLine: true), new("\"", "\"", '`', IsMultiLine: true), new("'", "'", '\'', IsMultiLine: true)],
        Keywords = AnyCase("begin break catch class continue data do dynamicparam else elseif end enum exit filter finally for foreach from function hidden if in param process return static switch throw trap try until using while -and -or -not -eq -ne -gt -ge -lt -le -like -notlike -match -notmatch -contains -notcontains -in -notin -replace -split -join -is -isnot -as -f -band -bor"),
        Definers = AnyCase("function class enum filter"),
        NameLetters = "-",
        Sigils = "$",
    };

    private static readonly Language Shell = new(Dialect.Code)
    {
        LineComments = ["#"],
        Quotes = [new("\"", "\"", '\\', IsMultiLine: true), new("'", "'", '\0', IsMultiLine: true), new("`", "`", '\\')],
        Keywords = Words("if then elif else fi for while until do done case esac in function select time return exit break continue export local readonly declare unset shift source alias set trap eval exec"),
        Types = Words("awk cat cd chmod chown cp curl cut date docker echo find git grep head kill ls make mkdir mv node npm printf pwd read rm sed sleep sort ssh sudo tail tar tee test touch tr wc wget xargs"),
        Atoms = Words("true false"),
        Definers = Words("function"),
        NameLetters = "-",
        Sigils = "$",
    };

    private static readonly Language Python = new(Dialect.Code)
    {
        LineComments = ["#"],
        Quotes =
        [
            .. new[] { "r", "f", "b", "rb", "br", "rf", "fr", string.Empty }.SelectMany(p => new[] { "\"\"\"", "'''", "\"", "'" }.Select(q => new Quote(p + q, q, '\\', IsMultiLine: q.Length > 1))),
        ],
        Keywords = Words("and as assert async await break case class continue def del elif else except finally for from global if import in is lambda match nonlocal not or pass raise return try while with yield"),
        Atoms = Words("True False None"),
        PlainNames = Words("bool bytes dict float frozenset int list object set str tuple type self cls print len range super"),
        Definers = Words("def class"),
        ColorsNames = true,
        Sigils = "@",
    };

    private static readonly Language Css = new(Dialect.Style) { BlockComment = Slashes, Quotes = [Double, Single], NameLetters = "-" };

    private static readonly Language Scss = Css with { LineComments = ["//"], Sigils = "$" };

    private static readonly Language Markup = new(Dialect.Markup);

    private static readonly Language Markdown = new(Dialect.Markdown);

    private static readonly (Language Language, string Endings)[] Known =
    [
        (CSharp, "cs csx csharp c#"),
        (TypeScript, "ts mts cts typescript"),
        (Tsx, "tsx"),
        (JavaScript, "js mjs cjs jsx javascript"),
        (Json, "json jsonc json5 webmanifest slnf"),
        (Sql, "sql"),
        (Markup, "xml csproj fsproj vbproj props targets slnx resx xaml config nuspec manifest xsd xslt svg ruleset pubxml html htm xhtml cshtml razor vue"),
        (Yaml, "yml yaml"),
        (Terraform, "tf tfvars hcl terraform"),
        (Markdown, "md markdown mdx"),
        (PowerShell, "ps1 psm1 psd1 powershell pwsh"),
        (Shell, "sh bash zsh shell bashrc zshrc profile"),
        (Python, "py pyi pyw python"),
        (Css, "css"),
        (Scss, "scss less"),
        (Toml, "toml"),
    ];

    private static readonly Dictionary<string, Language> ByEnding =
        Known.SelectMany(k => k.Endings.Split(' '), (k, ending) => (ending, k.Language)).ToDictionary(e => e.ending, e => e.Language, StringComparer.OrdinalIgnoreCase);

    // For the code between two tags of HTML.
    public static Language ForTag(string tag) => tag.Equals("style", StringComparison.OrdinalIgnoreCase) ? Css : JavaScript;

    // By the ending of the path, or by the name that stands above a block of code in Markdown.
    public static Language? Of(string path) => ByEnding.GetValueOrDefault(path[(path.LastIndexOfAny(['.', '/']) + 1)..]);

    private static HashSet<string> Words(string words) => [.. words.Split(' ', StringSplitOptions.RemoveEmptyEntries)];

    private static HashSet<string> AnyCase(string words) => new(words.Split(' '), StringComparer.OrdinalIgnoreCase);
}