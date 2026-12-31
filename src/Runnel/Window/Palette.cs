using Microsoft.Win32;
using Runnel.Settings;
using Runnel.Syntax;

namespace Runnel.Window;

// Behind the text of a diff line, and behind its line numbers. Edge is around the numbers. Inner is behind the words that have changed. Without a colour of its own, the text has the usual one.
internal readonly record struct LineColors(uint Background, uint Gutter, uint Edge, uint Hover = 0, uint HoverEdge = 0, uint Inner = 0, uint InnerText = 0, uint Text = 0);

// The numbers of a line that will be committed.
internal readonly record struct ChosenColors(uint Gutter, uint Hover, uint Edge, uint Text);

internal readonly record struct CodePalette(uint Comment, uint String, uint Keyword, uint Atom, uint Name, uint Tag, uint Heading, uint Link);

internal readonly record struct ButtonColors(uint Background, uint Hover, uint Border, uint HoverBorder, uint Text);

// The colours of Desktop Plus, as 0xAARRGGBB like the frame's pixels.
internal sealed record Palette
{
    // The title bar is dark in both themes.
    public const uint TitleBar = 0xFF24292E;
    public const uint TitleBarLine = 0xFF000000;
    public const uint TitleBarHover = 0xFF2F363D;
    public const uint TitleBarText = 0xFFA0A0A0;
    public const uint CaptionHover = 0xFF888888;
    public const uint CloseHover = 0xFFE81123;
    public const uint CaptionDown = 0xFF666666;
    public const uint CloseDown = 0xFFBF0F1D;
    // The one of what was found that is looked at, in the colour Windows has for it.
    public const uint CurrentMatch = 0xFF0078D7;
    public const uint White = 0xFFFFFFFF;
    public const uint ToolTipText = 0xFFF6F8FA;
    public const uint Accent = 0xFF0366D6;
    public const uint AccentHover = 0xFF0372EF;
    public const uint ChosenHoverEdge = 0xFF2188FF;

    // Of the lines in the graph, one after another. Readable on both backgrounds.
    public static IReadOnlyList<uint> Lanes { get; } = [0xFFAE3EC9, 0xFF2F9E44, 0xFF1C7ED6, 0xFFE8590C, 0xFF0C8599, 0xFFC2255C, 0xFF997404, 0xFF5F6FDB];

    public bool IsDark { get; init; }

    // Behind tags and marks in the history.
    public uint CommitBadge { get; init; }

    // The same in a selected row, while the keyboard is elsewhere.
    public uint SelectedBadge { get; init; }

    public uint Background { get; init; }

    public uint Text { get; init; }

    public uint SecondaryText { get; init; }

    // Of marks that only stand out with the mouse over them.
    public uint QuietIcon { get; init; }

    public uint Line { get; init; }

    // Headers above lists, and the button that is not the main one.
    public uint Header { get; init; }

    public uint Hover { get; init; }

    public uint Selected { get; init; }

    public uint Thumb { get; init; }

    public uint ThumbHover { get; init; }

    // Of black, over what lies behind a menu or a list.
    public float Shade { get; init; }

    public uint ToolTip { get; init; }

    // Around dialogs and what else lies over the window, and around tooltips.
    public (uint Color, float Share) Shadow { get; init; }

    public (uint Color, float Share) ToolTipShadow { get; init; }

    public uint Link { get; init; }

    public uint LinkHover { get; init; }

    public uint LineNumber { get; init; }

    public uint Field { get; init; }

    public uint FieldBorder { get; init; }

    public (uint Fill, uint Mark, uint Empty) Tick { get; init; }

    public (uint Fill, uint Border, uint Mark) DisabledTick { get; init; }

    public uint Toolbar { get; init; }

    public uint ToolbarLine { get; init; }

    public uint ToolbarText { get; init; }

    public uint ToolbarSecondaryText { get; init; }

    public uint Menu { get; init; }

    public uint MenuLine { get; init; }

    // Those of Chromium, not of the style sheet of Desktop Plus.
    public (uint Background, uint Selected, uint Line, uint Text, uint QuietText) ContextMenu { get; init; }

    public uint CountBadge { get; init; }

    // Behind the name of a branch in the list of repositories.
    public uint BranchPill { get; init; }

    public uint PathBackground { get; init; }

    public uint Error { get; init; }

    public uint New { get; init; }

    public uint Modified { get; init; }

    public uint Removed { get; init; }

    public uint Renamed { get; init; }

    // Branches that were never pushed.
    public uint OnlyHere { get; init; }

    // Behind the numbers in the toolbar.
    public uint ToolbarBadge { get; init; }

    public uint Conflicted { get; init; }

    public LineColors Unchanged { get; init; }

    public ChosenColors Chosen { get; init; }

    // The bar beside a block of which nothing is chosen.
    public uint EmptyHandle { get; init; }

