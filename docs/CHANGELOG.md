# 变更记录

## 未发布 — 2026-12-13

### 1.1.4.10 打包安装（19:15–19:22）

- `Package.appxmanifest` 版本 1.1.4.9 → **1.1.4.10**（同版本重建会被系统拒 `0x80073CFB`）。
- 按既有流程打出 94.6 MB 自包含 x64 MSIX，SHA256 + DigiCert 时间戳签名，
  `signtool verify /pa /v` 0 警告 0 错误；Windows PowerShell 5.1 下 `Add-AppxPackage -ForceUpdateFromAnyVersion` 安装成功。
- 安装后版本 1.1.4.10、`SignatureKind=Developer`、包家族仍为 `Ebbinghaus.App_ha36ckk5zm674`（数据目录不变）、状态 `Ok`；
  安装前后数据库哈希一致 `214EC8DCC4392AB58BF2B7FE0C15F1B2`，附件在位。
- 本版与 1.1.4.9 的唯一差别是启动耗时计时点（`App.xaml.cs` 累计计时，不改变启动行为）。
- 单元测试 96 个全绿（Domain 54 / Application 25 / Infrastructure 17）。

### 启动画面：「艾」字同心圆（16:34–16:50）

- `Controls/SplashView` 改为以自绘矢量艺术字「艾」为唯一视觉重心：字固定在圆心，
  外侧 255° 圆头弧线以 1400ms/圈匀速循环；中性轨道、应用名与状态文案保持静止。
- 「艾」与加载弧线共用品牌色和同一标称线宽，轨道线宽为弧线的 50%；标识直径随视口短边
  在 48–96px 间缩放，字形布局框固定为直径的 60%，圆环不遮挡笔画。
- 冷启动首帧显示静止标识，初始化排到首帧之后；加载时才出现弧线运动；失败态停止并隐藏弧线，
  同时显示错误文案与重试按钮；就绪时圆环从当前朝向停住，仍只做 ≤240ms 的减速淡出。
  系统关闭动画时保留静止弧线与加载文案。
- 主题色在 `ActualThemeChanged` 后再按落定画刷复核一次，避免深色画布短暂沿用浅色强调色；
  半透明主题色先与画布合成再计算对比度。浅 / 深默认色实测 4.70:1 / 8.08:1。
- 配置层拒绝全角、半角百分比与超过 16 个汉字当量的加载 / 失败文案；失败详情只写启动日志，不把
  原始异常拼进启动画面。初始化加重入保护，失败后重试不会并发启动两份初始化。
- 实测：1320×880 下圆环角度连续为 59.95° → 165.47° → 261.85° → 21.53°（循环后），
  「艾」中心坐标始终不变；640×520 下标识为 51px，无裁切。诊断代码验证后已删除。
- `docs/SPLASH-SPEC.md` 已同步「艾」字同心圆规则、验收项与四项已决事项；性能预算仍未设定。
- 版本升至 **1.1.4.7**，按当前源码打出 90.2 MB 自包含 MSIX，完成 SHA256 + DigiCert 时间戳签名并升级安装；
  安装前数据已备份，数据库哈希安装前后一致。

### 启动白屏根因修复（17:37–18:42）

- **1.1.4.8** 先按要求安装：独立启动窗口让「艾」字与圆环稳定上屏，原白屏消失；
  但已安装版本实测仍有约 3.5 秒黑底，composition 圆环会残留在主界面上，未作为最终版本。
- **1.1.4.9** 改为主界面延后创建：`MainWindow` 首帧只含 `SplashView`，原主界面拆为
  `Controls/MainShell`，在启动画面上屏后创建并初始化。
- `MainShell` 以 `Opacity=0.01` 挂到启动画面后方，强制合成器在遮罩下完成真实布局与绘制；
  页面、导航、标题与内容区就绪后恢复不透明，再淡出并移除启动画面。
- 圆环改由 composition 动画驱动，停止时显式隐藏视觉对象，不再残留到主界面。
- 已安装 1.1.4.9 的 30 秒启动录屏与切换段 20fps 逐帧检查：无白 / 灰 / 黑空白帧、无圆环残留；
  完整构建 0 警告 0 错误、94 测试通过，MSIX 签名校验 0 警告 0 错误，安装状态 `Ok`。
- 安装前备份 `out/backup-before-install-1.1.4.9/`；验证运行并正常关闭后，数据库哈希与备份一致。

### 复查清单的逐条修复（12:40–12:50）

按上一轮多轮复查列出的清单逐条修完，代码里不留下任何探针：

