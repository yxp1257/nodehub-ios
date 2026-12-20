using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ProxyNodeHub;

[JsonSourceGenerationOptions(IncludeFields = true, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(GitHubRepo))]
[JsonSerializable(typeof(KnownRepoConfig))]
// iOS 宿主适配（本地最小改动）：提交列表改走源生成，避免反射式 JSON 被裁剪/AOT 影响
[JsonSerializable(typeof(List<GitHubCommit>))]
internal partial class CoreJsonContext : JsonSerializerContext;
