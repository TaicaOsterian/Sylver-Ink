using System.Threading;
using System.Windows.Data;

namespace SylverInk.XAML.ViewModels;

internal sealed class SearchViewModel : ViewModelBase, IDisposable
{
    private CancellationTokenSource? _cts;
    private static string _queryString = string.Empty;

    public string QueryString
    {
        get => _queryString;
        set
        {
            _queryString = value;
            OnPropertyChanged();
        }
    }

    public ICommand CloseCommand { get; }
    public ICommand QueryCommand { get; }

    internal event EventHandler? RequestClose;

    internal SearchViewModel()
    {
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke(this, EventArgs.Empty));
        QueryCommand = new RelayCommand(Query);
    }

    internal void CancelSearch()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose()
    {
        CancelSearch();
        GC.SuppressFinalize(this);
    }

    private async Task PerformSearch(CancellationToken token)
    {
        if (CommonUtils.Settings.QueryAllDatabases)
        {
            foreach (Database db in Databases)
            {
                token.ThrowIfCancellationRequested();
                await SearchDatabase(db, token);
            }
        }
        else
        {
            await SearchCurrentDatabase(token);
        }
    }

    private async void Query(object? param)
    {
        var token = StartNewSearch();

        CommonUtils.Settings.SearchResults.Clear();

        try
        {
            await PerformSearch(token);
        }
        catch (Exception e)
        {
            App.LogException(e);
            return;
        }
    }

    internal async Task SearchCurrentDatabase(CancellationToken token) => await SearchDatabase(CurrentDatabase, token);

    private async Task SearchDatabase(Database db, CancellationToken token)
    {
        db.UpdateWordPercentages();

        ListCollectionView view = (ListCollectionView)CollectionViewSource.GetDefaultView(CommonUtils.Settings.SearchResults);
        view.CustomSort ??= Comparer<NoteRecord>.Create(new((r1, r2) =>
        {
            var match = r1.MatchTags(QueryString).CompareTo(r2.MatchTags(QueryString));

            if (match == 0)
                match = NoteController.Sortings[RecentEntriesSortMode].Invoke(r1, r2);

            return match;
        }));

        for (int i = db.RecordCount - 1; i > -1; i--)
        {
            if (db.GetRecord(i) is not NoteRecord rec)
                continue;

            if (token.IsCancellationRequested)
                return;

            if (!await SearchRecord(rec))
                continue;

            Concurrent(() =>
            {
                rec.MatchTags(QueryString);

                if (!token.IsCancellationRequested)
                    CommonUtils.Settings.SearchResults.Add(rec);
            });
        }
    }

    private Task<bool> SearchRecord(NoteRecord record) => Task.Run(() =>
    {
        if (string.IsNullOrEmpty(QueryString))
            return true;

        return record.ToString().Contains(QueryString, StringComparison.OrdinalIgnoreCase);
    });

    internal CancellationToken StartNewSearch()
    {
        CancelSearch();
        _cts = new CancellationTokenSource();
        return _cts.Token;
    }
}