    // Behind the choice between list and folders, and behind the one that is chosen.
    public (uint Track, uint Chosen, uint Edge) Switch { get; init; }

    public (uint Background, uint Line, uint Icon) Notice { get; init; }

    // Behind what to do next.
    public (uint Background, uint Line) Tip { get; init; }

    public LineColors Added { get; init; }

    public LineColors Deleted { get; init; }

    public LineColors Block { get; init; }

    public uint BlockText { get; init; }

    // Of remarks in the code.
    public uint DiffQuiet { get; init; }

    public uint SwitchHover { get; init; }

    // Beside a line that the other version doesn't have.
    public (uint Background, uint Gutter) EmptySide { get; init; }

    public uint SelectedText { get; init; }

    // Behind what was searched for.
    public uint Match { get; init; }

    public CodePalette Code { get; init; }

    public ButtonColors Primary { get; } = new(Accent, AccentHover, Accent, Accent, White);

    public ButtonColors Secondary { get; init; }

    public ButtonColors Destructive { get; init; }

    public static Palette Dark { get; } = new()
    {
        IsDark = true,
        CommitBadge = 0xFF586069,
        SelectedBadge = 0xFF6A737D,
        Background = 0xFF24292E,
        Text = 0xFFF6F8FA,
        SecondaryText = 0xFF959DA5,
        QuietIcon = 0xFF535A61,
        Line = 0xFF141414,
        Header = 0xFF2B3137,
        Hover = 0xFF2F363D,
        Selected = 0xFF444D56,
        Thumb = 0xFF505458,
        ThumbHover = 0xFF919496,
        Shade = 0.5f,
        ToolTip = 0xFF2F363D,
        Shadow = (0xFF000000, 0.5f),
        ToolTipShadow = (0xFF1B1F23, 1),
        Link = 0xFF2E8FFF,
        LinkHover = 0xFF3D97FF,
        LineNumber = 0xFF959DA5,
        Field = 0xFF1D2125,
        FieldBorder = 0xFF717B85,
        Tick = (0xFFC8E1FF, 0xFF3B3B3B, 0xFF3B3B3B),
        DisabledTick = (0xFFA3A4A5, 0xFF8C8E90, 0xFFDADADB),
        Toolbar = 0xFF1D2125,
        ToolbarLine = 0xFF141414,
        ToolbarText = 0xFFF6F8FA,
        ToolbarSecondaryText = 0xFF959DA5,
        Menu = 0xFF2F363D,
        MenuLine = 0xFF586069,
        ContextMenu = (0xFF1F1F1F, 0xFF363635, 0xFF5E5E5E, 0xFFE3E3E3, 0xFF9AA0A6),
        CountBadge = 0xFF444D56,
        BranchPill = 0xFF2F363D,
        PathBackground = 0xFF444D56,
        Error = 0xFFF97583,
        New = 0xFF28A745,
        Modified = 0xFFDBAB09,
        Removed = 0xFFD73A49,
        Renamed = 0xFF0366D6,
        Conflicted = 0xFFF66A0A,
        OnlyHere = 0xFFF9C513,
        ToolbarBadge = 0xFF444D56,
        Unchanged = new(0xFF24292E, 0xFF1D2125, 0xFF2F363D),
        Added = new(0xFF113A1B, 0xFF0B2611, 0xFF123E1C, 0xFF144620, 0xFF176F2C, 0xFF22863A, 0xFFF6F8FA),
        Deleted = new(0xFF450C0F, 0xFF2F090A, 0xFF5B1014, 0xFF9E1C23, 0xFFB31D28, 0xFFB31D28, 0xFFFFDCE0, 0xFFFFDCE0),
        Block = new(0xFF1D2125, 0xFF171A1D, 0xFF2B3137),
        Chosen = new(0xFF044289, 0xFF0366D6, 0xFF005CC5, 0xFFF6F8FA),
        EmptyHandle = 0xFF444D56,
        Switch = (0xFF1D2125, 0xFF2F363D, 0xFF586069),
        Notice = (0xFF443D22, 0xFF5C4F1C, 0xFFDBAB09),
        Tip = (0xFF05264C, 0xFF044289),
        BlockText = 0xFF959DA5,
        DiffQuiet = 0xFFB4C5D6,
        SwitchHover = 0xFF282E34,
        EmptySide = (0xFF22262B, 0xFF1D2125),
        SelectedText = 0xFF1F5FA8,
        Match = 0xFF7C7E1C,
        Code = new(0xFF959DA5, 0xFFFFAB70, 0xFFF97583, 0xFF79B8FF, 0xFFB392F0, 0xFF34D058, 0xFFF97583, 0xFF79B8FF),
        Secondary = new(0xFF2F363D, 0xFF2F363D, 0xFF717B85, 0xFFD1D5DA, 0xFFF6F8FA),
        Destructive = new(0xFF43262B, 0xFFB31D28, 0xFF86181D, 0xFF86181D, 0xFFF6F8FA),
    };