- **知识库筛选条再加一档三行布局**（`KNOWN-ISSUES.md` 第 7 条）：原来只有「一行 / 两行」，
  640px 窗口下第二行仍向右溢出 117px、「新建卡片」被挤出页面。现在拆成「搜索框」「下拉 + 开关」
  「操作按钮」三个独立容器，按实测宽度在三档之间切换。实测 1320 / 900 / 640 / 500 四档都不再溢出。
  （第一版把五个控件放进同一个 Grid 靠 `Grid.SetRow` 换行 —— Grid 的列宽是所有行共享的，
  换行不会让整块变窄，实测仍然溢出，必须拆容器。）
- **折线图裁剪按 compositor 身份重建**：`InsetClip` 只能挂在与它同一个 compositor 的视觉上，
  页面重入后 compositor 实例可能变化，跨 compositor 赋 `Clip` 会抛异常。现在记下创建时的 compositor，
  不一致就重建；`Unloaded` 时一并丢掉。
- **折线图高度 < 50 不再抛异常**：`_bottom = Math.Max(height - PadBottom, PadTop)`，
  原来 `_bottom < PadTop` 时 `Math.Clamp(point.Y, PadTop, _bottom)` 的 min > max 会抛 `ArgumentException`。
- **单数据点时折线图不再空白**：单点折线本身不画、面积也退化，整张图只剩圆点。现在补一条过该点的短横线。
- **`StopReveal` 停动画的同时把裁剪归零**：原来停在半路会留下一块被裁掉一半的图，
  而重建时数据若已清空就没人再把它展开。
- **`StartPops` 给缩放动画加了上限**：数据点超过 20 个时只淡入不缩放（每点 4 条动画会线性涨上去）。
  目前最多 14 个点（统计页固定近 14 天），所以行为不变。
- **`Motion` 的起点写入统一到引擎里**：原来只有 `EnterFrom` 先把基准值写成起点，
  `EnterFromRight` / `Pop` 没有；带延迟的轨道在延迟期间不生效，元素会先闪一帧完整状态。
  现在 `Play` 在 `Freeze` 之后统一写起点（必须排在 `Freeze` 之后：它读的是当前显示值）。
- **更正两处注释**：`Motion.cs` 与 `TrendLineChart.cs` 里「动交接视觉的 Offset / Scale / Opacity
  会被布局覆写，实测跑不完」的证据是无效的 —— UI 线程的 getter 本来就不反映合成器正在动画的值。
  仍然成立的硬事实只有两条：`"Translation"` 属性不存在；`GetElementVisual` 与
  `UIElement.Scale` / `CenterPoint` / `RenderTransform` 互斥。

### 帧时间实测与诊断开关

- 新增 `Helpers/FrameProbe.cs`：设 `EBBINGHAUS_PERF_LOG=1` 时把慢帧与每 5 秒的帧间隔分布写进
  `%LOCALAPPDATA%\Ebbinghaus\perf.log`，日志自己记录构建配置、开关、真折射状态、窗口尺寸与主题变化。
  默认不启用，不设环境变量时什么都不做。
- 新增 `Helpers/PerfSwitches.cs`：`EBBINGHAUS_NO_GLASS` / `NO_SHADOW` / `NO_EDGE_BLUR` / `NO_GLASS_BODY`、
  `EBBINGHAUS_WINDOW` / `EBBINGHAUS_WINDOW_ON` 六个诊断开关，默认全部不生效，用来把每帧成本按层分开量。
- 实测结论：**恒定 31ms 的帧间隔是显示通路的节奏，不是应用的成本**。逐层关掉（真折射 / 投影 / 边缘模糊 /
  整个玻璃机身）以及把窗口缩到 624×391，平均帧间隔都停在 31.4–31.5ms，进程 CPU 占用 0.2–0.4% 单核。
  这台机器的桌面只有一个 1920×1080 的显示区，且挂着四个虚拟显示器驱动（`KNOWN-ISSUES.md` 第 8 条）。
  应用侧真正量得到的尖峰只有两处：启动首帧 2.4–3.7s，以及 `SettleGlassAsync` 翻转主题时的 72–355ms。

### 日历格子对比度

- 日历格子的文字颜色改为按「这块格子合成后的实际底色」挑第一个 ≥ 4.5:1 的前景色：
  之前只在 code-behind 里取色，按 XAML 取值复核的脚本没覆盖到，40 组配对里有 10 组不达标
  （最低 2.31:1，出现在热力 2–4 档的次数文字上）。
- 「非本月」格不再整格 40% 不透明度（那时文字只剩 2.9–3.8:1）：
  改为热力填充与边框压到 45%，文字按合成底色挑可读色，退后的感觉来自颜色而不是整格变淡。
