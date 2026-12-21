using Microsoft.Maui.Controls.Shapes;
using ProxyNodeHub;

namespace NodeHub;

// 带底部提示条的页面基类
public abstract class ToastPage : ContentPage
{
	private readonly Label _toastLabel;
	private readonly Border _toastBorder;
	private int _toastSeq;

	protected ToastPage()
	{
		Ui.PageBg(this);
		_toastLabel = new Label
		{
			FontSize = 13,
			HorizontalTextAlignment = TextAlignment.Center
		};
		_toastLabel.SetAppThemeColor(Label.TextColorProperty, Colors.Black, Colors.White);
		_toastBorder = Ui.Card(_toastLabel, 11);
		_toastBorder.Padding = new Thickness(12, 9);
		_toastBorder.Margin = new Thickness(18, 0, 18, 10);
		_toastBorder.IsVisible = false;
	}

	protected View WithToast(View body)
	{
		var grid = new Grid
		{
			RowDefinitions = new RowDefinitionCollection
			{
				new RowDefinition(GridLength.Star),
				new RowDefinition(GridLength.Auto)
			}
		};
		grid.Add(body, 0, 0);
		grid.Add(_toastBorder, 0, 1);
		return grid;
	}

	protected async void Toast(string message)
	{
		var seq = ++_toastSeq;
		_toastLabel.Text = message;
		_toastBorder.IsVisible = true;
		await Task.Delay(2600);
		if (seq == _toastSeq) _toastBorder.IsVisible = false;
	}
}

// ── 发现页 ──
public class DiscoverPage : ToastPage
{
	private readonly Dictionary<string, Button> _modeButtons = new();
	private readonly Label _summaryLabel = Ui.Text("", 13, color: Ui.Muted);
	private readonly Label _statusLabel = Ui.Text("", 13, color: Ui.Muted);
	private readonly Button _searchButton;
	private readonly Button _cancelButton;
	private readonly Button _mergeButton;
	private readonly Label _emptyLabel;
	private readonly Label _resultsHeader;
	private readonly Label _scoreNote;
	private readonly VerticalStackLayout _resultsStack = new() { Spacing = 10 };
	private List<RepoInfo> _repos = new();
	private bool _searched;
	private CancellationTokenSource? _cts;

	public DiscoverPage()
	{
		// 头部：标题 + 副标题 + 自签版小标
		var titleStack = new VerticalStackLayout { Spacing = 3 };
		titleStack.Add(Ui.Text("NodeHub", 24, bold: true));
		titleStack.Add(Ui.Text("找还在更新的免费节点仓库", 13, color: Ui.Muted));
		var chipLabel = new Label
		{
			Text = "自签版",
			FontSize = 12,
			TextColor = Ui.Accent,
			HorizontalTextAlignment = TextAlignment.Center
		};
		var chip = new Border
		{
			Stroke = Ui.Accent,
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 999 },
			Padding = new Thickness(10, 4),
			Content = chipLabel,
			VerticalOptions = LayoutOptions.Start
		};
		var header = new Grid
		{
			ColumnDefinitions = new ColumnDefinitionCollection
			{
				new ColumnDefinition(GridLength.Star),
				new ColumnDefinition(GridLength.Auto)
			}
		};
		header.Add(titleStack, 0, 0);
		header.Add(chip, 1, 0);

		// 模式分段选择
		var modeGrid = new Grid { ColumnSpacing = 4, Padding = 3 };
		for (int i = 0; i < SearchService.Modes.Length; i++)
			modeGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		for (int i = 0; i < SearchService.Modes.Length; i++)
		{
			var mode = SearchService.Modes[i];
			var button = new Button { Text = mode, FontSize = 14, CornerRadius = 10, Padding = new Thickness(0, 8) };
			button.Clicked += (_, _) =>
			{
				AppSettings.Mode = mode;
				RefreshModeButtons();
			};
			_modeButtons[mode] = button;
			modeGrid.Add(button, i, 0);
		}
		var modeBar = new Border
		{
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = 0,
			Content = modeGrid
		};
		modeBar.SetAppThemeColor(Border.BackgroundColorProperty,
			Color.FromArgb("#EFEFF2"), Color.FromArgb("#2C2C2E"));

