using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using HashCalculator.ViewModels.Pages;
using Wpf.Ui.Abstractions.Controls;

namespace HashCalculator.Views.Pages;

public partial class HomePage : Page, INavigableView<HomeViewModel>
{
    public HomeViewModel ViewModel { get; }

    public static HomePage Current { get; private set; }

    public HomePage(HomeViewModel viewModel)
    {
        Current = this;
        this.ViewModel = viewModel;
        this.DataContext = this.ViewModel;
        this.InitializeComponent();
        ((INotifyCollectionChanged)this.MainDataGrid.Items).CollectionChanged +=
            this.MainDataGridItemsCollectionChanged;
    }

    private void MainDataGridLoadingRow(object sender, DataGridRowEventArgs e)
    {
        this.ApplyRowNumber(e.Row);
    }

    private void MainDataGridSorting(object sender, DataGridSortingEventArgs e)
    {
        this.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(this.UpdateRowNumbers));
    }

    private void MainDataGridItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        this.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(this.UpdateRowNumbers));
    }

    private void ApplyRowNumber(DataGridRow row)
    {
        row.Header = row.Item is HashViewModel ? row.GetIndex() + 1 : null;
    }

    private void UpdateRowNumbers()
    {
        if (this.MainDataGrid == null)
        {
            return;
        }
        foreach (DataGridRow row in FindVisualChildren<DataGridRow>(this.MainDataGrid))
        {
            this.ApplyRowNumber(row);
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent == null)
        {
            yield break;
        }
        int childCount = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < childCount; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typedChild)
            {
                yield return typedChild;
            }
            foreach (T descendant in FindVisualChildren<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private void DataGridHashingFilesDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] data && data.Length != 0)
        {
            // 当用户把本地磁盘分区图标拖入程序窗口
            if (data[0].EndsWith(":\\"))
            {
                // 只要确定第一个是分区根目录，那其他项也都是分区根目录
                // 因为 Windows 不支持把不同区域的内容同时拖入程序窗口
                this.ViewModel.BeginDisplayModels(data.Select(
                    partition => new PathPackage(partition, partition,
                    Settings.Current.SelectedSearchMethodForDragDrop)).ToArray());
            }
            else
            {
                string parentDir = Path.GetDirectoryName(data[0]);
                this.ViewModel.BeginDisplayModels(new PathPackage(parentDir, data,
                    Settings.Current.SelectedSearchMethodForDragDrop));
            }
        }
    }

    private void MainDataGridContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is DataGrid dataGrid)
        {
            // 子菜单的 CommandParameter 依赖 RelativeSource 跨层查找，可能拿不到
            // PlacementTarget.SelectedItems；菜单打开时直接从 DataGrid 取快照作为可靠来源
            this.ViewModel.SelectedModelsForTable = dataGrid.SelectedItems
                .OfType<HashViewModel>()
                .ToArray();
        }
    }

    private void DataGridHashingFilesPrevKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && sender is DataGrid dataGrid)
        {
            dataGrid.SelectedItem = null;
        }
    }

    private void TextBoxHashOrFilePathPreviewDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] data || data.Length == 0)
        {
            return;
        }
        this.ViewModel.HashStringOrChecklistPath = data[0];
    }

    private void HashStringOrChecklistPathPreviewDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
    }

    private void InfoBadgeMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is HashViewModel hashViewModel)
        {
            hashViewModel.ShowHashDetailsWindowAction();
        }
    }

    private void DefaultOutputTypeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        this.ViewModel.RefreshAllOutputTypeAction();
    }
}