- 脚本复核：两个主题 × 5 档 × 今天 / 非今天 × 本月 / 非本月共 40 组全部 ≥ 4.5:1（最低 4.72:1）。
  颜色与挑选逻辑见 `.verify/calendar-contrast.py`。

### 布局

- 首页页脚文字的底部外边距由 6 改为 0：1320×880 窗口下首页内容原本刚好高出视口几个像素（`KNOWN-ISSUES.md` 第 6 条）。
- 知识库筛选条在窄窗口下折成两行（搜索框独占第一行，其余控件第二行），不再整行向右溢出
  （`KNOWN-ISSUES.md` 第 7 条）。切换条件按宽屏时实测的控件宽度算，不写死阈值。

### 动效：弹簧曲线（不是 composition 弹簧）

- 进场 / 弹出 / 导航胶囊滑动改用**弹簧曲线**：`Motion.SpringFrames` 把阻尼振荡的解析解按 8ms 采样成
  `DoubleAnimationUsingKeyFrames`，驱动对象仍是 XAML 的 `RenderTransform`（`TranslateTransform` / `ScaleTransform`）。
  进场用临界阻尼（不过冲），弹出与胶囊用欠阻尼（`DampingRatio 0.6`，约 9% 过冲）；退场与进度条铺开仍是缓动。
- **为什么不用 composition 的弹簧动画**（实测，WindowsAppSDK 2.2，写进 `Motion.cs` 注释以免再踩）：
  · `GetElementVisual` 返回 ContainerVisual，它上面**没有** `"Translation"` 可动画属性（UWP 时代要先
    `SetIsTranslationEnabled` 打开的那个属性，2.2 里开关已移除、属性也不再可用）；
  · `"Offset"` 能启动动画，但那是 XAML 布局写的那份，实测弹簧驱动后读回的仍是布局位置；
  · 变换入口互斥：对元素调用过 `GetElementVisual` 之后再写 `UIElement.Scale` / `CenterPoint` 会抛
    `UnauthorizedAccessException`；先设 `RenderTransform` 再写 `UIElement.Scale` 同样互斥。
- 用到的接口最低版本 10240（`DoubleAnimationUsingKeyFrames` / `LinearDoubleKeyFrame` / `KeyTime`），
  不引入任何高于 Win10 1903 的接口或行为。

### 启动与缩放尖峰

- 删除 `SettleGlassAsync`：它启动 5.5s 后故意翻转一次主题让玻璃重抓背景，实测那几帧 55–355ms。
  背景自第 12/14 轮起就是平涂纯色，主题又在面板创建之前就应用好了，画刷抓到的底色与真实背景一致，翻转没有意义。
- `LiquidGlassPanel` 的画刷重建从「每次 `SizeChanged` 都无条件重建」改成「启动后首次 / 尺寸变了 / 主题变了才重建」，
  并按面板序号把定时器错开 0–280ms —— 窗口缩放停下来时不再有 N 条着色器管线挤在同一帧。
- 实测：启动完成后超过 40ms 的帧由 4 个降到 2 个（主题翻转那两帧已消失），其余两帧在启动首帧与首次布局。

### 不变的部分

- Domain / Application / Infrastructure 零改动；单元测试 94 个全部通过（Domain 54 / Application 25 / Infrastructure 15）。
- 数据库结构、数据目录、备份格式、复习算法与快捷键行为均未改变。

## 未发布 — 2026-12-12

### 连续曲率圆角 + 按钮扫光

- 新增 `Controls/Squircle.cs` + `Controls/SquirclePath.cs`：角由超椭圆（n = 2.8、角占位 = 1.5 × 标称半径）描出，
  曲率从直边的 0 连续长到角尖再落回 0。面板的降级机身、折射圈、斜面光、色散、悬停边、顶部高光、指针光、描边
  与按钮的各装饰层全部改用它，着色器的 `ShapeRadius` / `ShapeRoundness` 取同一组参数，轮廓严丝合缝。
  `SquirclePath` 的 `MeasureOverride` 恒返回 0，装饰层不参与测量。
- 降级机身的软边折射圈由「四边条带 + 四角扇形」改为 8 圈与机身同形的描边，亮度曲线不变。
- 新增 `Controls/GlareSweep.cs`：按钮扫光改为逐帧平移渐变起止点（620ms、三次方 ease-out），
  指针移入即扫；系统关闭动画时不扫。
- 删除已无引用的 `LiquidButtonRimBrush`（按钮模板重写后已没有「内圈柔光」这一层）。
- 移除调试期往 `%TEMP%` 追加的轮廓诊断日志。

### 此前几轮（文档见 `docs/DESIGN-LIQUID-GLASS.md` §12–§17）

