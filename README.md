# NodeHub (iOS)

把 [wanvfx/ProxyNodeHub](https://github.com/wanvfx/ProxyNodeHub) 做成 iPhone 上自签自用的 App：
搜索 GitHub 上还在更新的免费节点仓库、按活跃度评分、收藏、复制单个或合并去重后的订阅链接，
再导入 sing-box Lite / 小火箭等客户端使用。

- 只找节点：没有连接功能、没有后台定时、不上架 App Store。
- 发现/评分/订阅探测/去重逻辑复用上游 `core/` 共享核心（MIT，见 `core/` 内许可证与署名），
  本仓库只新增 .NET MAUI iOS 界面层和宿主适配（沙盒目录、钥匙串存 Token、剪贴板）。
- Bundle ID `com.yxp.nodehub`，无 Network Extension、无 App Group、无 iCloud 权限。

## 构建未签名 IPA

GitHub Actions（macos-26 + Xcode 26.6 + .NET SDK 10.0.401 + MAUI workload 10.0.401）
在每次 push 到 `main` 时构建 `ios-arm64` 并把未签名 IPA 作为 artifact 上传。
下载后用自己的证书签名安装即可。

## 上游与许可

核心代码来自 wanvfx/ProxyNodeHub，MIT License，Copyright (c) 2026 Zoyaya。
上游版本与本地最小改动记录见 BUILD-NOTES（本地工作目录）。
