using Runnel.Native;
using Runnel.Syntax;

namespace Runnel.Diff;

// Both versions of a file whose changes are shown. Null is what is not there, can't be read or is too large for this.
internal sealed record FileContents
{
    public CodeColors? Old { get; init; }

    public CodeColors? New { get; init; }

    public Picture? OldPicture { get; init; }

    public Picture? NewPicture { get; init; }

    // In bytes. Only for files that have no lines.
    public long? OldSize { get; init; }

    public long? NewSize { get; init; }
}