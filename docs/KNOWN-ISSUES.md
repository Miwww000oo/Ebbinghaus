# 已知问题

> 记录于 1.1.3.0，1.1.4.1 修订，12-13 复核并处理第 6–8 条。条目编号保持稳定（别的文档按编号引用），作废的不删、只标作废。

## 1. 首页「今日待复习」可能虚高（已修）

**现象**：知识总量 0 时首页仍显示「今日待复习 1」，点进去复习队列为空。

**根因**：`src/Ebbinghaus.Infrastructure/Repositories/ReviewStateRepository.cs` 的
`CountDueAsync` 只按 `NextReviewAt <= until` 计数，没有校验对应卡片是否还存在：

```csharp
db.ReviewStates.CountAsync(x => x.NextReviewAt <= until, ct);
```

卡片被删除后复习状态记录残留 → 首页数字虚高；复习队列走了 join，所以是准的。

**已修**：
1. `CountDueAsync` / `GetDueAsync` / `CountNewAsync` / `CountNewDueAsync` 全部 join `MemoryItems` 过滤软删卡片；
2. `StatisticsService.DueToday` 改为复用 `ReviewService.CountDueAsync()`，与 `GetQueueAsync()` 同源；
3. 新增不变式测试：`DueTodayInvariantTests`（软删过滤）、`ReviewServiceTests.CountDueAsync_与队列长度一致`。

**验收标准**：首页待复习数 == 复习页队列长度；删卡后数字立刻减少。

## 2. LiquidGlassBrush 已接入（历史条目，原「技术门槛」已解除）

`luckyelysia/LiquidGlassWinUI` 提供真正的折射/色散/菲涅耳材质的 `XamlCompositionBrushBase`。
早期判断是「`TargetPlatformMinVersion` 要 10.0.22621.0（Win11 22H2）+ 依赖 Win2D 1.4.0，
本项目最低支持 Win10 1809，直接引用会抬高最低系统要求」——**这个结论已不成立**：
包本身是按 `TargetPlatformMinVersion` 声明的，而 `Directory.Packages.props` 里的 `LiquidGlassWinUI 1.0.3`
与 `Microsoft.Graphics.Win2D 1.4.0` 在本项目 `TargetPlatformMinVersion = 10.0.17763.0` 下可以正常还原与编译。

**现状（第六轮起）**：直接 `PackageReference` 引入 NuGet 包，机身上换 `LiquidGlassBrush` 真折射画刷
（见 `DESIGN-LIQUID-GLASS.md` §14–§15）。`Helpers/GlassSupport.cs` 启动时探测一次
（x64 进程 + 透明效果开启 + 非高对比度 + 非远程会话），不通过就退回 Acrylic 机身 + 装饰层，
所以 Win10 1809 仍然可用。`vendor/LiquidGlassWinUI/` 里的源码副本**不参与编译**，仅作参考。

**仍然存在的风险**：原生运行时靠 IAT Hook 装载，hook 装不上时画刷会退化成**纯红矩形**，
所以必须先探测再使用（探测不通过就完全不碰它）。Win11 实机仍无验证。

## 3. 外部 skill 为空占位（已作废）

`.claude/` 目录已不存在，无需处理。

## 4. Mica 分支未实机验证（已作废）

第二十轮已停掉系统材质（`MaterialHelper.Apply` 不再安装 Acrylic / Mica，窗口背景两个主题都是不透明纯色画布），
Mica 分支的代码已删除，不再有「未验证的分支」。

## 5. 指针跟随光无法在本机端到端演示（已作废）

第十六轮「取消全部悬停动画」时已把指针跟随光整层删除（`LiquidGlassPanel` 的 `LightRadius` / `LightStrength` /
`IsLightEnabled` 与模板里的 `LightLayer` 一并删掉），现在没有这个效果，自然也不需要验证。

## 6. 首页内容在 873px 高的窗口下略高于视口（已修，12-13 两轮）

**现象**：1320×880 窗口（可见区域 1306×873）下，首页 ScrollViewer 在交互后会出现滚动条。

**根因**：`DashboardPage` 的 ScrollViewer 内边距加上内容高度，刚好超出视口几个像素。
已排除是玻璃面板模板撑高所致（像素比对显示卡片上下边缘与改动前完全一致）。

**已改（12-13 第一轮）**：首页页脚那行文字的底部外边距由 `0,2,0,6` 改为 `0,2,0,0`，收掉 6px。

