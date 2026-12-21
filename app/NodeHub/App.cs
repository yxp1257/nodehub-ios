namespace NodeHub;

public class App : Application
{
	public App()
	{
		// 全局兜底：未处理异常先落盘，下次启动能在界面上看到，而不是只剩黑屏
		AppDomain.CurrentDomain.UnhandledException += (_, e) =>
			CrashGuard.Record(e.ExceptionObject as Exception);
		TaskScheduler.UnobservedTaskException += (_, e) =>
		{
			CrashGuard.Record(e.Exception);
			e.SetObserved();
		};
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		try
		{
			var tabs = new TabbedPage
			{
				SelectedTabColor = Ui.Accent,
				UnselectedTabColor = Ui.Muted
			};
			tabs.SetAppThemeColor(TabbedPage.BarBackgroundColorProperty, Colors.White, Color.FromArgb("#1C1C1E"));
			tabs.Children.Add(SafePage<DiscoverPage>("发现", "tab_discover.png"));
			tabs.Children.Add(SafePage<FavoritesPage>("收藏", "tab_favorites.png"));
			tabs.Children.Add(SafePage<SettingsPage>("设置", "tab_settings.png"));
			return new Window(tabs);
		}
		catch (Exception ex)
		{
			CrashGuard.Record(ex);
			return new Window(CrashGuard.ErrorPage("启动失败", ex));
		}
	}

	// 单个页面构造失败只坏这一页，其余页照常打开，错误直接显示在该页供截图
	private static Page SafePage<T>(string title, string icon) where T : Page, new()
	{
		try
		{
			// 必须带图标：iOS 标签栏给图标留了上半截，只设 Title 文字会被挤到下边显得小
			var page = new T { Title = title, IconImageSource = icon };
			return page;
		}
		catch (Exception ex)
		{
			CrashGuard.Record(ex);
			var error = CrashGuard.ErrorPage($"{title}页打开失败", ex);
			error.Title = title;
			error.IconImageSource = icon;
			return error;
		}
	}
}

// 异常记录与错误页：任何启动期失败都变成可见文字，绝不黑屏
public static class CrashGuard
{
	private static string FilePath
	{
		get
		{
			try { return Path.Combine(FileSystem.AppDataDirectory, "last_error.txt"); }
			catch { return Path.Combine(Path.GetTempPath(), "nodehub_last_error.txt"); }
		}
	}

	public static void Record(Exception? ex)
	{
		if (ex == null) return;
		try
		{
			File.WriteAllText(FilePath,
				$"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}");
		}
		catch { /* 记录失败也不能再抛 */ }
	}

	public static string? LastError()
	{
		try { return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null; }
		catch { return null; }
	}

	public static ContentPage ErrorPage(string title, Exception ex)
	{
		var label = new Label
		{
			Text = $"{title}\n\n把这一屏截图发回来就能定位。\n\n{ex.GetType().Name}: {ex.Message}\n\n{ex.StackTrace}",
			FontSize = 13,
			TextColor = Colors.Black
		};
		return new ContentPage
		{
			BackgroundColor = Colors.White,
			Content = new ScrollView
			{
				Content = new VerticalStackLayout
				{
					Padding = new Thickness(20, 40, 20, 20),
					Children = { label }
				}
			}
		};
	}
}
