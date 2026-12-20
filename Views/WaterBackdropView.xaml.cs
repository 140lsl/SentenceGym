using System.Windows.Controls;

namespace SentenceGym.Views;

/// <summary>
/// 水感拟态主题的静态水玻璃底。没有 timer、没有动画、没有模糊效果：
/// 层次全部由半透明渐变、固定高光和气泡撑出来，切主题时只切可见性，不耗帧。
/// </summary>
public partial class WaterBackdropView : UserControl
{
    public WaterBackdropView()
    {
        InitializeComponent();
    }

    /// <summary>保留原来的开关接口；静态底不需要启停动画。</summary>
    public bool IsActive { get; set; }
}
