namespace NodeHub;

public class App : Application
{
	protected override Window CreateWindow(IActivationState? activationState)
	{
		var tabs = new TabbedPage
		{
			SelectedTabColor = Ui.Accent,
			UnselectedTabColor = Ui.Muted
		};
		tabs.SetAppThemeColor(TabbedPage.BarBackgroundColorProperty, Colors.White, Color.FromArgb("#1C1C1E"));
		tabs.Children.Add(new DiscoverPage { Title = "发现" });
		tabs.Children.Add(new FavoritesPage { Title = "收藏" });
		tabs.Children.Add(new SettingsPage { Title = "设置" });
		return new Window(tabs);
	}
}
