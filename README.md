# Ebbinghaus

个人使用、本地优先、支持多媒体知识卡片的 Windows 艾宾浩斯记忆学习应用。
.NET 10 + WinUI 3（Windows App SDK 2.7）+ EF Core + SQLite。

[![Ebbinghaus Liquid Glass 宣传预览](docs/images/promo-preview.webp)](docs/videos/ebbinghaus-promo.mp4)

> 点击预览图或查看 [1080p 60fps 完整宣传片（MP4）](docs/videos/ebbinghaus-promo.mp4)

## 功能

- **知识卡片**：文本 / 单词 / 问答 / 图片 / 混合五种形态，支持备注、自定义字段、标签、卡组与收藏；
- **多媒体**：图片导入到本地附件目录，数据库只存相对路径，备份时随库一起打包；
- **复习调度**：SM-2 变体（EaseFactor + 四档评分 + 10 分钟重学 + 间隔上限 365 天），
  算法说明见 `docs/REVIEW-ALGORITHM.md`；
- **今日复习**：到期队列按到期时间排序，新卡每轮最多混入 20 张，支持键盘 1/2/3/4 评分；
- **统计**：今日完成、连续天数、留存率、平均用时、近 14 天趋势、评分分布；
- **日历**：按月热力图展示每日复习量，5 档深浅；
- **设置**：主题、每日目标、每日新卡上限、启动进入复习、数据目录、备份与恢复；
- **备份**：导出 zip（数据库快照 + 附件 + manifest.json），恢复前自动生成快照。

## 视觉设计（Liquid Glass）

界面按 Apple Liquid Glass / macOS Tahoe 风格打造，业务层零改动：

- 三层结构：不透明纯色画布（浅色 `#E6E7EA` / 深色 `#1B1C1F`）→ 真折射液态玻璃交互层（`LiquidGlassBrush`，连续曲率超椭圆 `n = 2.8`）→ 中性灰内容层。
- 颜色、字号、容器、控件、导航、动效拆成 `Styles` 下 7 个资源词典，页面只使用白名单资源键（见 `Styles/DESIGN-SYSTEM.md`），全站文字与状态色满足 WCAG AA ≥ 4.5:1 对比度。
- 窗口自绘标题栏 + 悬浮玻璃导航（窄窗口自动收缩为图标条）+ 顶部居中小玻璃标题胶囊 + 边缘渐进高斯模糊。
- 运行时探测折射与系统透明/动效开关：不支持真折射、关闭系统透明效果或高对比度模式下自动退回亚克力/纯色兜底，远程会话自动关闭装饰动画。
- 细节与取舍见 `docs/DESIGN-LIQUID-GLASS.md`。

### 浅色模式

| 学习首页（浅色） | 今日复习（显示答案） | 学习日历 |
| --- | --- | --- |
| ![学习首页（浅色）](docs/images/home-light.png) | ![今日复习](docs/images/review-answer.png) | ![学习日历](docs/images/calendar.png) |

### 深色模式

| 学习首页（深色） | 我的知识库 | 设置 |
| --- | --- | --- |
| ![学习首页（深色）](docs/images/home-dark.png) | ![我的知识库](docs/images/library.png) | ![设置](docs/images/settings.png) |

## 开发环境

- Visual Studio 2026（或 .NET 10 SDK 10.0.100+ 命令行构建）
- .NET 10 SDK
- Windows 10 SDK 10.0.19041 或更新
- Windows App SDK 2.7
- Visual Studio 工作负载：使用 C# 的 Windows 应用程序开发 / WinUI 应用开发
## 打开与构建

```powershell
dotnet restore .\Ebbinghaus.sln
dotnet build .\Ebbinghaus.sln -c Debug -p:Platform=x64
dotnet test .\Ebbinghaus.sln -c Debug
```

在 Visual Studio 2026 中：打开 `Ebbinghaus.sln` → 设 `Ebbinghaus.App` 为启动项目 → 选 `x64` + `Debug` → F5。

> 只想跑逻辑与测试（不需要 WinUI 工作负载）：
> `dotnet test tests\Ebbinghaus.Domain.Tests`、`tests\Ebbinghaus.Application.Tests`、`tests\Ebbinghaus.Infrastructure.Tests`。

## 测试

