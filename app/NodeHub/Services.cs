using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProxyNodeHub;
#if IOS
using Foundation;
#endif

namespace NodeHub;

// ── 设置（仓库数 / 天数 / 模式存 Preferences，Token 存钥匙串）──
public static class AppSettings
{
	// Preferences 读取在启动路径上，全部兜底：读不到就用默认值，绝不拖死首屏
	public static int RepoCount
	{
		get { try { return Math.Clamp(Preferences.Default.Get("repo_count", 10), 5, 50); } catch { return 10; } }
		set { try { Preferences.Default.Set("repo_count", Math.Clamp(value, 5, 50)); } catch { } }
	}

	public static int InactiveDays
	{
		get { try { return Math.Clamp(Preferences.Default.Get("inactive_days", 7), 1, 60); } catch { return 7; } }
		set { try { Preferences.Default.Set("inactive_days", Math.Clamp(value, 1, 60)); } catch { } }
	}

	public static string Mode
	{
		get { try { return Preferences.Default.Get("mode", "标准"); } catch { return "标准"; } }
		set { try { Preferences.Default.Set("mode", value); } catch { } }
	}

	private const string TokenKey = "github_token";

	public static async Task<string?> GetTokenAsync()
	{
		try { return await SecureStorage.Default.GetAsync(TokenKey); }
		catch { return null; }
	}

	public static async Task<bool> HasTokenAsync() => !string.IsNullOrEmpty(await GetTokenAsync());

	// 返回 false 表示钥匙串写入失败（不回退明文存储）
	public static async Task<bool> SetTokenAsync(string? token)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(token)) SecureStorage.Default.Remove(TokenKey);
			else await SecureStorage.Default.SetAsync(TokenKey, token.Trim());
			return true;
		}
		catch { return false; }
	}
}

// ── 收藏（JSON 落沙盒目录，重启保留）──
public sealed record FavoriteLink(string Name, string Url, string Type, int NodeCount);
public sealed record FavoriteRepo(string FullName, int Score, string? LastPush, int TotalNodes, List<FavoriteLink> Links);

[JsonSerializable(typeof(List<FavoriteRepo>))]
[JsonSerializable(typeof(Dictionary<string, long>))]
internal partial class AppJsonContext : JsonSerializerContext;

public static class FavoritesStore
{
	private static string FilePath => Path.Combine(FileSystem.AppDataDirectory, "favorites.json");
	private static List<FavoriteRepo>? _cache;

	public static List<FavoriteRepo> All()
	{
		if (_cache != null) return _cache;
		try
		{
			_cache = File.Exists(FilePath)
				? JsonSerializer.Deserialize(File.ReadAllText(FilePath), AppJsonContext.Default.ListFavoriteRepo) ?? new()
				: new();
		}
		catch { _cache = new(); }
		return _cache;
	}

	public static bool IsFavorite(string fullName) =>
		All().Any(f => string.Equals(f.FullName, fullName, StringComparison.OrdinalIgnoreCase));

	// 返回切换后的状态：true=已收藏
	public static bool Toggle(RepoInfo repo)
	{
		var list = All();
		var existing = list.FirstOrDefault(f =>
			string.Equals(f.FullName, repo.FullName, StringComparison.OrdinalIgnoreCase));
		bool nowFavorite;
		if (existing != null)
		{
			list.Remove(existing);
			nowFavorite = false;
		}
		else
		{
			list.Insert(0, new FavoriteRepo(repo.FullName, repo.Score, repo.LastPush, repo.TotalNodes,
				repo.Links.Where(l => l.NodeCount > 0)
					.Select(l => new FavoriteLink(l.Name, l.Url, l.Type, l.NodeCount)).ToList()));
			nowFavorite = true;
		}
		try { AtomicFile.Write(FilePath, JsonSerializer.Serialize(list, AppJsonContext.Default.ListFavoriteRepo)); }
		catch { /* 落盘失败不影响本次收藏状态 */ }
		return nowFavorite;
	}

	public static RepoInfo ToRepoInfo(FavoriteRepo f) => new()
	{
		FullName = f.FullName,
		Score = f.Score,
		LastPush = f.LastPush,
		TotalNodes = f.TotalNodes,
		Links = f.Links.Select(l => new SubscriptionLink
		{
			Name = l.Name, Url = l.Url, Type = l.Type,
			NodeCount = l.NodeCount, IsValid = true, IsAnalyzed = true
		}).ToList()
	};
}

