using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FaxTracker.Core.Models;

namespace FaxTracker.Core.Ui
{
    public sealed class FaxListPresenter
    {
        private readonly Func<FaxScope, FaxFilter?, int, CancellationToken, Task<Page<FaxRow>>> _loader;
        private readonly HashSet<int> _selectedIds = new HashSet<int>();

        public FaxListPresenter(Func<FaxScope, FaxFilter?, int, CancellationToken, Task<Page<FaxRow>>> loader)
        {
            _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        }

        public FaxScope Scope { get; private set; } = FaxScope.Active;
        public FaxFilter? Filter { get; private set; }
        public int CurrentPage { get; private set; } = 1;
        public int TotalCount { get; private set; }
        public IReadOnlyList<FaxRow> Items { get; private set; } = Array.Empty<FaxRow>();
        public IReadOnlyCollection<int> SelectedIds => _selectedIds;
        public bool HasSelection => _selectedIds.Count > 0;

        public async Task LoadAsync(CancellationToken cancellationToken = default)
        {
            var result = await _loader(Scope, Filter, CurrentPage, cancellationToken).ConfigureAwait(false);
            Items = result.Items;
            TotalCount = result.TotalCount;
        }

        public Task SetScopeAsync(FaxScope scope, CancellationToken cancellationToken = default)
        {
            Scope = scope;
            CurrentPage = 1;
            _selectedIds.Clear();
            return LoadAsync(cancellationToken);
        }

        public Task SetFilterAsync(FaxFilter? filter, CancellationToken cancellationToken = default)
        {
            Filter = filter;
            CurrentPage = 1;
            _selectedIds.Clear();
            return LoadAsync(cancellationToken);
        }

        public Task GoToPageAsync(int page, CancellationToken cancellationToken = default)
        {
            if (page < 1)
                throw new ArgumentOutOfRangeException(nameof(page));

            CurrentPage = page;
            _selectedIds.Clear();
            return LoadAsync(cancellationToken);
        }

        public void SetSelected(int faxId, bool selected)
        {
            if (selected)
                _selectedIds.Add(faxId);
            else
                _selectedIds.Remove(faxId);
        }

        public void SelectAllOnPage(bool selected)
        {
            _selectedIds.Clear();
            if (selected)
            {
                foreach (var item in Items)
                    _selectedIds.Add(item.Id);
            }
        }

        public IReadOnlyList<int> GetSelectedIdsList() => _selectedIds.ToList();
    }
}