    public static Palette Light { get; } = new()
    {
        CommitBadge = 0xFFE1E4E8,
        SelectedBadge = 0xFFD1D5DA,
        Background = White,
        Text = 0xFF24292E,
        SecondaryText = 0xFF6A737D,
        QuietIcon = 0xFFBBC0C5,
        Line = 0xFFE1E4E8,
        Header = 0xFFF6F8FA,
        Hover = 0xFFF6F8FA,
        Selected = 0xFFEBEEF1,
        Thumb = 0xFFCCCCCC,
        ThumbHover = 0xFF808080,
        Shade = 0.4f,
        ToolTip = 0xFF24292E,
        Shadow = (0xFF47535F, 0.19f),
        ToolTipShadow = (0xFF24292E, 0.65f),
        Link = 0xFF0372EF,
        LinkHover = 0xFF005CC5,
        LineNumber = 0xFF444D56,
        Field = White,
        FieldBorder = 0xFF879099,
        Tick = (0xFF2188FF, White, White),
        DisabledTick = (0xFFD0D0D1, 0xFFCECFCF, 0xFFECECED),
        Toolbar = 0xFF24292E,
        ToolbarLine = 0xFF000000,
        ToolbarText = White,
        ToolbarSecondaryText = 0xFFD1D5DA,
        Menu = White,
        MenuLine = 0xFFE1E4E8,
        ContextMenu = (White, 0xFFF2F2F2, 0xFFD3E3FD, 0xFF1F1F1F, 0xFF5F6368),
        CountBadge = 0xFFE1E4E8,
        BranchPill = 0xFFF6F8FA,
        PathBackground = 0xFFF1F8FF,
        Error = 0xFF9E1C23,
        New = 0xFF22863A,
        Modified = 0xFFB08800,
        Removed = 0xFFCB2431,
        Renamed = 0xFF0366D6,
        Conflicted = 0xFFC24E00,
        OnlyHere = 0xFF735C0F,
        ToolbarBadge = 0xFF586069,
        Unchanged = new(White, White, 0xFFE1E4E8),
        Added = new(0xFFE6FFED, 0xFFCDFFD8, 0xFF85E89D, 0xFF85E89D, 0xFF34D058, 0xFFACF2BD, 0xFF24292E),
        Deleted = new(0xFFFFEEF0, 0xFFFFDCE0, 0xFFFDAEB7, 0xFFFDAEB7, 0xFFF97583, 0xFFFDB8C0, 0xFF24292E),
        Block = new(0xFFF1F8FF, 0xFFDBEDFF, 0xFFDBEDFF),
        Chosen = new(0xFF2188FF, 0xFF79B8FF, 0xFF005CC5, White),
        EmptyHandle = 0xFFD1D5DA,
        Switch = (0xFFEBEEF1, White, 0xFFD1D5DA),
        Notice = (0xFFFFFBDD, 0xFFF1DD9D, 0xFFAA8507),
        Tip = (0xFFF1F8FF, 0xFFC8E1FF),
        BlockText = 0xFF586069,
        DiffQuiet = 0xFF444D56,
        SwitchHover = 0xFFE1E4E8,
        EmptySide = (0xFFFAFBFC, 0xFFFAFBFC),
        SelectedText = 0xFF9CC9FF,
        Match = 0xFFFFFF99,
        Code = new(0xFF6A737D, 0xFF032F62, 0xFFD73A49, 0xFF005CC5, 0xFF6F42C1, 0xFF22863A, 0xFF0000FF, 0xFF032F62),
        Secondary = new(0xFFF6F8FA, White, 0xFF879099, 0xFF879099, 0xFF24292E),
        Destructive = new(0xFFFFDCE0, 0xFFFDAEB7, 0xFFFDAEB7, 0xFFF97583, 0xFF9E1C23),
    };

    // Null for what looks like the rest of the text.
    public uint? ColorOf(TokenKind kind) => kind switch
    {
        TokenKind.Comment => Code.Comment,
        TokenKind.String => Code.String,
        TokenKind.Keyword or TokenKind.Type => Code.Keyword,
        TokenKind.Atom or TokenKind.Property => Code.Atom,
        TokenKind.Variable or TokenKind.Attribute => Code.Name,
        TokenKind.Tag => Code.Tag,
        TokenKind.Heading => Code.Heading,
        TokenKind.Link => Code.Link,
        TokenKind.Number or TokenKind.Definition or _ => null,
    };

    public static Palette For(Theme theme) => theme switch
    {
        Theme.Dark => Dark,
        Theme.Light => Light,
        Theme.Windows or _ => WindowsUsesDarkApps() ? Dark : Light,
    };

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }
}