| 项目 | 覆盖内容 |
| --- | --- |
| Ebbinghaus.Domain.Tests | SM-2 调度规则与边界、内容 JSON 编解码、标签规范化、统计纯函数（连续天数/留存率/分桶） |
| Ebbinghaus.Application.Tests | 卡片增删改查与软删除、搜索与标签、复习队列与评分落库、统计快照、卡组 |
| Ebbinghaus.Infrastructure.Tests | 真实 SQLite 建库与映射、仓储查询、附件存储路径穿越防护、设置 upsert、备份导出/恢复往返 |

## 目录结构

```text
src/
  Ebbinghaus.App/             WinUI 3：Views + ViewModels + Helpers
  Ebbinghaus.Domain/          实体、SM-2 调度、内容模型、统计纯函数
  Ebbinghaus.Application/     用例服务与抽象（仓储/存储/设置接口）
  Ebbinghaus.Infrastructure/  EF Core + SQLite、仓储、文件存储、备份、组合根
tests/
  Ebbinghaus.Domain.Tests/
  Ebbinghaus.Application.Tests/
  Ebbinghaus.Infrastructure.Tests/
docs/
  REVIEW-ALGORITHM.md         调度算法与调参说明
ARCHITECTURE.md               分层、数据模型、关键流程与设计决策
```
## 数据存储

- 数据目录：`%LOCALAPPDATA%\Ebbinghaus\`（MSIX 打包后为包的 LocalFolder）
- `ebbinghaus.db`：SQLite 主库
- `attachments\yyyy\MM\`：图片等附件本体
- `backups\`：自动/手动导出的 zip 快照
- 业务时间一律 UTC 存储（`DateTimeOffset`），展示时才转本地时区
- 卡片主键为 UUID，带软删除与 Version 字段，为将来云同步预留

## 备份与恢复

设置页 → 备份：导出 `ebbinghaus-backup-时间戳.zip`，内含
`ebbinghaus.db`（`VACUUM INTO` 一致性快照）+ `attachments/` + `manifest.json`（版本、时间、卡片数、附件数）。

恢复：选择 zip → 二次确认 → 自动生成当前数据快照 → 覆盖数据库与附件 → 提示重启生效。

## MSIX 发布（后续发布阶段）

当前项目已启用 MSIX 工具链并包含包清单。正式发布前仍需：

- 生成正式应用图标资源（当前 Assets 为占位图）；
- 设置真实 Publisher 身份；
- 选择 x64 / arm64 发布架构；
- 配置受信任的代码签名证书；
- 在干净 Windows 设备上验证安装、升级与卸载。

开发阶段可直接使用 Visual Studio 的 Package and Publish 工作流创建测试包。

## 已知限制

- 尚未接入云同步：UUID/UTC/Version/软删除已就位，但没有同步协议与冲突合并；
- 全文检索用 `SearchText` + `LIKE`，卡片量级很大时可平滑替换为 SQLite FTS5；
- 复习队列的新卡上限是代码常量（每轮 20 张），设置页里的是「每日新卡上限」的展示与持久化位；
- 图片以外的大型附件（音频/视频）尚未做缩略与流式播放。
## 发布到 GitHub

完整方案见 **`docs/PUBLISH-TO-GITHUB.md`**，摘要：

- **主推绿色版**：`dotnet publish -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true`，
  打 zip 直接挂 Release，用户解压双击即可，**不需要证书**（本机已实测可启动）；
- **MSIX 可选**：自签证书适合内测（用户需信任 `.cer`），对外正式分发建议 Azure Trusted Signing 或 Store；
- `Package.appxmanifest` 的 `Publisher` 必须与签名证书 Subject 逐字一致；
- 私钥（`*.pfx`）永不入库，只放 GitHub Secrets：`SIGNING_PFX_BASE64` / `SIGNING_PFX_PASSWORD`；
- 签名必须带时间戳：`signtool sign /fd SHA256 /td SHA256 /tr http://timestamp.digicert.com ...`。

仓库已内置两个 workflow：`ci.yml`（push/PR 构建+85 个测试）、
`release.yml`（打 `v*` tag → 自动出绿色版 zip + MSIX + appinstaller + Release）。

首次发版：

```powershell
git tag v1.0.0.4
git push origin v1.0.0.4
```