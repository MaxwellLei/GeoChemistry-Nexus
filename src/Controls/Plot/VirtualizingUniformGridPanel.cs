using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

#nullable enable
namespace GeoChemistryNexus.Controls
{
    /// <summary>
    /// 等尺寸卡片的虚拟化换行面板：横向排列、自动换行、纵向像素滚动。
    /// 所有项使用同一个 <see cref="ItemSize"/>，按索引直接计算行列，只创建可见项和附近的缓冲项容器。
    /// 用于模板卡片列表，替代 VirtualizingWrapPanel 依赖。
    /// </summary>
    public class VirtualizingUniformGridPanel : VirtualizingPanel, IScrollInfo
    {
        private const double WheelStep = 48;
        private const int InitialContainerCount = 16;
        private const int ScrollingContainerCount = 20;

        private int _columns = 1;

        private Size _extent;
        private Size _viewport;
        private Point _offset;
        private bool _canVerticallyScroll;
        private bool _canHorizontallyScroll;

        #region 依赖属性

        /// <summary>单元格尺寸。宽度决定列数，高度决定行高。</summary>
        public Size ItemSize
        {
            get => (Size)GetValue(ItemSizeProperty);
            set => SetValue(ItemSizeProperty, value);
        }

        public static readonly DependencyProperty ItemSizeProperty =
            DependencyProperty.Register(
                nameof(ItemSize),
                typeof(Size),
                typeof(VirtualizingUniformGridPanel),
                new FrameworkPropertyMetadata(new Size(200, 200), FrameworkPropertyMetadataOptions.AffectsMeasure));

        #endregion

        #region 可见范围（供外部请求缩略图等使用）

        /// <summary>
        /// 当前视口内（不含缓冲项）可见的项索引范围，闭区间；没有可见项时返回 (-1, -1)。
        /// </summary>
        public (int First, int Last) GetVisibleIndexRange() => GetVisibleIndexRange(ItemCount);

        private (int First, int Last) GetVisibleIndexRange(int count)
        {
            if (count == 0 || ItemSize.Height <= 0 || _viewport.Height <= 0)
                return (-1, -1);

            int firstRow = (int)Math.Floor(_offset.Y / ItemSize.Height);
            int lastRow = (int)Math.Ceiling((_offset.Y + _viewport.Height) / ItemSize.Height) - 1;
            int first = Math.Max(0, firstRow * _columns);
            int last = Math.Min(count - 1, (lastRow + 1) * _columns - 1);
            return first > last ? (-1, -1) : (first, last);
        }

        private int ItemCount => ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;

        #endregion

        #region 测量与排列

        protected override Size MeasureOverride(Size availableSize)
        {
            // 访问 InternalChildren 才会初始化 ItemContainerGenerator，否则后者为 null
            _ = InternalChildren;

            var owner = ItemsControl.GetItemsOwner(this);
            int count = owner?.Items.Count ?? 0;

            double itemW = ItemSize.Width;
            double itemH = ItemSize.Height;
            if (itemW <= 0 || itemH <= 0)
                return new Size(0, 0);

            double width = double.IsInfinity(availableSize.Width) ? itemW : availableSize.Width;
            double height = double.IsInfinity(availableSize.Height) ? itemH * Math.Max(1, count) : availableSize.Height;

            // 允许 0.5px 误差：ComputeItemSize 得到的 cell*列数 可能因浮点略小于可用宽度
            _columns = Math.Max(1, (int)Math.Floor((width + 0.5) / itemW));
            int rows = (count + _columns - 1) / _columns;

            var extent = new Size(width, rows * itemH);
            var viewport = new Size(width, height);
            UpdateScrollInfo(extent, viewport);

            Realize(count, owner);

            return new Size(width, double.IsInfinity(availableSize.Height) ? extent.Height : height);
        }

        private void Realize(int count, ItemsControl? owner)
        {
            var (firstVisible, lastVisible) = GetVisibleIndexRange(count);
            if (firstVisible < 0)
            {
                CleanUp(0, -1, owner);
                return;
            }

            int visibleCount = lastVisible - firstVisible + 1;
            int targetCount = _offset.Y == 0 ? InitialContainerCount : ScrollingContainerCount;
            // 优先保留全部可见项，剩余容器用于视口两侧的缓冲。
            int realizedCount = Math.Min(count, Math.Max(visibleCount, targetCount));
            int first = Math.Clamp(firstVisible - (realizedCount - visibleCount) / 2, 0, count - realizedCount);
            int last = first + realizedCount - 1;

            // 先回收离开缓冲区的容器，快速跳滚时可以在同一次布局中复用。
            CleanUp(first, last, owner);

            var generator = (IItemContainerGenerator)ItemContainerGenerator;
            var startPos = generator.GeneratorPositionFromIndex(first);
            int childIndex = startPos.Offset == 0 ? startPos.Index : startPos.Index + 1;

            using (generator.StartAt(startPos, GeneratorDirection.Forward, true))
            {
                for (int i = first; i <= last; i++)
                {
                    var child = (UIElement)generator.GenerateNext(out _);
                    // GenerateNext 对回收容器不标记为新建，但仍需重新挂入面板并准备绑定。
                    if (VisualTreeHelper.GetParent(child) != this)
                    {
                        if (childIndex >= InternalChildren.Count)
                            AddInternalChild(child);
                        else
                            InsertInternalChild(childIndex, child);
                        generator.PrepareItemContainer(child);
                    }

                    child.Measure(ItemSize);
                    childIndex++;
                }
            }
        }