// ── 搜索记录（7 天内搜过的仓库跳过）──
public static class HistoryStore
{
	private const int ExcludeDays = 7;
	private static string FilePath => Path.Combine(FileSystem.AppDataDirectory, "search_history.json");
	private static Dictionary<string, long>? _cache;

	private static Dictionary<string, long> Load()
	{
		if (_cache != null) return _cache;
		try
		{
			_cache = File.Exists(FilePath)
				? JsonSerializer.Deserialize(File.ReadAllText(FilePath), AppJsonContext.Default.DictionaryStringInt64) ?? new()
				: new();
		}
		catch { _cache = new(); }
		return _cache;
	}

	public static bool IsExcluded(string fullName) =>
		Load().TryGetValue(fullName, out var ticks) &&
		DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) < TimeSpan.FromDays(ExcludeDays);

	public static void MarkSearched(IEnumerable<string> fullNames)
	{
		var map = Load();
		var now = DateTime.UtcNow.Ticks;
		foreach (var name in fullNames) map[name] = now;
		// 顺手清掉过期的，避免文件一直长
		var cutoff = DateTime.UtcNow.AddDays(-ExcludeDays).Ticks;
		foreach (var key in map.Where(kv => kv.Value < cutoff).Select(kv => kv.Key).ToList())
			map.Remove(key);
		try { AtomicFile.Write(FilePath, JsonSerializer.Serialize(map, AppJsonContext.Default.DictionaryStringInt64)); }
		catch { /* 落盘失败下次重搜即可 */ }
	}

	public static void Clear()
	{
		_cache = new();
		try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
	}
}

// ── 搜索编排（宿主层：调 core 的 DiscoveryEngine，不重写发现逻辑）──
public sealed record SearchOutcome(List<RepoInfo> Repos, int Candidates, int FailedSearches, int FailedRepos, string? Error);

public static class SearchService
{
	public static readonly string[] Modes = { "极速", "标准", "深度", "兼容" };

	private static int ConcurrencyOf(string mode) => mode switch
	{
		"极速" => 10,
		"深度" => 8,
		"兼容" => 1,
		_ => 6
	};

	private static GitHubService CreateGitHub(string? token)
	{
#if IOS
		// 用系统网络栈：走系统代理/VPN 隧道，TLS 用系统证书库
		return new GitHubService(token, restrictPublicSources: false,
			apiHandler: new NSUrlSessionHandler { AllowAutoRedirect = false },
			rawHandler: new NSUrlSessionHandler { AllowAutoRedirect = true });
#else
		return new GitHubService(token);
#endif
	}

