using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FaxTracker.Core.Models;
using FaxTracker.Core.Ui;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class FaxListPresenterTests
    {
        [Fact]
        public async Task FilterChange_ResetsToPage1()
        {
            var calls = new List<(FaxScope Scope, FaxFilter? Filter, int Page)>();
            var presenter = new FaxListPresenter((scope, filter, page, _) =>
            {
                calls.Add((scope, filter, page));
                return Task.FromResult(new Page<FaxRow>(
                    new[] { MakeRow(page * 10) },
                    100));
            });

            await presenter.GoToPageAsync(3);
            Assert.Equal(3, presenter.CurrentPage);

            var filter = new FaxFilter("اختبار", null, null, null, null, null, null, null);
            await presenter.SetFilterAsync(filter);

            Assert.Equal(1, presenter.CurrentPage);
            Assert.Equal(1, calls[calls.Count - 1].Page);
            Assert.Equal(filter, calls[calls.Count - 1].Filter);
        }

        [Fact]
        public async Task PageChange_ClearsSelection()
        {
            var presenter = new FaxListPresenter((_, _, page, _) =>
                Task.FromResult(new Page<FaxRow>(new[] { MakeRow(page) }, 100)));

            await presenter.LoadAsync();
            presenter.SetSelected(1, true);
            Assert.True(presenter.HasSelection);

            await presenter.GoToPageAsync(2);

            Assert.False(presenter.HasSelection);
            Assert.Empty(presenter.SelectedIds);
        }

        [Fact]
        public async Task BulkButtons_DisabledWithoutSelection()
        {
            var presenter = new FaxListPresenter((_, _, _, _) =>
                Task.FromResult(new Page<FaxRow>(new[] { MakeRow(42) }, 1)));

            await presenter.LoadAsync();
            Assert.False(presenter.HasSelection);

            presenter.SetSelected(42, true);
            Assert.True(presenter.HasSelection);

            presenter.SetSelected(42, false);
            Assert.False(presenter.HasSelection);
        }

        private static FaxRow MakeRow(int id) => new FaxRow(
            id,
            $"2026-12-26-{id}",
            $"موضوع {id}",
            "الأمانة",
            "فرع 1",
            0,
            0,
            1,
            null,
            null,
            DateTime.Now);
    }
}