        /// <summary>回收 [first, last] 之外的容器。</summary>
        private void CleanUp(int first, int last, ItemsControl? owner)
        {
            var generator = (IItemContainerGenerator)ItemContainerGenerator;
            var recycling = ItemContainerGenerator as IRecyclingItemContainerGenerator;
            bool recycle = recycling != null && owner != null && GetVirtualizationMode(owner) == VirtualizationMode.Recycling;

            for (int i = InternalChildren.Count - 1; i >= 0; i--)
            {
                var pos = new GeneratorPosition(i, 0);
                int itemIndex = generator.IndexFromGeneratorPosition(pos);
                if (itemIndex >= first && itemIndex <= last)
                    continue;

                if (recycle)
                    recycling!.Recycle(pos, 1);
                else
                    generator.Remove(pos, 1);

                RemoveInternalChildRange(i, 1);
            }
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var generator = (IItemContainerGenerator)ItemContainerGenerator;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int itemIndex = generator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                if (itemIndex < 0)
                    continue;

                int row = itemIndex / _columns;
                int col = itemIndex % _columns;
                InternalChildren[i].Arrange(new Rect(
                    col * ItemSize.Width - _offset.X,
                    row * ItemSize.Height - _offset.Y,
                    ItemSize.Width,
                    ItemSize.Height));
            }

            return finalSize;
        }

        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Remove:
                case NotifyCollectionChangedAction.Replace:
                    RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                    break;
                case NotifyCollectionChangedAction.Move:
                    RemoveInternalChildRange(args.OldPosition.Index, args.ItemUICount);
                    break;
                case NotifyCollectionChangedAction.Reset:
                    if (InternalChildren.Count > 0)
                        RemoveInternalChildRange(0, InternalChildren.Count);
                    break;
            }

            InvalidateMeasure();
        }

        #endregion

        #region IScrollInfo

        public ScrollViewer? ScrollOwner { get; set; }

        public bool CanVerticallyScroll
        {
            get => _canVerticallyScroll;
            set => _canVerticallyScroll = value;
        }

        public bool CanHorizontallyScroll
        {
            get => _canHorizontallyScroll;
            set => _canHorizontallyScroll = value;
        }

        public double ExtentWidth => _extent.Width;
        public double ExtentHeight => _extent.Height;
        public double ViewportWidth => _viewport.Width;
        public double ViewportHeight => _viewport.Height;
        public double HorizontalOffset => _offset.X;
        public double VerticalOffset => _offset.Y;

        private void UpdateScrollInfo(Size extent, Size viewport)
        {
            bool changed = extent != _extent || viewport != _viewport;
            _extent = extent;
            _viewport = viewport;

            double maxY = Math.Max(0, extent.Height - viewport.Height);
            double y = Math.Min(Math.Max(0, _offset.Y), maxY);
            if (Math.Abs(y - _offset.Y) > 0.01)
            {
                _offset.Y = y;
                changed = true;
            }

            if (_offset.X != 0)
            {
                _offset.X = 0;
                changed = true;
            }

            if (changed)
                ScrollOwner?.InvalidateScrollInfo();
        }

        public void SetVerticalOffset(double offset)
        {
            double maxY = Math.Max(0, _extent.Height - _viewport.Height);
            offset = double.IsNaN(offset) ? 0 : Math.Min(Math.Max(0, offset), maxY);
            if (Math.Abs(offset - _offset.Y) < 0.01)
                return;

            _offset.Y = offset;
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateMeasure();
        }

        public void SetHorizontalOffset(double offset)
        {
        }

        public void LineUp() => SetVerticalOffset(_offset.Y - WheelStep / 3);
        public void LineDown() => SetVerticalOffset(_offset.Y + WheelStep / 3);
        public void PageUp() => SetVerticalOffset(_offset.Y - _viewport.Height);
        public void PageDown() => SetVerticalOffset(_offset.Y + _viewport.Height);
        public void MouseWheelUp() => SetVerticalOffset(_offset.Y - WheelStep);
        public void MouseWheelDown() => SetVerticalOffset(_offset.Y + WheelStep);
        public void LineLeft() { }
        public void LineRight() { }
        public void PageLeft() { }
        public void PageRight() { }
        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }

        protected override void BringIndexIntoView(int index)
        {
            if (index >= 0 && index < ItemCount)
                ScrollRowIntoView(index);
        }

        public Rect MakeVisible(Visual visual, Rect rectangle)
        {
            var owner = ItemsControl.GetItemsOwner(this);
            if (owner != null && ItemsControl.ContainerFromElement(owner, visual) is { } container)
            {
                int index = owner.ItemContainerGenerator.IndexFromContainer(container);
                if (index >= 0)
                    ScrollRowIntoView(index);
            }

            return rectangle;
        }

        private void ScrollRowIntoView(int index)
        {
            double top = index / _columns * ItemSize.Height;
            double bottom = top + ItemSize.Height;
            if (top < _offset.Y)
                SetVerticalOffset(top);
            else if (bottom > _offset.Y + _viewport.Height)
                SetVerticalOffset(bottom - _viewport.Height);
        }

        #endregion
    }
}