		_searchButton = Ui.PrimaryButton("搜索并分析");
		_searchButton.FontSize = 17;
		_searchButton.Padding = new Thickness(10, 14);
		_searchButton.Clicked += async (_, _) => await RunSearchAsync();

		_cancelButton = Ui.SecondaryButton("取消");
		_cancelButton.IsVisible = false;
		_cancelButton.Clicked += (_, _) => _cts?.Cancel();

		var searchRow = new Grid
		{
			ColumnDefinitions = new ColumnDefinitionCollection
			{
				new ColumnDefinition(GridLength.Star),
				new ColumnDefinition(GridLength.Auto)
			},
			ColumnSpacing = 8
		};
		searchRow.Add(_searchButton, 0, 0);
		searchRow.Add(_cancelButton, 1, 0);

		_summaryLabel.HorizontalTextAlignment = TextAlignment.Center;
		_statusLabel.HorizontalTextAlignment = TextAlignment.Center;
		_statusLabel.IsVisible = false;
		var hintLabel = Ui.Text("只在打开 App 时搜，不后台定时", 12, color: Ui.Muted);
		hintLabel.HorizontalTextAlignment = TextAlignment.Center;

		var searchCardStack = new VerticalStackLayout { Spacing = 12 };
		searchCardStack.Add(modeBar);
		searchCardStack.Add(_summaryLabel);
		searchCardStack.Add(searchRow);
		searchCardStack.Add(_statusLabel);
		searchCardStack.Add(hintLabel);

		_emptyLabel = Ui.Text("还没搜过\n点上面的按钮，它会去 GitHub 找\n还在更新的免费节点仓库并打分", 14, color: Ui.Muted);
		_emptyLabel.HorizontalTextAlignment = TextAlignment.Center;
		_emptyLabel.LineHeight = 1.6;
		_emptyLabel.Margin = new Thickness(0, 24, 0, 0);

		_resultsHeader = Ui.Text("搜索结果", 16, bold: true);
		_resultsHeader.IsVisible = false;
		_scoreNote = Ui.Text("圆圈数字 = 活跃度评分（满分100，看仓库更新勤不勤）", 12, color: Ui.Muted);
		_scoreNote.IsVisible = false;

		_mergeButton = new Button
		{
			Text = "复制合并订阅（下载并去重）",
			FontAttributes = FontAttributes.Bold,
			FontSize = 15,
			CornerRadius = 14,
			Padding = new Thickness(10, 13),
			IsVisible = false
		};
		_mergeButton.SetAppThemeColor(Button.BackgroundColorProperty, Colors.Black, Colors.White);
		_mergeButton.SetAppThemeColor(Button.TextColorProperty, Colors.White, Colors.Black);
		_mergeButton.Clicked += async (_, _) => await RunMergeAsync();

		var mergeHint = Ui.Text("复制后导入 sing-box Lite 或小火箭", 12, color: Ui.Muted);
		mergeHint.HorizontalTextAlignment = TextAlignment.Center;
		mergeHint.SetBinding(VisualElement.IsVisibleProperty,
			new Binding(nameof(Button.IsVisible), source: _mergeButton));

