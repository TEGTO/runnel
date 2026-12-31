using Runnel.Git;
using Runnel.People;

namespace Runnel.Window;

// The pictures of authors, and who else has made the next commit.
internal sealed partial class MainWindow
{
    private readonly Pictures? _pictures;
    // Of the open repository, as far as they were read.
    private IReadOnlyList<Person> _people = [];

    private void ForgetPeople()
    {
        _people = [];
        _pictures?.Forget();
    }

    // Once the host is known, or the setting is another one.
    private void UsePictures()
    {
        if (_branches != null)
        {
            _pictures?.Use(Pages?.Address.Host, _settings.Pictures);
        }
    }

    // First it has to be known where the name comes from.
    private void ShowAuthor(System.Drawing.Rectangle picture)
    {
        if (_path is not { } path || _services.Git is not { } git || _changes.Panel?.Author is not { } author)
        {
            return;
        }

        var isLocal = false;
        Do(async () => isLocal = await ReadIdentityAsync(git, path) != (string.Empty, string.Empty), _ =>
        {
            if (path == _path && _popup == null && !_isHistory)
            {
                OpenPopup(() => new AuthorPopup(_host, author, picture, new AuthorActions(isLocal, isLocal ? OfRepository : () => ShowOptions(GitPage), OfRepository)));
            }
        });

        void OfRepository() => ShowRepositoryOptions(_services.Book.Find(ListedPath!) ?? new Repositories.Repository(ListedPath!), isForGit: true);
    }

    public void AskForCoAuthor()
    {
        if (_path is not { } path || _services.Git is not { } git)
        {
            return;
        }

        var panel = _changes.Panel!;
        panel.ShowCoAuthors();
        CoAuthorPopup popup = null!;
        OpenPopup(() => popup = new CoAuthorPopup(_host, Others(), () => panel.CoAuthorPlace, person => panel.AddCoAuthors([person]), Pages?.Address.Host));
        IReadOnlyList<Person> found = [];
        // Without a commit there are none, which is no error here.
        Do(async () => found = await new HistoryReader(git, path).ReadPeopleAsync(), _ =>
        {
            if (path == _path)
            {
                _people = found;
                if (_popup == popup)
                {
                    popup.Show(Others());
                }
            }
        });

        IReadOnlyList<Person> Others() => [.. _people.ExceptBy(panel.CoAuthors.Append(panel.Author).Select(p => p?.Address), p => p.Address, StringComparer.OrdinalIgnoreCase)];
    }
}