**实测确认（12-13 第一轮）**：1320×880 窗口下首页 ScrollViewer 的 `ScrollableHeight = 0`、
`ComputedVerticalScrollBarVisibility = Collapsed` —— 不再出现纵向滚动条。
1200×800 窗口下可滚 86px，那是正常的响应式滚动，不是这条问题。

**12-13 录屏复查：上一轮的结论依赖数据量，不成立**。那次实测用的是 bin 里只有 apple / 212 两张测试卡的数据，
「最近添加」只有 2 行，右栏比左栏矮，页面高度由左栏决定。装成 MSIX 后是 8 张真实卡片，
`Take = 5` 时右栏 5 行（每行实测 60px）底边 ≈914px，左栏图表固定 180px、底边 ≈840px，
整页高出视口约 74px —— 右侧滚动条回来（x=1301–1302，滑块 y 108–769），页脚文字整条看不见。

**已改（12-13 第二轮）**：`DashboardViewModel.LoadRecentAsync` 的 `Take` 由 5 改为 3。
3 行时右栏 ≈794px 低于左栏，页面高度回到左栏决定的值（与第一轮验证过的高度一致）；
4 行会再高出约 14px，所以 3 是当前窗口尺寸下的上限。

**已改（12-15 第三轮）**：问候语「今天有 N 张卡片等你复习…」原先在 `MaxWidth="640"` 下刚好一行（实测 639px），
两位数时会折成两行、Hero 面板高 40px 导致溢出。现将 `DashboardPage.xaml` 问候语的 `MaxWidth` 由 `640` 放宽至 `720`
（1320×880 默认窗口下 Hero 左列实际可用约 682px，2–3 位数待复习数均可单行显示；更窄窗口仍正常折行）。

## 7. 窄窗口下知识库筛选条溢出（已修）

**原现象**：筛选条是一行 `* + Auto×5`，窗口收到 900px 时五个 Auto 列合计约 494px + 5 个 12px 间距，
留给搜索框的只剩 178px，低于它的 `MinWidth="200"` → 整行向右溢出，「新建卡片」被挤出页面右边缘。

**已修（12-13，两轮）**：`LibraryPage` 的筛选条拆成「搜索框」「下拉 + 开关」「操作按钮」三个容器，
由 `OnFilterSizeChanged` 按实测宽度在**三档**之间切换：

| 档位 | 布局 | 需要宽度 |
| --- | --- | --- |
| 一行 | 搜索 + 下拉开关 + 操作按钮并排 | 204 + 下拉开关 + 操作按钮 + 24 |
| 两行 | 搜索独占第一行，下拉开关与操作按钮并排在第二行 | max(204, 下拉开关) + 操作按钮 + 24 |
| 三行 | 搜索 / 下拉开关 / 操作按钮各占一行 | max(204, 下拉开关, 操作按钮) |

判断用的不是写死阈值，而是**实测的两段宽度**（两个容器都钉了 `HorizontalAlignment="Left"`，
量到的永远是内容宽而不是整行宽）。

**踩过的坑**：第一版把五个控件放进同一个 Grid、靠 `Grid.SetRow` 换行 —— **Grid 的列宽是所有行共享的**，
把控件挪到第二行并不会让整块变窄，实测 640px 下仍然溢出 117px。必须拆成两个独立容器。

**实测（12-13 12:43）**：1320px → 一行；900px → 两行；640px → 三行；500px → 三行。
四档下「新建卡片」右边缘都落在筛选条宽度之内，`startup-error.log` 无新增。

**仍会溢出的下限**：窗口窄于约 496px 时第二行（下拉 + 开关，实测 320px）会超出可用宽度几个像素。
那种宽度下卡片列表本身也已经被裁，不再单独处理。

## 8. 恒定 31ms 帧间隔：是显示通路的节奏，不是应用的成本（已实测排除）

**现象**：`EBBINGHAUS_PERF_LOG=1` 实测，空闲时每帧间隔恒定 31–32ms（160 帧 / 5 秒 = 32fps），
`countup` / `press` / `enter` / `theme` 全部同价。

**结论：不是应用渲染慢。** 12-13 用同一份自包含 Release 构建逐层关掉再测，帧间隔**纹丝不动**：