		var body = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(18, 20, 18, 16) };
		body.Add(header);
		body.Add(Ui.Card(searchCardStack, 20));
		body.Add(_emptyLabel);
		body.Add(_resultsHeader);
		body.Add(_scoreNote);
		body.Add(_resultsStack);
		body.Add(_mergeButton);
		body.Add(mergeHint);

		Content = WithToast(new ScrollView { Content = body });
		RefreshModeButtons();
		RefreshSummary();
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		RefreshSummary();
	}

	private void RefreshSummary() =>
		_summaryLabel.Text = $"分析 {AppSettings.RepoCount} 个仓库 · 近 {AppSettings.InactiveDays} 天更新 · 跳过搜过的";

	private void RefreshModeButtons()
	{
		foreach (var (mode, button) in _modeButtons)
		{
			var selected = mode == AppSettings.Mode;
			button.BackgroundColor = selected ? Ui.Accent : Colors.Transparent;
			button.TextColor = selected ? Colors.White : Ui.Muted;
			button.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
		}
	}

	private void SetBusy(bool busy, string? status = null)
	{
		_searchButton.IsEnabled = !busy;
		_cancelButton.IsVisible = busy;
		_statusLabel.IsVisible = status != null;
		if (status != null) _statusLabel.Text = status;
	}

	private async Task RunSearchAsync()
	{
		_cts = new CancellationTokenSource();
		SetBusy(true, "正在搜索仓库…");
		try
		{
			var outcome = await SearchService.SearchAsync(AppSettings.Mode,
				msg => MainThread.BeginInvokeOnMainThread(() => SetBusy(true, msg)), _cts.Token);
			if (outcome.Error != null && outcome.Repos.Count == 0)
			{
				SetBusy(false);
				await DisplayAlertAsync("没搜到", outcome.Error, "好");
				return;
			}
			_repos = outcome.Repos;
			_searched = true;
			RenderResults();
			var note = outcome.FailedSearches + outcome.FailedRepos > 0
				? $"（部分来源失败：搜索 {outcome.FailedSearches}，仓库 {outcome.FailedRepos}）" : "";
			SetBusy(false, $"完成：{outcome.Candidates} 个仓库里验证到 {_repos.Count} 个有可用订阅{note}");
			_searchButton.Text = "重新搜索并分析";
		}
		catch (OperationCanceledException)
		{
			SetBusy(false);
			Toast("已取消，保留上次结果");
		}
		catch (Exception ex)
		{
			SetBusy(false);
			await DisplayAlertAsync("搜索失败", $"出了点问题：{ex.Message}\n检查网络，或先打开代理/VPN 再试。", "好");
		}
		finally
		{
			_cts.Dispose();
			_cts = null;
		}
	}

	private void RenderResults()
	{
		_emptyLabel.IsVisible = !_searched;
		_resultsHeader.IsVisible = _repos.Count > 0;
		_scoreNote.IsVisible = _repos.Count > 0;
		_mergeButton.IsVisible = _repos.Count > 0;
		_mergeButton.Text = "复制合并订阅（下载并去重）";
		_resultsStack.Children.Clear();
		foreach (var repo in _repos)
			_resultsStack.Add(Ui.RepoCard(repo, Toast));
	}

	private async Task RunMergeAsync()
	{
		_cts = new CancellationTokenSource();
		_mergeButton.IsEnabled = false;
		_cancelButton.IsVisible = true;
		try
		{
			var (base64, unique, total, _) = await SearchService.MergeAsync(_repos,
				msg => MainThread.BeginInvokeOnMainThread(() => SetBusy(false, msg)), _cts.Token);
			await Clipboard.Default.SetTextAsync(base64);
			_mergeButton.Text = $"复制合并订阅 · 去重后 {unique} 个节点";
			SetBusy(false, $"已复制：原始 {total} 个节点，去重后 {unique} 个");
			Toast("合并订阅已复制，去 sing-box Lite 或小火箭里导入");
		}
		catch (OperationCanceledException)
		{
			SetBusy(false);
			Toast("已取消合并");
		}
		catch (Exception ex)
		{
			SetBusy(false);
			await DisplayAlertAsync("合并失败", ex.Message, "好");
		}
		finally
		{
			_mergeButton.IsEnabled = true;
			_cancelButton.IsVisible = false;
			_cts.Dispose();
			_cts = null;
		}
	}
}

// ── 收藏页 ──
public class FavoritesPage : ToastPage
{
	private readonly VerticalStackLayout _stack = new() { Spacing = 10 };

