using Microsoft.Maui.Controls.Shapes;
using ProxyNodeHub;

namespace NodeHub;

// 界面小件：颜色、卡片、仓库卡（发现页和收藏页共用）
public static class Ui
{
	public static readonly Color Accent = Color.FromArgb("#1A9E54");
	public static readonly Color Muted = Color.FromArgb("#8A8A93");

	public static void PageBg(Page page) =>
		page.SetAppThemeColor(Page.BackgroundColorProperty, Color.FromArgb("#F6F6F8"), Colors.Black);

	public static Border Card(View content, double radius = 18)
	{
		var border = new Border
		{
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = radius },
			Padding = 14,
			Content = content
		};
		border.SetAppThemeColor(Border.BackgroundColorProperty, Colors.White, Color.FromArgb("#1C1C1E"));
		border.SetAppTheme(Border.StrokeProperty,
			new SolidColorBrush(Color.FromArgb("#E3E3E8")), new SolidColorBrush(Color.FromArgb("#2C2C2E")));
		return border;
	}

	public static Label Text(string text, double size, bool bold = false, Color? color = null)
	{
		var label = new Label
		{
			Text = text,
			FontSize = size,
			FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
		};
		if (color != null) label.TextColor = color;
		else label.SetAppThemeColor(Label.TextColorProperty, Colors.Black, Colors.White);
		return label;
	}

	public static Button PrimaryButton(string text)
	{
		return new Button
		{
			Text = text,
			BackgroundColor = Accent,
			TextColor = Colors.White,
			FontAttributes = FontAttributes.Bold,
			CornerRadius = 12,
			Padding = new Thickness(10, 9)
		};
	}

	public static Button SecondaryButton(string text)
	{
		var button = new Button
		{
			Text = text,
			CornerRadius = 12,
			Padding = new Thickness(10, 9)
		};
		button.SetAppThemeColor(Button.BackgroundColorProperty, Color.FromArgb("#EFEFF2"), Color.FromArgb("#2C2C2E"));
		button.SetAppThemeColor(Button.TextColorProperty, Colors.Black, Colors.White);
		return button;
	}

	// 仓库卡：圆形评分 + 仓库名 + 副行 + 复制订阅/收藏
	public static Border RepoCard(RepoInfo repo, Action<string> toast, Action? onFavoriteChanged = null)
	{
		var scoreLabel = new Label
		{
			Text = repo.Score.ToString(),
			FontSize = 17,
			FontAttributes = FontAttributes.Bold,
			TextColor = Accent,
			HorizontalTextAlignment = TextAlignment.Center,
			VerticalTextAlignment = TextAlignment.Center
		};
		var scoreCircle = new Border
		{
			WidthRequest = 46,
			HeightRequest = 46,
			Stroke = Accent,
			StrokeThickness = 2,
			StrokeShape = new RoundRectangle { CornerRadius = 23 },
			Padding = 0,
			Content = scoreLabel,
			VerticalOptions = LayoutOptions.Center
		};
		scoreCircle.SetAppThemeColor(Border.BackgroundColorProperty,
			Color.FromArgb("#EAF7EF"), Color.FromArgb("#123524"));

		var best = repo.Links.OrderByDescending(l => l.NodeCount).FirstOrDefault();
		var rel = GitHubAnalyzer.RelativeTime(repo.LastPush);
		var relText = rel.Contains('前') || rel == "刚刚" ? rel + "更新" : rel + " 更新";
		var nameLabel = Text(repo.FullName, 15, bold: true);
		nameLabel.LineBreakMode = LineBreakMode.TailTruncation;
		var subLabel = Text($"{relText} · {repo.TotalNodes} 个节点 · {best?.Type ?? "-"}", 12, color: Muted);

		var titleStack = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
		titleStack.Add(nameLabel);
		titleStack.Add(subLabel);

		var header = new Grid
		{
			ColumnDefinitions = new ColumnDefinitionCollection
			{
				new ColumnDefinition(GridLength.Auto),
				new ColumnDefinition(GridLength.Star)
			},
			ColumnSpacing = 12
		};
		header.Add(scoreCircle, 0, 0);
		header.Add(titleStack, 1, 0);

		var copyButton = PrimaryButton("复制订阅");
		copyButton.Clicked += async (_, _) =>
		{
			if (best == null) { toast("这个仓库没有验证通过的订阅"); return; }
			await Clipboard.Default.SetTextAsync(best.Url);
			toast("订阅链接已复制，去 sing-box Lite 或小火箭里导入");
		};

		var favButton = SecondaryButton(FavoritesStore.IsFavorite(repo.FullName) ? "已收藏" : "收藏");
		favButton.WidthRequest = 86;
		favButton.Clicked += (_, _) =>
		{
			var now = FavoritesStore.Toggle(repo);
			favButton.Text = now ? "已收藏" : "收藏";
			toast(now ? "已收藏，重启 App 还在" : "已取消收藏");
			onFavoriteChanged?.Invoke();
		};

		var buttons = new Grid
		{
			ColumnDefinitions = new ColumnDefinitionCollection
			{
				new ColumnDefinition(GridLength.Star),
				new ColumnDefinition(GridLength.Auto)
			},
			ColumnSpacing = 8
		};
		buttons.Add(copyButton, 0, 0);
		buttons.Add(favButton, 1, 0);

		var stack = new VerticalStackLayout { Spacing = 12 };
		stack.Add(header);
		stack.Add(buttons);
		return Card(stack);
	}
}