	public static async Task<SearchOutcome> SearchAsync(string mode, Action<string> progress, CancellationToken ct)
	{
		var token = await AppSettings.GetTokenAsync();
		using var github = CreateGitHub(token);
		var queries = DiscoveryEngine.Queries(AppSettings.InactiveDays);
		var targetCount = AppSettings.RepoCount;

		// 1) 搜索仓库
		progress("正在搜索仓库…");
		var found = new List<GitHubRepo>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var failedSearches = 0;
		HttpStatusCode? lastStatus = null;

		void Collect(List<GitHubRepo> results)
		{
			foreach (var r in results)
			{
				if (found.Count >= targetCount) break;
				if (r.Fork || GitHubAnalyzer.IsStale(r)) continue;
				if (HistoryStore.IsExcluded(r.FullName)) continue;
				if (seen.Add(r.FullName)) found.Add(r);
			}
		}

		if (mode == "兼容")
		{
			foreach (var q in queries)
			{
				ct.ThrowIfCancellationRequested();
				if (found.Count >= targetCount) break;
				try { Collect(await github.SearchReposAsync(q, 30, ct)); }
				catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
				catch (HttpRequestException ex) { failedSearches++; lastStatus = ex.StatusCode; }
				catch (Exception ex) when (ex is JsonException or OperationCanceledException) { failedSearches++; }
				await Task.Delay(400, ct);
			}
		}
		else
		{
			var tasks = queries.Select(async q =>
			{
				try { return (Results: await github.SearchReposAsync(q, 30, ct), Status: (HttpStatusCode?)null); }
				catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
				catch (HttpRequestException ex) { return (Results: new List<GitHubRepo>(), Status: ex.StatusCode); }
				catch (Exception ex) when (ex is JsonException or OperationCanceledException)
				{ return (Results: new List<GitHubRepo>(), Status: (HttpStatusCode?)null); }
			}).ToList();
			foreach (var (results, status) in await Task.WhenAll(tasks))
			{
				if (results.Count == 0 && status != null) { failedSearches++; lastStatus = status; }
				Collect(results);
			}
		}

		if (found.Count == 0)
		{
			var error = failedSearches > 0
				? HumanError(lastStatus, token != null)
				: "这轮没找到新仓库：近几天搜过的都跳过了。可以去设置里清除搜索记录再搜。";
			return new SearchOutcome(new(), 0, failedSearches, 0, error);
		}

		// 2) 逐个分析（提交活跃度 + 订阅探测 + 评分都在 core 里）
		var candidates = found.Select(GitHubAnalyzer.ToRepoInfo).ToList();
		var library = new FeatureLibrary(Path.Combine(FileSystem.AppDataDirectory, "ProxyNodeHub"));
		using var limit = new SemaphoreSlim(ConcurrencyOf(mode));
		var done = 0;
		var failedRepos = 0;
		var analyzedNames = new List<string>();
		progress($"分析中 0/{candidates.Count}…");

		try
		{
			await Task.WhenAll(candidates.Select(async repo =>
			{
				await limit.WaitAsync(ct);
				try
				{
					var outcome = await DiscoveryEngine.AnalyzeAsync(github, repo, ct, null, library);
					if (!outcome.CommitsSucceeded || !outcome.SubscriptionsSucceeded)
						Interlocked.Increment(ref failedRepos);
					lock (analyzedNames) analyzedNames.Add(repo.FullName);
				}
				catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
				catch
				{
					Interlocked.Increment(ref failedRepos);
					lock (analyzedNames) analyzedNames.Add(repo.FullName);
				}
				finally
				{
					limit.Release();
					var d = Interlocked.Increment(ref done);
					progress($"分析中 {d}/{candidates.Count}…");
				}
			}));
		}
		finally
		{
			if (analyzedNames.Count > 0) HistoryStore.MarkSearched(analyzedNames);
		}

		// 3) 只留验证到节点的，按评分排
		foreach (var repo in candidates)
		{
			repo.Links = repo.Links
				.Where(l => l.IsAnalyzed && l.IsValid && l.NodeCount > 0)
				.OrderByDescending(l => l.NodeCount).ToList();
			repo.TotalNodes = GitHubAnalyzer.BestNodeCount(repo);
		}
		var repos = candidates.Where(r => r.TotalNodes > 0)
			.OrderByDescending(r => r.Score).ToList();

		if (repos.Count == 0)
			return new SearchOutcome(repos, candidates.Count, failedSearches, failedRepos,
				$"分析了 {candidates.Count} 个仓库，没验证到可用订阅。换个时间再搜，或去设置里清除搜索记录。");

		return new SearchOutcome(repos, candidates.Count, failedSearches, failedRepos, null);
	}

	// 合并所有结果的订阅：下载 → core 去重 → Base64
	public static async Task<(string Base64, int Unique, int Total, int Sources)> MergeAsync(
		List<RepoInfo> repos, Action<string> progress, CancellationToken ct)
	{
		var token = await AppSettings.GetTokenAsync();
		using var github = CreateGitHub(token);
		var urls = repos.SelectMany(r => r.Links).Select(l => l.Url)
			.Distinct(StringComparer.Ordinal).ToList();
		var contents = new List<string>();
		for (int i = 0; i < urls.Count; i++)
		{
			ct.ThrowIfCancellationRequested();
			progress($"下载订阅 {i + 1}/{urls.Count}…");
			var content = await github.GetUrlAsync(urls[i], ct);
			if (!string.IsNullOrEmpty(content)) contents.Add(content);
		}
		var (_, b64, total, unique) = NodeParser.MergeNodes(contents);
		if (unique == 0)
			throw new InvalidOperationException(
				"合并没成功：这些订阅多半是 Clash YAML 格式，合并只支持 URI/Base64。逐个点「复制订阅」导入也一样用。");
		return (b64, unique, total, urls.Count);
	}

	private static string HumanError(HttpStatusCode? status, bool hasToken) => status switch
	{
		HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests =>
			hasToken ? "GitHub 接口限额到了，等一会儿再搜。" : "GitHub 接口限额到了。去设置里填个 Token 能提高额度，或等一会儿再搜。",
		HttpStatusCode.Unauthorized => "Token 不对，GitHub 拒绝了。去设置里检查或清除 Token。",
		_ => "连不上 GitHub。检查网络，或先打开代理/VPN 再搜。"
	};
}