	public FavoritesPage()
	{
		var body = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(18, 20, 18, 16) };
		body.Add(Ui.Text("我的收藏", 20, bold: true));
		body.Add(_stack);
		Content = WithToast(new ScrollView { Content = body });
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		Rebuild();
	}

	private void Rebuild()
	{
		_stack.Children.Clear();
		var favorites = FavoritesStore.All();
		if (favorites.Count == 0)
		{
			var empty = Ui.Text("还没有收藏\n在发现页点「收藏」，仓库会留在这里\n下次打开还在", 14, color: Ui.Muted);
			empty.HorizontalTextAlignment = TextAlignment.Center;
			empty.LineHeight = 1.6;
			empty.Margin = new Thickness(0, 32, 0, 0);
			_stack.Add(empty);
			return;
		}
		foreach (var favorite in favorites)
			_stack.Add(Ui.RepoCard(FavoritesStore.ToRepoInfo(favorite), Toast, Rebuild));
	}
}

// ── 设置页 ──
public class SettingsPage : ToastPage
{
	private readonly Entry _countEntry = NumberEntry();
	private readonly Entry _daysEntry = NumberEntry();
	private readonly Entry _tokenEntry;
	private readonly Label _tokenStatus = Ui.Text("", 12, color: Ui.Muted);

