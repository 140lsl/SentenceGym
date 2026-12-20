using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using SentenceGym.Services;

namespace SentenceGym;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataRoot);
                File.WriteAllText(Path.Combine(AppPaths.DataRoot, "crash.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}{args.Exception}");
            }
            catch
            {
                // 连日志都写不下去时保持原始异常流程。
            }
        };

        // 便携版第一次启动：旧版本机数据还在 LOCALAPPDATA 时，问一句要不要搬过来。
        // 只搬学习数据，不搬 WebView2 登录状态和 ai-config.json。
        if (LegacyMigration.IsAvailable)
        {
            MessageBoxResult choice = MessageBox.Show(
                "检测到旧版学习记录。\n\n要把旧版进度、设置、笔记和自定义课程导入当前便携版吗？\n\n不会导入 DeepSeek 登录状态和 API Key。",
                "句场 · 迁移旧数据",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (choice == MessageBoxResult.Yes)
            {
                try
                {
                    LegacyMigration.Import();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        $"旧数据导入失败：{ex.Message}\n\n便携版会先以空白数据启动，你仍可在关闭程序后手动复制 state.json 和 settings.json。",
                        "句场 · 迁移失败",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
            }
        }

        // 主题先套上，再让 StartupUri 去建主窗口（刷子颜色改的是同一批实例）
        ThemeService.Apply(UserSettings.Current.Theme);
        ClickSound.Enabled = UserSettings.Current.ClickSound;

        // 全应用统一：任何按钮/单选按钮点下去都有一下轻微的「嗒」
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent,
            new RoutedEventHandler((_, _) => ClickSound.Play()));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ParserService.Shared.Dispose();
        base.OnExit(e);
    }
}
