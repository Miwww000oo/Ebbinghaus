# 第二~四阶段交付说明

## 一、本次交付范围

在第一阶段骨架上补完「知识录入 → 复习调度 → 统计日历 → 备份恢复」四条主线，形成可编译、可运行、有测试的完整应用。

| 层 | 新增内容 |
| --- | --- |
| Domain | 实体（Deck / Attachment / ReviewLog / SettingEntry / ReviewCardStatus）、SM-2 变体调度器与参数对象、卡片内容模型与 JSON 编解码、标签规范化、统计纯函数 |
| Application | 仓储与服务抽象、服务实现（MemoryItem / Review / Statistics / Deck）、DTO 模型、SearchTextBuilder |
| Infrastructure | EF Core 映射与 DbContext、5 个仓储、LocalFileStorage、EfSettingStore + SettingsService、ZipBackupService、组合根 EbbinghausServices |
| App | 7 个页面 + 7 个 ViewModel + Helpers（转换器 / 主题 / 文本格式化 / 文件选择器 / 会话评分统计）、MainWindow 导航与初始化遮罩、主题持久化 |
| 测试 | 3 个测试项目，85 个用例 |
| 文档 | README、ARCHITECTURE、docs/REVIEW-ALGORITHM、本文件 |

## 二、验证结果

| 项目 | 命令 | 结果 |
| --- | --- | --- |
| 全解决方案构建 | `dotnet build Ebbinghaus.sln -c Debug` | 已成功生成，0 警告 0 错误（含 WinUI XAML 编译） |
| 领域层测试 | `dotnet test tests\Ebbinghaus.Domain.Tests` | 54 通过 / 0 失败 |
| 应用层测试 | `dotnet test tests\Ebbinghaus.Application.Tests` | 21 通过 / 0 失败 |
| 基础设施测试 | `dotnet test tests\Ebbinghaus.Infrastructure.Tests` | 10 通过 / 0 失败（真实 SQLite 建库、备份往返） |
| 产物 | `src\Ebbinghaus.App\bin\x64\Debug\` | 生成 Ebbinghaus.App.exe（MSIX 打包由 VS 完成） |

## 三、关键设计落地

1. **调度算法单点**：所有间隔计算只在 Sm2ReviewScheduler，UI 与服务层都不算间隔；
2. **UTC 一致性**：SQLite 对 DateTimeOffset 排序不可靠，Infrastructure 里加了 Unix 毫秒转换器，读写仍保留 UTC 语义；
3. **附件与数据库分离**：图片落 `attachments/yyyy/MM/`，库里只存相对路径，备份时一起打包；
4. **软删除 + UUID + Version**：为后续云同步预留，不需要改表；
5. **无 DI 容器**：组合根 `EbbinghausServices.Create()` 静态工厂，页面通过 `AppServices` 取服务，少一个包依赖、启动更轻。
## 四、还需要在真机 WinUI 环境确认的点

1. `Image Source` 绑的是绝对路径字符串，个别环境需要显式 `BitmapImage`（若图片空白，改 code-behind 赋值）；
2. 编辑页的 `Front/Back/Notes/TagsText` 是普通 CLR 属性，靠重新赋 DataContext 回显；若二次进入显示旧值，改为逐控件赋值；
3. 复习页键盘评分依赖根容器焦点，若按键无响应，在评分/显示答案后补一次 `Focus()`；
4. 设置页改主题后主窗口的 `_currentTheme` 字段未同步（顶栏按钮下一次点击可能切到同色），属外壳小瑕疵；
5. 包清单仍是占位 Publisher 与占位图标，正式发布前替换。

## 五、下一步建议（发布阶段）

1. 生成正式图标资源（MultiSize .png / .ico），替换 `Assets/` 占位图；
2. 设置真实 Publisher 身份与签名证书，配置 `Package.appxmanifest`；
3. 加 CI：`dotnet build` + `dotnet test`（Domain/Application/Infrastructure 三段可无 WinUI 依赖跑通）；
4. 加数据库迁移：当前用 `EnsureCreated`，正式发版前改用 EF Core Migrations 以支持升级；
5. 如需云同步，从 `MemoryItem.Version` + `DeletedAt` 的墓碑模型起步，做基于 UUID 的增量合并。
## 六、真机运行验证（1.0.0.3）

| 验证项 | 做法 | 结果 |
| --- | --- | --- |
| 打包 | `dotnet publish` + `GenerateAppxPackageOnBuild` → makeappx 出包 | 生成 Ebbinghaus_1.0.0.3_x64.msix，约 95 MB |
| 签名 | signtool + 自签代码签名证书（CN=Ebbinghaus） | `signtool verify /pa` 通过 |
| 安装 | `Add-AppxPackage`（需先信任证书） | 安装成功，状态 Ok，进入 WindowsApps |
| 启动 | 开始菜单 AUMID 启动 | 进程存活、窗口标题 Ebbinghaus、Responding=True |
| 首页 | 视觉检查 | 渐变欢迎卡、四指标、近 7 天趋势、快捷入口全部渲染 |
| 导航 | UI 自动化点「新建知识卡片」 | 正常跳转编辑页，类型下拉/正面/背面/备注/标签/配图全部就位 |
| 设置页 | 视觉检查 | 主题、每日目标、新卡上限、数据目录、备份区渲染正常 |
| 暗色主题 | 切换后检查 | 立即生效并写入 SettingEntries |
| 数据层 | 检查数据目录 | ebbinghaus.db + shm/wal 正常创建，WAL 随交互增长 |

### 真机跑出来的两个启动级缺陷（已修）

1. `MainWindow.xaml` 使用了 WinUI 2 时代的资源键 `AccentFillColorDefaultBrush`，WinUI 3 没有该键 →
   启动即 `XamlParseException`，改为品牌色 `#4456C7`。
2. `App.xaml` 的资源字典**没有合并 `XamlControlsResources`**，导致所有内置控件样式缺失
   （先报 Accent 键缺失，再报 `TabViewButtonBackground` 缺失）→ 在 `ThemeDictionaries` 前补上
   `<ResourceDictionary.MergedDictionaries><XamlControlsResources .../></ResourceDictionary.MergedDictionaries>`。

> 教训：这两个问题 XAML 编译期都不报错，只有真正启动才会暴露。后续改 XAML 必须在真机跑一次。

### 可复现的打包命令

```powershell
dotnet publish src\Ebbinghaus.App\Ebbinghaus.App.csproj -c Release -r win-x64 --self-contained true `
  -p:Platform=x64 -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false `
  -p:AppxBundle=Never -p:WindowsAppSDKSelfContained=true -o out\pkg
```

产物在 `src\Ebbinghaus.App\AppPackages\` 下，再用 signtool 签名即可侧载安装。