	public SettingsPage()
	{
		var cardStack = new VerticalStackLayout { Spacing = 4 };
		cardStack.Add(StepperRow("每次分析仓库数", "可填 5–50，点数字直接改", _countEntry,
			() => { AppSettings.RepoCount -= 5; RefreshValues(); },
			() => { AppSettings.RepoCount += 5; RefreshValues(); }));
		cardStack.Add(StepperRow("只看近几天更新", "可填 1–60，点数字直接改", _daysEntry,
			() => { AppSettings.InactiveDays -= 1; RefreshValues(); },
			() => { AppSettings.InactiveDays += 1; RefreshValues(); }));
		// 点数字改写：回车或失焦时保存，钳制在 AppSettings 里做；无效/为空恢复原值
		_countEntry.Completed += (_, _) => CommitCount();
		_countEntry.Unfocused += (_, _) => CommitCount();
		_daysEntry.Completed += (_, _) => CommitDays();
		_daysEntry.Unfocused += (_, _) => CommitDays();

		var tokenTitle = Ui.Text("GitHub Token（可选）", 15);
		tokenTitle.Margin = new Thickness(0, 14, 0, 0);
		cardStack.Add(tokenTitle);
		cardStack.Add(Ui.Text("不填也能搜，填了搜索额度更高。存在 iOS 钥匙串里，不明文保存。", 12, color: Ui.Muted));
		_tokenEntry = new Entry
		{
			Placeholder = "粘贴 Token",
			IsPassword = true,
			FontSize = 14
		};
		cardStack.Add(_tokenEntry);
		cardStack.Add(_tokenStatus);

		var saveButton = Ui.PrimaryButton("保存 Token");
		saveButton.Clicked += async (_, _) =>
		{
			if (string.IsNullOrWhiteSpace(_tokenEntry.Text))
			{
				Toast("先粘贴 Token 再保存");
				return;
			}
			var ok = await AppSettings.SetTokenAsync(_tokenEntry.Text);
			_tokenEntry.Text = "";
			Toast(ok ? "Token 已存入钥匙串" : "钥匙串写入失败，Token 没保存");
			await RefreshTokenStatusAsync();
		};
		var clearTokenButton = Ui.SecondaryButton("清除");
		clearTokenButton.Clicked += async (_, _) =>
		{
			await AppSettings.SetTokenAsync(null);
			_tokenEntry.Text = "";
			Toast("Token 已清除");
			await RefreshTokenStatusAsync();
		};
		var tokenButtons = new Grid
		{
			ColumnDefinitions = new ColumnDefinitionCollection
			{
				new ColumnDefinition(GridLength.Star),
				new ColumnDefinition(GridLength.Auto)
			},
			ColumnSpacing = 8
		};
		tokenButtons.Add(saveButton, 0, 0);
		tokenButtons.Add(clearTokenButton, 1, 0);
		cardStack.Add(tokenButtons);

		var clearHistoryButton = Ui.SecondaryButton("清除搜索记录");
		clearHistoryButton.Clicked += (_, _) =>
		{
			HistoryStore.Clear();
			Toast("搜索记录已清除，下次搜不再跳过旧仓库");
		};

		var about = Ui.Text("NodeHub 自签版 · 只找节点，不连接\n核心来自 wanvfx/ProxyNodeHub（MIT）", 12, color: Ui.Muted);
		about.HorizontalTextAlignment = TextAlignment.Center;
		about.LineHeight = 1.6;

		var body = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(18, 20, 18, 16) };
		body.Add(Ui.Text("设置", 20, bold: true));
		body.Add(Ui.Card(cardStack, 20));
		body.Add(clearHistoryButton);
		body.Add(about);
		Content = WithToast(new ScrollView { Content = body });
		RefreshValues();
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		RefreshValues();
		await RefreshTokenStatusAsync();
	}

	private void RefreshValues()
	{
		_countEntry.Text = AppSettings.RepoCount.ToString();
		_daysEntry.Text = AppSettings.InactiveDays.ToString();
	}

	private void CommitCount()
	{
		if (int.TryParse(_countEntry.Text?.Trim(), out var value))
		{
			AppSettings.RepoCount = value; // setter 钳制 5–50
			if (AppSettings.RepoCount != value) Toast($"仓库数范围 5–50，已调到 {AppSettings.RepoCount}");
		}
		RefreshValues(); // 无效/为空也走这里，恢复成当前值
	}

	private void CommitDays()
	{
		if (int.TryParse(_daysEntry.Text?.Trim(), out var value))
		{
			AppSettings.InactiveDays = value; // setter 钳制 1–60
			if (AppSettings.InactiveDays != value) Toast($"天数范围 1–60，已调到 {AppSettings.InactiveDays}");
		}
		RefreshValues();
	}

	private static Entry NumberEntry()
	{
		var entry = new Entry
		{
			Keyboard = Keyboard.Numeric,
			FontSize = 15,
			FontAttributes = FontAttributes.Bold,
			HorizontalTextAlignment = TextAlignment.Center,
			WidthRequest = 52,
			VerticalOptions = LayoutOptions.Center,
			BackgroundColor = Colors.Transparent
		};
		entry.SetAppThemeColor(Entry.TextColorProperty, Colors.Black, Colors.White);
		return entry;
	}

	private async Task RefreshTokenStatusAsync() =>
		_tokenStatus.Text = await AppSettings.HasTokenAsync() ? "当前状态：已保存 Token" : "当前状态：未填 Token";

	private static Grid StepperRow(string label, string hint, Entry valueEntry, Action onMinus, Action onPlus)
	{

		Button Round(string text, Action action)
		{
			var button = Ui.SecondaryButton(text);
			button.WidthRequest = 34;
			button.HeightRequest = 34;
			button.CornerRadius = 17;
			button.Padding = 0;
			button.FontSize = 17;
			button.Clicked += (_, _) => action();
			return button;
		}

		var stepper = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
		stepper.Add(Round("−", onMinus));
		stepper.Add(valueEntry);
		stepper.Add(Round("+", onPlus));

		var row = new Grid
		{
			ColumnDefinitions = new ColumnDefinitionCollection
			{
				new ColumnDefinition(GridLength.Star),
				new ColumnDefinition(GridLength.Auto)
			},
			Padding = new Thickness(0, 8)
		};
		var titleStack = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
		titleStack.Add(Ui.Text(label, 15));
		titleStack.Add(Ui.Text(hint, 11, color: Ui.Muted));
		row.Add(titleStack, 0, 0);
		row.Add(stepper, 1, 0);
		return row;
	}
}
