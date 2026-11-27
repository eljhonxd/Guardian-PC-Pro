using System.Collections;
using System.ComponentModel;
using System.Windows.Controls;

namespace Guardian.UI;

public sealed class SnapshotGrid : DataGrid
{
    private SortDescription[]? sorting;

    protected override void OnSorting(DataGridSortingEventArgs e)
    {
        base.OnSorting(e);
        sorting = Items.SortDescriptions.ToArray();
    }

    protected override void OnItemsSourceChanged(IEnumerable oldValue, IEnumerable newValue)
    {
        base.OnItemsSourceChanged(oldValue, newValue);
        if (sorting is not { Length: > 0 } || newValue is null) return;
        using (Items.DeferRefresh())
        {
            Items.SortDescriptions.Clear();
            foreach (var order in sorting) Items.SortDescriptions.Add(order);
        }

        foreach (var column in Columns)
        {
            column.SortDirection = sorting.Where(order => order.PropertyName == column.SortMemberPath)
                .Select(order => (ListSortDirection?)order.Direction).FirstOrDefault();
        }
    }
}