| 配置 | 平均帧间隔 |
| --- | --- |
| 全部开启（基线） | 31.48 ms |
| 无真折射（退回亚克力机身） | 31.40 ms |
| 无投影 | 31.40 ms |
| 无边缘模糊 | 31.44 ms |
| **无玻璃机身**（面板只剩描边，没有任何读背景的画刷） | 31.48 ms |
| **窗口缩到 624×391**（像素少 4.4 倍） | 31.44 ms |

进程 CPU 占用 0.2–0.4% 单核（探针开 / 关都一样）。帧间隔与内容、窗口大小都无关，
说明它由**显示通路**决定：这台机器的桌面只有一个 1920×1080 的显示区，
且挂着向日葵 / ToDesk / AnyViewer / MuMu 四个虚拟显示器驱动（当前显示模式由虚拟屏给出，节奏约 32Hz）。

**注意探针量的是什么**：`FrameProbe` 量的是**帧间隔**（节奏），不是**渲染成本**。
通路给 32Hz 时，应用每帧花 1ms 还是 30ms 看起来都一样 —— 所以它只能证明「应用没有掉出通路的节奏」，
不能给出余量。要量余量得上 GPU 计时，或换一块高刷新率屏。

**应用侧真正量得到的尖峰（已处理）**：

- 启动后 5.5s `SettleGlassAsync` 故意翻转一次主题让玻璃重抓背景 → 那几帧 72–355ms。
  **已删**：背景在第 12/14 轮起就是平涂纯色，主题又在面板创建之前就应用好了，
  画刷抓到的「窗口底色」与真实背景是同一个颜色，翻转没有意义。
- 每次 `SizeChanged` 都无条件重建画刷（一条着色器管线），窗口缩放停下来时 N 个面板挤在同一帧重建。
  **已改**：只在「启动后首次 / 尺寸变了 / 主题变了」时重建，并按面板序号把定时器错开 0–280ms。

**验收标准**：重新跑一次 `EBBINGHAUS_PERF_LOG=1`，启动 5 秒之后不应再出现 72ms 以上的帧；
缩放窗口时不再出现单帧几百毫秒的尖峰。

**诊断开关**（`Helpers/PerfSwitches.cs`，默认全部不生效）：`EBBINGHAUS_NO_GLASS` / `NO_SHADOW` /
`NO_EDGE_BLUR` / `NO_GLASS_BODY`、`EBBINGHAUS_WINDOW=宽x高`、`EBBINGHAUS_WINDOW_ON=largest`。

## 9. 启动白屏 / 黑屏（1.1.4.9 已修）

**原现象（1.1.4.7）**：窗口淡入后客户区纯白约 3 秒，随后直接进入主界面；
启动画面元素状态正确（`Visible`、`Opacity=1`、已完成布局），但没有实际上屏。

**根因**：旧 `MainWindow` 在启动画面首帧之前就创建整棵主界面视觉树，导航、标题胶囊与边缘模糊等玻璃层
一起阻塞首帧合成。后续把启动画面放进第二个窗口或叠在主窗口上时，Windows 又会把被完全遮挡的
主界面延后合成，导致切换后出现黑 / 灰底；composition 圆环还可能在父元素折叠后残留。

**最终修复（1.1.4.9）**：

1. `MainWindow` 变成轻量窗口，首帧视觉树只有 `SplashView`；
2. 主界面拆成 `Controls/MainShell`，在「艾」字上屏后才创建并初始化；
3. `MainShell` 以 `Opacity=0.01` 挂到启动画面后方，强制合成器在遮罩下完成真实布局与绘制；
4. 页面、导航、标题与内容区都完成实际布局后恢复 `Opacity=1`，再淡出并移除启动画面；
5. 圆环由 composition 动画驱动，停止时显式 `IsVisible=false`，不再残留到主界面。

**验收（已安装 1.1.4.9）**：

- 30 秒实际启动录屏：启动画面持续显示到主界面绘制完成，随后直接进入主界面；
- 切换前后 20fps 逐帧检查：没有白、灰、黑空白帧，主界面没有圆环残留；
- 完整构建 0 警告 0 错误，94 个测试通过；
- MSIX 签名校验 0 警告 0 错误，安装状态 `Ok`；
- 安装前备份数据库，验证运行并正常关闭后哈希与备份一致。

证据：`out/verify/installed-1149-startup.mp4`、`out/verify/installed-1149-transition.png`。

