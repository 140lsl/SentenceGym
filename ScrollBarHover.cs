using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace SentenceGym;

/// <summary>
/// 滚动条默认隐身，只有鼠标进入对应的滚动区域才浮出来。
/// ScrollViewer 的模板部件不是普通命名元素，这里统一挂钩，避免每个页面各写一遍样式。
/// </summary>
public partial class MainWindow
{
    private readonly HashSet<ScrollViewer> _knownScrollViewers = new();
    private readonly HashSet<ScrollViewer> _activeScrollViewers = new();

    public void EnableScrollBarHover()
    {
        PageHost.LayoutUpdated += (_, _) => HookScrollBars(PageHost);
    }

    private void HookScrollBars(DependencyObject root)
    {
        if (root is ScrollViewer viewer)
        {
            if (_knownScrollViewers.Add(viewer))
                viewer.Loaded += (_, _) => ActivateScrollBarHover(viewer);
            if (viewer.IsLoaded)
                ActivateScrollBarHover(viewer);
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            HookScrollBars(VisualTreeHelper.GetChild(root, i));
    }

    private void ActivateScrollBarHover(ScrollViewer viewer)
    {
        if (_activeScrollViewers.Contains(viewer)) return;
        viewer.ApplyTemplate();
        viewer.UpdateLayout();

        ScrollBar? vertical = viewer.Template?.FindName("PART_VerticalScrollBar", viewer) as ScrollBar;
        ScrollBar? horizontal = viewer.Template?.FindName("PART_HorizontalScrollBar", viewer) as ScrollBar;
        if (vertical == null && horizontal == null)
        {
            // 模板可能还没长出来，等下一次布局再试，不重复挂事件。
            viewer.Dispatcher.BeginInvoke(new Action(() => ActivateScrollBarHover(viewer)), DispatcherPriority.Loaded);
            return;
        }

        _activeScrollViewers.Add(viewer);
        SetScrollBarsOpacity(vertical, horizontal, 0);
        viewer.MouseEnter += (_, _) => SetScrollBarsOpacity(vertical, horizontal, 1);
        viewer.MouseLeave += (_, _) => SetScrollBarsOpacity(vertical, horizontal, 0);
    }

    private static void SetScrollBarsOpacity(ScrollBar? vertical, ScrollBar? horizontal, double opacity)
    {
        if (vertical != null) vertical.Opacity = opacity;
        if (horizontal != null) horizontal.Opacity = opacity;
    }
}