- 苹果式互动动效（`Helpers/Motion.cs`）：进场 / 铺开 / 弹出、数字滚动、列表过渡，统一受系统动画开关门控。
- 趋势图由柱状改为折线（`Controls/TrendLineChart`）：Catmull-Rom 样条 + 面积渐变 + 画线动画。
- 真折射玻璃：机身上换 NuGet `LiquidGlassWinUI` 的 `LiquidGlassBrush`（`Helpers/GlassSupport.cs` 探测，
  不通过退回 Acrylic 机身 + 装饰层），随后统一成无色透明、整屏可折射。
- 背景由柔光改为六团色块 + 两道斜向光带，让玻璃有东西可折射。
- 内容上、下两条边的渐进模糊（`Controls/ScrollEdgeBlur.cs`）：Win2D 高斯模糊 + 渐变遮罩，三层半径叠出空间渐变；
  合成层建不起来时退回 24 条等高亚克力。

### 不变的部分

- Domain / Application / Infrastructure 零改动；单元测试 94 个全部通过（Domain 54 / Application 25 / Infrastructure 15）。
- 数据库结构、数据目录、备份格式、复习算法与快捷键行为均未改变。

## 未发布 — 2026-12-10

### 液态玻璃（Windows 10 / 11 同一条渲染路径）

- 新增 `Controls/LiquidGlassPanel.cs`：模板化 `ContentControl`，纯 XAML 画刷叠出液态玻璃 —— Acrylic 机身、纵深渐变、
  软边折射圈（四边条带 + 四角扇形）、定向斜面光、棱镜色散、悬停提亮、顶部高光、指针跟随光；
  投影用 `SpriteVisual.Shadow` + `Compositor.CreateDropShadow()`。不引入 Win2D、原生着色器或新依赖。
- `Styles/Materials.xaml` 重写 `LiquidGlassPanelTemplate`；`GlassPanelStyle` / `GlassCardStyle` / `GlassToolbarStyle` /
  `GlassTileStyle` 的 TargetType 由 `Border` 改为 `glass:LiquidGlassPanel`，24 个玻璃容器只换标签，
  `x:Name`、绑定路径与事件名全部不变。
- 导航选中态改为在条目之间滑动的玻璃胶囊（`NavCapsuleStyle` + `MainWindow.SyncCapsule` / `MoveCapsuleTo`），
  导航项本身不再画选中态。
- `GlassButtonTemplate` 增加内圈柔光、棱镜、悬停扫光与按下回弹。
- 键盘焦点框改用强调色（覆盖 `SystemControlFocusVisual*` + 导航样式显式设置），启动时不再出现突兀的黑框。
- 降级门控：透明效果关闭 / 高对比度 → 指针光完全关闭；系统动画关闭 → 指针光改为瞬时点亮（不做淡入）。
- 实测：Windows 10 22H2（19045）自包含发布，浅色 / 深色、首页 / 今日复习 / 知识库 / 日历 / 设置、
  1320×880 与 900×800 窄窗口导航收缩。

### 修复

- 按钮模板的扫光层写死 `Width="150"` 并参与布局测量，曾把所有玻璃按钮的最小宽度撑到 150px，
  知识库工具栏的搜索框因此被挤到只剩 50px；改为放进 `Canvas` 后恢复基线宽度。

### 不变的部分

- Domain / Application / Infrastructure 零改动；单元测试 86 个全部通过（Domain 54 / Application 21 / Infrastructure 11）。
- 数据库结构、数据目录、备份格式、复习算法与快捷键行为均未改变。

## 1.1.0.0 — 2025-12-09

### 视觉重做（Liquid Glass / macOS Tahoe）

- 新增 `Styles/` 资源层：Colors、Accent、Typography、Materials、Controls、Navigation、Animations。
- 新增 `Helpers/MaterialHelper.cs`（Mica → Desktop Acrylic → 渐变的三级降级）与 `Helpers/SystemProbe.cs`（远程会话 / 节电模式探测）。
- 主窗口改为自绘标题栏：36px 拖动条 + 212px 悬浮玻璃导航（<1000px 自动收缩）+ 顶部玻璃工具栏。
- 七个页面全部重写布局：首页、今日复习、知识库、编辑器、统计、日历、设置。
- 日历格子改为跟随主题的 accent 透明度分档，去掉硬编码色值。
- 强调色统一由 `Styles/Accent.xaml` 覆盖，主行动按钮不再依赖系统主题色。

### 不变的部分

- Domain / Application / Infrastructure 零改动，85 个单元测试全部通过。
- 数据库结构、数据目录、备份格式、复习算法与快捷键行为均未改变。

## 1.0.0.3

- 首个可安装版本：七页面向导、SQLite 存储、附件、备份恢复、MSIX 打包与 CI 发布流程。

