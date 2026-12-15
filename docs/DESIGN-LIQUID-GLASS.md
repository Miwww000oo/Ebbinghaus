# Liquid Glass 视觉改造说明

> 目标：让 Ebbinghaus 在 Windows 11 上接近 macOS Tahoe 的精致质感，同时保留 Windows 10 降级路径、
> 原有业务逻辑与数据安全。**业务层（Domain / Application / Infrastructure）没有改动一行。**

> **材质原则以第 19 节为准**：玻璃只给可点的东西，内容层是近实心。第 15 节「整屏玻璃」的结论已作废。
> **背景以第 20、22 节为准**：浅色是浅灰画布、深色是深灰画布，都不用极端值。第 16 节「色块与光带」的结论已作废。

## 1. 三层结构

| 层 | 承载内容 | 实现 |
| --- | --- | --- |
| 背景层 | 窗口底色 + 环境光 | `Window.SystemBackdrop` = Mica（Win11）/ Desktop Acrylic / XAML 渐变兜底 |
| 玻璃交互层 | 悬浮导航、顶部工具栏、评分条、弹层 | `LiquidGlassPanel`（`AcrylicBrush` 机身 + 软边折射圈 + 斜面光 + 色散 + 指针光，见第 11 节） |
| 内容层 | 卡片正文、列表、图表、表单 | 近实心 `ContentSurfaceBrush`（`ContentCardStyle` / `InsetCardStyle`） |

设计原则：**玻璃负责交互，内容负责阅读，背景负责氛围**。
内容区不做整块透明玻璃——正文永远落在不透明的内容层上，保证任何壁纸与材质组合下都可读。

## 2. 材质与降级

`Helpers/MaterialHelper.cs` 在窗口加载时按能力链自动选择，任何一步失败都不会影响可用性：

1. `MicaController.IsSupported()` → `MicaBackdrop`（Win11 22000+）
2. `DesktopAcrylicController.IsSupported()` → `DesktopAcrylicBackdrop`
3. 都不支持 → 无系统材质，XAML 的 `CanvasFallbackBrush` 渐变铺满

同时 `Helpers/SystemProbe.cs` 探测远程会话与节电模式，命中时关闭装饰性动画。
背景层不透明度随材质档次自适应（Mica 0.9 / Acrylic 0.88 / 兜底 1.0），保证对比度。

WinUI 3 没有 Apple 的 `glassEffect` API，因此"液态玻璃"由三件事合成：
系统材质打底 + 半透明填充 + 顶部亮、底部带灰的 1px 描边（`GlassStrokeBrush`）。

## 3. 资源词典

```
Ebbinghaus.App/Styles/
├── Colors.xaml       画笔：氛围光、玻璃填充、内容底、文字、评级四色（Light / Dark 两套）
├── Accent.xaml       覆盖系统 AccentFill* ，让主行动色固定为品牌靛蓝
├── Typography.xaml   字号阶梯与兼容别名
├── Materials.xaml    容器：LiquidGlassPanelTemplate + GlassPanel / GlassCard / GlassToolbar / GlassTile（玻璃）
│                     与 ContentCard / InsetCard / GlassChip（内容，仍为 Border）
├── Controls.xaml     按钮、输入框、下拉、细进度条、Chip 文字
├── Navigation.xaml   导航项模板（RadioButton 自绘：hover / pressed）+ 选中胶囊 NavCapsuleStyle
└── Animations.xaml   主题过渡、动效时长常量
```

`DESIGN-SYSTEM.md` 是资源键的白名单，页面只允许使用白名单里的键，避免六个页面各写一套玻璃。

## 4. 配色

浅色（明亮、通透、柔和）：雾白底 `#F9FAFF → #E2E6F5`，环境光蓝 `#7FA6FF` / 紫 `#B79BFF` / 暖 `#FFD2BC`，
玻璃 tint `#F4F7FF`、强调色 `#4B62E8`。

深色（深邃、晶莹、有层次）：深空底 `#0A0C11 → #13121E`，环境光蓝紫 `#3D5BFF` / `#7B4DFF`，
玻璃 tint `#1B2029`、强调色 `#7C8CFF`。

评级四色：忘记 `#CD6559`、困难 `#BF8A33`、记住 `#3B9A73`、简单 `#4B62E8`（深色各自提亮），
每色都配一个 soft 变体用于底衬。
## 5. 窗口骨架

- `ExtendsContentIntoTitleBar = true`，顶部 36px 为拖动区（`DragStrip`），右侧预留 152px 给系统胶囊按钮，
  按钮底色透明、前景色随主题切换（`MaterialHelper.ApplyTitleBar`）。
- 左侧 212px 悬浮玻璃导航：品牌区 + 「学习 / 回顾」两组导航 + 底部设置、主题按钮、当前材质标记。
- 顶部只放一颗居中的小玻璃胶囊（`TitleCapsuleStyle`）：按标题文字收宽，两端按短边一半收圆，
  跨工具栏行的两列居中，所以「添加知识」显不显示它都不偏。全局主行动（添加知识）是右侧一颗独立的悬浮按钮，
  不在标题胶囊里；按钮隐藏的页面（知识库 / 今日复习 / 设置 / 编辑器）胶囊照样居中。
- 窗口宽度 < 1000px 时导航自动收缩为 76px 图标条，标签隐藏。

## 6. 页面改造要点

| 页面 | 关键变化 |
| --- | --- |
| 学习首页 | 去掉大渐变大横幅；欢迎文字 + 右侧"今日待复习"玻璃焦点卡；三张轻量指标；概览折线图；快速开始玻璃卡；最近添加列表 |
| 今日复习 | 大卡居中（正文 30px）；空格/1-4 快捷键不变；答案区 `EntranceThemeTransition` 展开；评分条悬浮在底部，四档配色 |
| 我的知识库 | 三栏（分类 / 列表 / 概览）；顶部悬浮搜索筛选条；卡片行用内嵌内容底而非每行玻璃 |
| 新建 / 编辑知识 | 顶部工具条（取消 / 保存）+ 左编辑区（正面/背面/备注/标签/附件）+ 右实时预览 |
| 学习统计 | 4 张指标卡 + 连续学习双栏 + 14 天折线图 + 评级分布条 + 指标说明 |
| 学习日历 | 月份工具栏 + 热力格子。**格子由 code-behind 生成，颜色改为跟随主题的 accent 透明度分档**，今天有描边与浅底，其余保持透明 |
| 设置 | macOS 式分组卡片 + 行：外观 / 学习与复习 / 数据存储 / 备份与恢复 / 关于 |

## 7. 兼容与回归

- 只改 `Ebbinghaus.App`（XAML、Views 的 code-behind、Helpers、Styles）；Domain / Application / Infrastructure 零改动。
- 导航由 `NavigationView` 换为自绘 `RadioButton` 组（`GroupName="Nav"`），路由表与 `UpdateChrome` 逻辑保留。
- 所有 `x:Name`、绑定路径、事件处理器与 ViewModel 保持不变，因此 94 个单元测试仍全部通过。
- 已验证：Windows 10 22H2（19045）浅色 / 深色、窗口收缩、日历与统计在两种主题下的对比度；
  Win11 与 Mica 分支无实机验证（见 `KNOWN-ISSUES.md` 第 4 条）。

## 8. 已知取舍

- 卡片阴影使用 `ThemeShadow`：`Translation` 不是依赖属性，无法在 `Style` 里统一设置 Z 轴，因此阴影较克制。
- 日历格子的悬停反馈未做，避免 42 个格子各自带 hover 造成视觉噪声。
- 设置页「打开目录」目前复用「复制路径」按钮，因为 ViewModel 没有打开资源管理器的事件（不新增业务接口）。
## 9. 第二轮打磨（对照 macOS Tahoe 参考图）

- **背景更饱和**：浅色 `#E9EFFF → #DFE4FA → #EFE3FF`，深色 `#0A0D15 → #111024 → #190F2B`；系统材质层不透明度降到 0.9，让环境色透出来。
- **玻璃更透**：Acrylic tint 由 0.55 降到 0.30（浅）/ 0.42（深），新增 `GlassSheenBrush` 顶部高光渐变。
- **悬浮感**：导航面板与顶部工具栏各加一层顶部高光覆盖（`CornerRadius="27,27,0,0"`），右上角 1px 亮边更明显。
- **指标卡不再是白色矩形**：新增 `GlassTileStyle`（半透明 + 渐变描边），首页与统计页的指标块、图表容器、快速开始卡全部换成它。
- **按钮有了液态光泽与按压反馈**：`GlassButtonTemplate` 自绘模板 = 填充 + 顶部高光 + hover 白色 14% + 按下黑色 10% + 0.97 缩放，五个按钮样式共用。
- **图表**：柱槽改为 `AccentSoftBrush` + 1px 亮边，柱体 `AccentBrush`，空数据不再出现细线噪声。
- **主行动色**：改用 `AccentButtonBackground`（浅 `#4B62E8` / 深 `#4A58D8`），深色下白字对比更好。
- **内容区克制**：知识库列表、编辑器表单、设置行仍用近实心 `ContentCardStyle`，保证长时间阅读不累眼。


## 10. 第三轮：材质与兼容（1.1.2）

### 材质优先级（取代第 2 节的旧顺序）

> **1.1.2 起顺序调整**：优先 `DesktopAcrylicBackdrop`（窗口级玻璃，能模糊**桌面**，Win10 1809+ 可用），
> 其次 `MicaBackdrop`（Win11 增强），最后不透明兜底。
> 系统关闭「透明效果」或开启高对比度时，直接跳到不透明兜底。

区分两件事：`DesktopAcrylicBackdrop` 模糊的是窗口后面的桌面；`AcrylicBrush` 只模糊应用窗口内部的内容。
两者组合使用：窗口级玻璃负责氛围，应用内 Acrylic 负责导航/工具栏的层次。

### 主题变化不再只在启动时判断

- `RootGrid.ActualThemeChanged` 订阅后重算标题栏胶囊按钮配色与材质标记；
- `RequestedTheme="Default"` 时用户改系统主题，窗口会立刻跟着变；
- 三个用户选项（跟随系统 / 浅色 / 深色）循环切换并写回设置。

### 四级兼容保护

| 情况 | 处理 |
| --- | --- |
| 支持 Desktop Acrylic | 窗口级玻璃（`BackdropTintOpacity = 0.55`）|
| 不支持 Desktop Acrylic | 退 Mica（0.62），再退不透明（1.0）|
| 应用内模糊不可用 | AcrylicBrush 自带 `FallbackColor` 半透明纯色 |
| 关闭「透明效果」/ 高对比度 | `SystemProbe.IsTransparencyEnabled()` 判否 → 完全不透明 |
| 关闭系统动画 / 远程会话 | `IsAnimationEnabled()` 判否 → 停用指针高光等装饰效果 |

### 不制造持续开销

- 背景只有静态渐变与静态径向光，没有常驻动画；
- **指针跟随高光**由 `LiquidGlassPanel` 统一提供（鼠标离开即归零），材质不可用时自动禁用；
- 卡片切换与答案展开都是一次性 `EntranceThemeTransition`，由用户操作触发；
- 内容列表（知识库行、设置行）用近实心材质，不叠加第二层模糊。

### 自检途径

> 注：左下角材质标记在当前源码里已经不存在（导航页脚只剩主题按钮），这条自检途径已失效；
> 需要诊断时直接读 `MaterialHelper.BuildDiagnostics()` 的返回值。

## 11. 第四轮：Win10 可用的液态玻璃（纯 XAML）

### 为什么不用 vendor 的原生着色器库

> **已作废**：第 14 节起改用 NuGet 的 `LiquidGlassWinUI` 真折射画刷，本小节描述的「不可用」结论不再成立。
> 保留原文是为了说明当初为什么先用纯 XAML 装饰层搭出第 11 节这套降级路径——它现在仍是折射不可用时的兜底。

`vendor/LiquidGlassWinUI`（HLSL + DWM IAT Hook）在这台机器上不可用：`TargetPlatformMinVersion` 要求 Win11 22H2（22621）、
依赖 Windows App SDK 2.2.0（项目用 2.7.0，Hook 会失败并退化成纯红填充）、压缩包内缺 `CustomEffectRuntimeNative.dll`、且只有 x64。
因此改为纯 XAML 画刷 + 合成动画，Win10 / Win11 走同一条渲染路径，不引入 Win2D、原生着色器或新依赖。

### LiquidGlassPanel 的层（自下而上）

1. 机身：`AcrylicBrush`（`GlassFillBrush`，自带 `FallbackColor`）
2. 纵深：`LiquidDepthBrush`（顶部略亮、底部略沉）
3. 软边折射圈：四边条带（`LiquidRimTop/Bottom/Left/RightBrush`）+ 四角扇形 `Path`（`LiquidRimCorner*Brush`，
   径向渐变圆心落在圆角圆心）；条带宽度恒为圆角半径的一半，条带与扇形在交界处亮度连续
4. 定向斜面光：`LiquidBevelBrush`（左上受光、右下背光）
5. 棱镜色散：`LiquidPrismBrush`（受光侧偏青、背光侧偏品红，整体减半）
6. 悬停提亮：`LiquidHoverRimBrush`（2px，悬停时淡入）
7. 顶部高光 `GlassSheenBrush` + 指针跟随光（放在 `Canvas` 里、由代码定尺寸，不影响容器大小）
8. 内容

圆角由模板根 `Root` 统一裁剪，所有装饰层 `IsHitTestVisible="False"`。
投影用 `SpriteVisual.Shadow` + `Compositor.CreateDropShadow()`（浅色 `#2B3A6B` 0.3 / 深色纯黑 0.55，
`SourcePolicy = InheritFromVisualContent`）。

### 指针跟随光

两层铺满面板的 `Border` + `MappingMode="Absolute"` 径向画刷：`GlowBrush` 给指针周围一小片亮度，
`RimLightBrush` 只把指针附近的边框点亮；中心直接跟随 `e.GetCurrentPoint(this).Position`。
（早期方案用 `Ellipse` + `RenderTransform` + 绝对径向画刷，会渲染成矩形，已废弃。）

### 导航选中胶囊

选中态由一枚会在条目之间滑动的小号液态玻璃承担（`NavCapsuleStyle`），位置与尺寸由 `MainWindow` 的
`SyncCapsule(bool)` / `MoveCapsuleTo(RadioButton?, bool)` 驱动：用 `RootGrid.FindName` 定位命名按钮，
不依赖视觉树实现时机；`NavItems.SizeChanged` 时重新对齐。导航项模板本身不再画选中态。

### 装饰层不能撑大控件（踩过的坑）

模板里任何**固定尺寸**的装饰层都会参与布局测量。按钮的扫光层曾写死 `Width="150"`，
把所有玻璃按钮的最小宽度撑到 150px，知识库工具栏的搜索框因此被挤到只剩 50px。
现在扫光放在 `Canvas` 里（Canvas 的期望尺寸恒为 0），指针光与顶部高光同理。
**新增装饰层时必须确认它不会改变控件的期望尺寸。**

### 降级门控

| 情况 | 指针光 | 胶囊滑动 |
| --- | --- | --- |
| 透明效果关闭 / 高对比度（`MaterialHelper.Current == Solid`）或 `IsLightEnabled = false` | 完全关闭 | 仍可用 |
| 系统动画关闭 / 远程会话 | 瞬时点亮（不做淡入） | 瞬时到位 |

指针光是悬停反馈，不因动画开关完全消失；只有透明效果不可用时才彻底关闭。

### 键盘焦点框

覆盖 `SystemControlFocusVisualPrimaryBrush` / `SystemControlFocusVisualSecondaryBrush` 系统画刷为强调色，
并给 `NavRadioStyle` 显式设置 `FocusVisualPrimaryBrush` / `FocusVisualSecondaryBrush`
（这两个是 `FrameworkElement` 的实例属性，只在主题词典里放同名画刷对框架默认焦点框无效）。

### 实测范围

Windows 10 22H2（19045）、Windows App SDK 2.7.0、x64 自包含发布：浅色 / 深色两套主题，
首页 / 今日复习 / 知识库 / 日历 / 设置，1320×880 与 900×800（导航收缩为图标条）。
Win11 与 Mica 分支仍无实机验证。

## 12. 第五轮：苹果式互动动效

### 动效基元（`Helpers/Motion.cs`）

WinUI 3 在本项目里没有弹簧动画（`SpringScalar` / `SpringVector3` 不可用），
所以「快起慢收 + 轻微回弹」统一用 `Storyboard` + 缓动函数实现。

| 入口 | 行为 | 用在哪 |
| --- | --- | --- |
| `EnterFrom(el, offsetX, offsetY, duration, delay)` | 淡入 + 位移；先把基准值写成起点，避免元素上树时闪一帧 | 日历翻月（左右方向由翻页方向决定） |
| `Enter(el, offsetY)` | 淡入 + 上浮 | 页面内容默认进场 |
| `Fill(el, index)` | 从左向右铺开（`ScaleX` 0→1，指数减速） | 首页目标 / 已完成进度条、统计评级分布条 |
| `Pop` / `EnterFromRight` / `ExitLeftAsync` | 结果态弹出 / 侧推 / 滑出 | 复习完成、卡片切换 |
| `Motion.Interactive="True"`（附加属性） | 悬停上浮 2px + 放大 1.2%，按下缩到 0.985，松手回弹 | 卡片、知识库列表行 |

### 数字滚动 `Motion.CountUp="True"`

挂在绑定了数字的 `TextBlock` 上：

- 通过 `RegisterPropertyChangedCallback(TextBlock.TextProperty)` 监听绑定推送（`TextBlock` 没有 `TextChanged` 事件）；
- 整段文本只允许出现**一段**数字（支持千分位与小数），前缀 / 后缀原样保留，格式按原值推断
  （`1,234` → `N0`，`87.1%` → `0.#`，`6 天` → `0`）；`1 分 30 秒` 这类多段数字直接跳过不滚；
- 滚动期间直接写 `Text` 会顶掉绑定，所以先 `GetBindingExpression(...).ParentBinding` 存下绑定、
  滚完再 `SetBinding` 接回，保证最终停在 ViewModel 的真实值上；
- 760ms、四次方 ease-out。

### 列表过渡

知识库 `ListView` 用 `AddDeleteThemeTransition` + `EntranceThemeTransition FromVerticalOffset="16"`。
**不开 `IsStaggeringEnabled`**：上千条的虚拟化列表上错峰延迟会无上限累加。

### 门控

所有动效统一走 `Motion.Enabled` → `MaterialHelper.AnimationsEnabled`
（系统关闭「动画效果」或处于远程会话时直接落到终点，不播过渡）。
日历格子只在月份真正变化时重播进场，点选日期、切换主题导致的重建不重播。

## 13. 趋势图改为折线（`Controls/TrendLineChart`）

首页「学习概览」与统计页「近 14 天复习量」原先是 `ItemsRepeater` + `UniformGridLayout` 的柱状图，
现在共用一个 `glass:TrendLineChart`（`ItemsSource="{Binding Trend}"`，页面只给高度）。

- **曲线**：Catmull-Rom 样条转贝塞尔后密集采样（每段 12 个点），用圆角折线连接，
  采样点的 Y 值夹在绘图区内，平滑但不会冲出基线；
- **面积**：曲线下方填充强调色的纵向渐变（上 35% → 下全透明），颜色取自当前主题的 `AccentBrush`；
- **数据点**：9px 圆点 + 2px `CardSurfaceBrush` 描边，上方标数值、下方标日期，整列是热区，悬停出 Tooltip；
- **画线动画**：760ms 三次方 ease-out，从左到右推进笔尖，数据点在笔尖经过时弹出（缩放 0.4 → 1 + 淡入）；
  系统关闭动画时直接画终态；
- **重建时机**：数据集合的 `CollectionChanged` 先占位、再用 dispatcher 低优先级合并成一次重建，
  避免 `Clear()` + 一串 `Add()` 触发 N 次重绘；尺寸变化与主题变化只重画不重播动画。

`DayBar` 相应去掉 `BarHeight`（高度不再由 ViewModel 算），改为给原始 `Value`。

## 14. 第六轮：真折射玻璃（面板与按钮）

第 11 节那套「Acrylic 机身 + XAML 装饰层」只是没有折射时的兜底。现在机身上换的是
NuGet `LiquidGlassWinUI` 的 `LiquidGlassBrush`（原生 `CustomEffectRuntimeNative.dll`），
面板后面的内容会被真实折射、色散，并带上菲涅尔边缘光。

### 启用闸门

`Helpers/GlassSupport.cs`：启动时探测一次，x64 进程 + 透明效果开启 + 非高对比度 + 非远程会话才允许用；
探测不通过时面板回到第 11 节的 Acrylic 机身，`FakeGlass` / `Sheen` / `FallbackBody` 三层重新显示。
原生运行时靠 IAT Hook 装载，hook 装不上时画刷会退化成**纯红矩形**，所以必须先探测再使用。

### LiquidGlassPanel 必须带 Template

模板部件（`GlassBody` 等）只在 `OnApplyTemplate` 里取，没有模板时 `GetTemplateChild` 返回 null，
面板**什么都不画**（曾经表现为按钮一片空白）。样式键（`GlassPanelStyle` 等）自带模板；
在别处手写 `LiquidGlassPanel` 时必须显式 `Template="{StaticResource LiquidGlassPanelTemplate}"`。

### 新增依赖属性

| 属性 | 默认 | 用途 |
| --- | --- | --- |
| `RefThickness` | 26 | 折射带宽度（像素） |
| `RefFresnelRange` | 38 | 菲涅尔边缘光带宽 |
| `GlareRange` | 34 | 眩光条带宽度 |
| `TintBrush` | null | 玻璃着色（见下） |
| `BodyBrightness` | 0.08 | 机身提亮量，大面板默认比背景亮一层 |

`TintBrush` 传 `SolidColorBrush` 或 `AcrylicBrush` 时会换算成着色器的 `TintR/G/B/A`
（纯色取 `Color × Opacity`，亚克力取 `TintColor × TintOpacity`），着色在着色器内部完成，边缘光不被压暗；
其它画刷只当降级机身用，玻璃保持无色。折射可用与降级成亚克力时用的是设计系统里同一支画刷，所以是同一块材质。

### 按钮机身

`GlassButtonTemplate` 里的 `Body` 面板：`BodyBrightness="0"`、`RefThickness="12"`、
`RefFresnelRange="16"`、`GlareRange="18"`、`IsLightEnabled="False"`、`ShadowDepth="0"`。

- 按钮只有四十来像素高，面板那套折射带会把整块弯成一团，看不出是玻璃，所以按比例收窄；
- **`BodyBrightness` 必须为 0**：0.08 的提亮在浅色背景上会把按钮糊成一块白板，
  这正是之前按钮看起来是实心白块、透不出背景的原因；
- 指针光与投影在按钮上关闭，悬停反馈交给模板里的 `Hover` / `RimGlow` / 扫光。

### 连接与重建时机

- 尺寸还是 0 时不连画刷（`_glassPending`），等 `SizeChanged` 拿到尺寸再连：
  尺寸为 0 时连上去，着色器读到的是一块空背景，之后再大也不会自己重抓；
- 着色器的圆角是「短边一半的百分比」，面板的 `CornerRadius` 是绝对像素，
  两者不对齐折射带会被圆角裁掉，所以按实际尺寸换算成 `ShapeRadius`；
- 主题切换后用 **320ms 一次性 `DispatcherQueueTimer`** 丢掉画刷重连：
  当场或低优先级重连会抓到还没换色的背景，面板就停在一块混着旧配色的玻璃上。

### 取舍

- 玻璃落在纯色背景上必然显得平——没有可折射的内容。按钮的轮廓靠着色器边缘光 + 1px `GlassStrokeBrush`，
  而不是靠实心度；
- 主行动按钮的 `AccentGlassBrush` 保持 0.62（浅）/ 0.55（深）的不透明度：再低白字对比度不够，
  按钮会从「主行动」退化成一块淡紫。

### 实测

Windows 10 22H2（19045）、x64 自包含发布：浅色 / 深色两套主题下的首页 / 今日复习 / 知识库，
以及深色 → 浅色来回切换后玻璃背景不残留旧配色。Win11 仍无实机验证。

## 15. 第七轮：整屏玻璃（全部透明可折射）

第 14 节只把面板与按钮接上真折射。这一轮把玻璃统一成**无色透明 + 真折射**：
屏上每一块玻璃容器都是 `LiquidGlassPanel`，机身不再带任何着色，背景的渐变与氛围光直接被折射上来。

### 着色只走 TintBrush，Background 只画降级机身

`SyncGlassParameters()` 只从 `TintBrush` 取着色（纯色取 `Color × Opacity`，亚克力取 `TintColor × TintOpacity`，
其它画刷一律 `TintA = 0`）；`Background` 只喂给隐藏的 `FallbackBody`，只有探测不通过时才露出来。

| 元素 | Background | TintBrush | 折射时看到的机身 |
| --- | --- | --- | --- |
| 容器（GlassPanel / GlassCard / GlassToolbar / ContentCard / InsetCard / GlassChip / GlassTile / HeroPanel / StatTile / NavCapsule） | 亚克力 | 无 | 无色，纯折射 |
| 次级 / 图标 / 胶囊 / 评分按钮 | `GlassButtonFillBrush`（渐变） | `TemplateBinding Background` | 落进 default 分支 → 无色 |
| 主行动按钮 | `AccentGlassBrush`（纯色，浅 0.62 / 深 0.55） | `TemplateBinding Background` | 保留着色：再低白字对比度不够 |

「所有玻璃都透明」不是给每个面板加参数，而是**不给任何容器设 `TintBrush`**：
容器样式里的 `Background` 继续留着，降级路径（Acrylic 机身 + 装饰层）才是它的用途。
次级按钮的 `GlassButtonFillBrush` 是 `LinearGradientBrush`，落进 default 分支所以无色；
把它改成纯色就会被当成着色，按钮会退回一块半透明底。

### 胶囊圆角：ShapeCornerRadius + PillShape

WinUI 的 `CornerRadius` 按宽高分别收圆（`rx = min(R, w/2)`、`ry = min(R, h/2)`），
`CornerRadius="999"` 写在扁长的控件上会被描成**椭圆**，和着色器按「短边一半」画的胶囊机身对不上。

- 面板：`UpdateRim()` 按实际尺寸把圆角收圆成 `ShapeCornerRadius`，模板里 7 处 `{TemplateBinding CornerRadius}`
  全部换成 `{TemplateBinding ShapeCornerRadius}`，着色器、描边、装饰层共用同一个半径；
- 普通 `Border`（按钮模板的 `Shell` / `RimGlow` / `Hover` / `Press`，设置页的 `ThemeThumb`）：
  挂 `glass:PillShape.IsEnabled="True"`，`SizeChanged` 时把四角收圆到短边一半。

### 装饰层必须钉死尺寸

`FakeGlass` 的四边条带与四角扇形尺寸取自面板自己的尺寸（`RimStripMarginX/Y`、`RimCornerSize`），而它们又参与测量：
自动尺寸的面板会被自己的装饰层一轮轮撑大，最后撑到 `w = -∞`，合成器从此不再出帧
（表现是导航点不动、画面不刷新）。`UpdateRim()` 给 `_fakeGlass` 钉死 `Width` / `Height`（面板内框尺寸），
装饰层只按面板大小铺开，不再反过来影响测量。

### 冷启动：预热 + 一次主题往返

真折射画刷连上合成器后要预热几秒才抓得到真实背景（期间抓到的是窗口底色，浅色下就是一片白），
而且它只在整窗真的换过一次主题之后才重抓。`MainWindow.SettleGlassAsync()`：
首页装载完成后等 5.5s，切到相反主题，200ms 后切回设置值，玻璃按当前背景重抓一次。
预热发生在加载遮罩撤掉之后，用户看到的是玻璃「显影」而不是白块。

### 闸门

`GlassSupport.IsCandidate`：x64 进程 + 系统透明效果开启 + 非高对比度 + 非远程会话。
启动时 `Report(LiquidGlassBrush.LastError)` 一次，通过才 `Available`，不通过记下原因（设置页状态行可见），
所有面板退回 Acrylic 机身。原生运行时靠 IAT Hook 装载，hook 装不上时画刷会退化成纯红矩形，所以必须先探测。

### 实测

Windows 10 22H2（19045）、x64 自包含发布、浅色主题：首页 / 今日复习 / 知识库 / 学习统计 / 学习日历 / 设置
六个页面的容器、按钮、标签、导航胶囊全部无色折射，设置页状态行显示「真折射 已启用」；
强制关闭闸门后同一套页面回到 Acrylic 机身 + 装饰层，导航与胶囊圆角正常。94 个测试全绿。

## 16. 第八轮：背景换成色块与光带（让玻璃有东西可折射）—— 浅色下已作废，见第 20 节

玻璃通不通透，取决于它背后有没有可弯的形状。第 15 节把玻璃做成无色之后，旧背景成了瓶颈：
淡粉紫渐变 + 四团半径 640–760px 的柔光，整片糊成一层淡色，折射带弯不到任何东西，面板就只剩一圈描边。

### 新背景

`MainWindow.BackdropLayer` 仍是「底色 + 氛围层」两层，氛围层从四团柔光换成**六团有边缘的色块 + 两道斜向光带**：

- 色块用四段式径向渐变（offset 0 / 0.45 / 0.75 / 1.0，浅色 alpha 0.80 / 0.66 / 0.22 / 0），
  核心实、边缘收得快，看得出是一块颜色而不是一片晕染；六个色相错开（长春花蓝 / 紫 / 粉 / 青 / 桃 / 薄荷），
  深色主题的 alpha 逐个递减（0.62 → 0.35），给浅色文字留对比度；
- 光带是两条 1800px 长、旋转 -22° 的矩形，沿短边做线性渐变（透明 → 亮 → 透明）：
  浅色是白 0.35 与带色 0.30，深色是白 0.10 与带色 0.22。斜向直边会穿过每一块面板的边缘，折射带一弯就露出来；
- 色块与光带都放在 `AmbientLayer` 里，`ApplyBackdropLayer()` 只调这一层的不透明度
  （系统材质降级成不透明时降到 0.45），不再逐个改元素。

### 兜底层更实

`MaterialHelper.BackdropTintOpacity`：Desktop Acrylic 0.55 → 0.82，Mica 0.62 → 0.86。
背景是设计好的形状，桌面只需要透一点进来；太透会把色块冲淡，玻璃又没东西可弯。

### 机身提亮调低

`BodyBrightness` 默认 0.08 → 0.03。那层「比背景亮一层」的奶白在有色背景上会把通透感压掉；
按钮与胶囊本来就是 0。文字对比度改由背景自己保证：浅色色块核心留在中间调偏亮，深色色块核心压暗。

### 实测

Windows 10 22H2（19045）、x64 自包含：浅色与深色两套主题下首页与设置页逐页截图，
色块与光带穿过面板、边缘折射带可见，文字对比度足够；94 个测试全绿。
降级路径（探测不通过 → Acrylic 机身）未随新背景重测。

## 17. 第九轮：内容上、下两条边的渐进模糊（ScrollEdgeBlur）

卡片滚到窗口底边时被一刀切掉，看起来像渲染出错而不是设计。这一轮让内容在窗口上、下两条边化进高斯模糊：
底部进来的内容由模糊渐渐变清楚，顶部滚出的内容由清楚渐渐变模糊。

### 模糊是真高斯模糊：Win2D + 遮罩

每条边是一个 120px 高的 `SpriteVisual`，画刷是 `CompositionMaskBrush`：
源是 Win2D 的 `GaussianBlurEffect`（读 `CompositionBackdropBrush`，和亚克力同一条 DWM 背景通路），
遮罩是一条纵向 `CompositionLinearGradientBrush`。带子压在玻璃卡片上也照常工作。

亚克力不行：它的模糊半径固定而且很大，清晰 ↔ 亚克力叠化出来的是「内容被抹成一块灰雾 + 一条硬切」，
这正是「底部看起来很割裂」的来源。XAML 也没有 `OpacityMask` 可以用。

### 三层金字塔做空间渐变

合成器没有「半径随位置变化」的模糊，渐变靠三层不同半径叠出来，每层各有一条遮罩：

| 层 | 半径 | 贴边这段距离内全显 | 到这段距离化开成 0 |
| --- | --- | --- | --- |
| L1 | 2.5 | 90 | 120 |
| L2 | 7 | 45 | 90 |
| L3 | 16 | 10 | 60 |

距离从贴边那条边量起（0 = 贴边，120 = 靠内容中间那头）。L1 铺满整条带，L2、L3 依次压在它上面，
相邻两层之间靠遮罩线性过渡：越靠边越糊，内容始终看得见形状，不会被抹成灰雾。
底边正着用，顶边把渐变倒过来。

**贴边那头从 0 拉满（`OuterRamp = 10`）**：顶栏收成小胶囊之后，模糊带的外边露在背景上，
满强度起头会留下一条横贯整列的硬边（实测统计页 `y79→80` 单行跳变 +4.08/255）。
遮罩改成前 10px 由 0 拉到 255，过渡正好落在工具栏与内容之间那 12px 空当里，内容区上沿仍然是满强度；
改后同一位置变成 10px 的渐变（单行最大 1.79/255）。`MainWindow` 的负外边距必须不小于 `OuterRamp`。

### 为什么不用 LiquidGlassBrush

第一版想用 vendored 的 `LiquidGlassBrush` 逐条铺，两条路都走不通：

- **逐条 5px 的小画刷**：亮暗相间的条纹。画刷矩形只有 5px 时模糊采到的是空值，着色器再把预乘 alpha 除回去
  （`rgb / ba`）就把颜色放大成亮色；外加 `SHAPE_MARGIN` 的 1px 内缩，每条边界都会漏出没被模糊的原始背景。
- **整条带尺寸 + `Clip` 切成 5px**：底边正常，**顶边压在图表卡片上时整片不显形**。
  把折射关掉后顶边立刻把整片内容都糊了 —— 它的原生运行时读不了「背后还有另一块真折射玻璃」的区域：
  扁平化后的背景纹理只剩非面板那一块，着色器按那块算形状，落在面板上的部分全部透明。
  页面上到处是玻璃卡片，这条路整体放弃。

### 依赖

`Microsoft.Graphics.Win2D` 1.4.0（`Directory.Packages.props` + `Ebbinghaus.App.csproj`）。
自包含发布必须同时带上托管的 `Microsoft.Graphics.Canvas.Interop.dll` 与原生的
`runtimes/win-x64/native/Microsoft.Graphics.Canvas.dll`，少一个就在运行时报错。
（早期记的「镜像 404 装不上」是 `curl` 没跟 302 跳转，实际源在 `nuget.azure.cn`。）

### 合成层建不起来时的降级

退回 **24 条等高亚克力**、逐条递增不透明度（`((i+1)/24)^1.4`，贴边那条完全不透明）。
24 条时相邻两条的亮度台阶 ≤ ~1.5/255（18 条时约 4.6），肉眼看不出分层。
底边正着用，顶边把这条曲线倒过来。`ScrollEdgeBrush` 只服务这条降级路径。

### 零着色：降级机身不能带 tint

`ScrollEdgeBrush` 的 `TintOpacity` 与 `TintLuminosityOpacity` 都是 **0**，两条边是纯模糊。
第一版带了一层浅色 tint（浅色 0.12 / 0.3，深色 0.14 / 0.12），结果是整条区域蒙上一层灰雾：
卡片下方没有内容的地方也变成一条灰带，卡片自带的投影被一起染脏。
零着色后，空白处模糊前后差异 ≤ 8/255（来自模糊本身把邻近卡片的边缘与投影带进来），不再有系统性灰罩。

### 四条边都要贴到相邻面板的边缘

模糊带和它旁边没被模糊的原始背景之间只要露出一条边，就会出现一条硬接缝 —— 模糊把内容糊开，
旁边的背景还是锐的，两边对不上。所以控件用 `Margin="-12,-12,-12,-12"` 抵消外层网格的 12px 边距：

- 底边、右边一直铺到窗口边缘。少这 12px 就会在窗口边缘露出一圈没被模糊的边：
  实测底部接缝处单行亮度跳变 9.7/255，右侧 5/255；贴边之后两处跳变都消失。
- 顶边、左边仍然各推 12px：左边推到导航面板的右沿，边界由面板自己的描边承担
  （不推的话，模糊带与 12px 缝隙里的原始背景之间是一条整列的硬接缝：实测 `x243→244` 平均 −3.48/255，
  47.5% 的行超过 3；推过去之后是 −0.37，0%）。
  顶边现在露在背景上（工具栏收成了小胶囊），硬边改由遮罩的 `OuterRamp` 化开（见上一节）。
- 代价是 12px 缝隙本身也被模糊：缝隙里的背景会被相邻的描边与内容带暗一点
  （顶部缝隙平均 −5.4/255，左侧缝隙 −3.1/255），观感上就是面板自己的投影。

### 显隐与接管

- 顶边不透明度 = `clamp(VerticalOffset / 48, 0, 1)`：上面还有内容可滚才显形，滚回顶部时淡出；
- 底边不透明度 = `clamp((ScrollableHeight - VerticalOffset) / 48, 0, 1)`：下面还有内容可滚才显形，滚到底时淡出；
- 两条边的不透明度都是滚动位置的连续函数 —— 模糊程度跟着内容走，滚动本身就是那条过渡动画；
- 材质退化成不透明（`MaterialHelper.Current == Solid`）时两条边都关掉 —— 没有可透的背景，模糊没有意义；
- 页面根不是 `ScrollViewer` 时不接管（知识库 / 今日复习 / 学习日历的内容在卡片内部滚动），两条边保持隐藏；
- 接线：`ContentFrame_Navigated` → `ScrollBlur.Attach(页面)`，窗口激活并装好材质后 `ScrollBlur.Refresh()`。

### 实测

Windows 10 22H2（19045）、x64 自包含、1320×880 窗口、数据目录指向临时目录：
学习统计页（深色 / 浅色，滚 1 格 ≈ 70%）、设置页（浅色）、首页（浅色，可滚高度只有 6px，底边以 13% 不透明度显形）。
滚动中段连拍 6 帧：两条边跟着内容走，背景没有滞后或错位。
对照（同一滚动位置，一份带模糊边、一份 `Visibility="Collapsed"`）逐边比对行 / 列跳变，四条边都没有新接缝：
顶边内沿 `y200–225` 行跳变 0.16–0.72（对照 0.23–0.77）、工具栏下沿 `y96–116` 只有 `y103` 被软化（14.35 对 16.73）、
底边内沿 `y745–775` 没有尖峰（0.33–0.86，对照 0.1 是噪声）、左边 `x228–245` 与右边 `x1296–1313` 与对照一致。
滚到底后底边完全淡出、滚回顶部后顶边完全淡出，内容一直锐利到窗口边缘。
两条边同时显形时的滚动 CPU 没有重测（上一轮单条边的实测与关掉时持平）；滚 1 格的动画在 ~330ms 内落定，与改动前一致。

## 18. 第十轮：连续曲率圆角 + 按钮扫光

圆弧与直边相接处曲率从 0 跳到 1/r，描边和折射带在那一处会「顿」一下。这一轮把屏上所有玻璃轮廓
换成连续曲率：着色器的机身、XAML 的描边与各装饰层共用同一个轮廓模型，三者严丝合缝。

### 轮廓模型（`Controls/Squircle.cs`）

角由超椭圆 `|x|^n + |y|^n = F^n` 描出：`Exponent = 2.8`、角占位 `FootprintScale = 1.5 × 标称半径`。
这组数是按「回旋曲线 + 圆弧 + 回旋曲线」的连续圆角拟合出来的，最大偏差不到半径的 0.5%。
角占位不越过盒子短边的一半 —— 越过去就成胶囊了。每角采样 24 段折线。

### 轮廓由 `SquirclePath` 自己描

`Controls/SquirclePath.cs` 是一个自己按上述模型重画 `Data` 的 `Path`。面板的降级机身、纵深、折射圈、
斜面光、色散、悬停边、顶部高光、指针光、描边，以及按钮的悬停边、扫光、悬停底、按压底，全部换成它；
模板根 `Root` 不再做圆角裁剪。

- `CornerRadius` 只是**标称半径**，真正的角占位由 `Squircle.Footprint` 按实际尺寸换算；
- `ReferenceInset` 是机身边缘相对本元素盒子的内缩，`Offset` 是这一层相对机身边缘的外扩，
  两者一减才是这一层自己的内缩 —— 所以加一层装饰只需要给这两个数，不用重算轮廓；
- `BandHeight > 0` 时只保留贴着上边的那一条带（顶部高光用）；
- **`MeasureOverride` 恒返回 0**：装饰层不参与测量，轮廓按排版给的尺寸重画。
  这条是必须的 —— 参与测量的话，面板的期望尺寸会变成「上一轮自己的大小」，内容一变就一轮轮缩下去，
  陷入布局循环（与第 11 节「装饰层不能撑大控件」是同一个坑的另一种表现）。

着色器那边对应 `ShapeRadius = Footprint / 半边`、`ShapeRoundness = Squircle.Exponent`，
折射带因此不会被圆角裁掉。

### 降级机身的折射圈

四边条带 + 四角扇形换成 **8 圈与机身同形的描边**（`RimLayers`）：贴边最亮，往里按 `(1-u)^2.6` 化开，
和原先四边条带的渐变是同一条曲线，只是现在沿着连续曲率的轮廓走，条带与扇形交界处不再需要对齐。

### 按钮扫光（`Controls/GlareSweep.cs`）

按钮上的斜向光带从「模板里写死尺寸的一层」改成挂在 `SquirclePath` 上的附加属性
`glass:GlareSweep.IsEnabled="True"`：指针移入时逐帧平移 `LinearGradientBrush` 的 `StartPoint` / `EndPoint`
（620ms、三次方 ease-out，行程 800px，扫完时已离开按钮右侧）。

为什么要逐帧推而不是用 VisualState 故事板：模板里的故事板既解析不了框架类型的属性路径
（应用自己的 XAML 类型信息里没有它们），也按名字找不到写在属性元素里的画刷。
扫光带因此按实例建画刷，颜色只单列成 `LiquidGlareEdgeColor` / `LiquidGlareCoreColor` 两个 `Color`。

系统关闭动画时直接不扫；指针事件挂在按钮上（轮廓层自己不参与命中测试），两者同生共死，不必解绑。

### 顺带清掉的东西

- `LiquidButtonRimBrush`（按钮内圈柔光）：按钮模板重写后已没有这一层，Light / Dark 两套都没有引用。
- 调试期往 `%TEMP%` 追加的轮廓诊断日志已移除（它每次重建都写一行，发布版也会写）。

### 实测

Windows 10 22H2（19045）、x64：编译 0 警告 0 错误，94 个单元测试全绿（Domain 54 / Application 25 / Infrastructure 15）。
轮廓与扫光的观感未做逐页截图复核。

## 19. 第十一轮：玻璃只给可点的东西

> **第 15 节「整屏玻璃（全部透明可折射）」的结论作废。** 那一轮把内容层也做成了无色折射玻璃，
> 结果整屏都是玻璃，玻璃就不再是信号了 —— 你看到一块玻璃，不知道它能不能点。

这一轮把原则反过来：**看到玻璃，就知道这一层能点；底下才是内容。**

### 三层各自的材质

| 层 | 材质 | 为什么 |
| --- | --- | --- |
| 背景层 | 六团色块 + 两道斜向光带 | 给玻璃留可折射的形状 |
| 玻璃交互层 | `LiquidGlassPanel`（`IsGlass = true`） | 导航、工具栏、按钮、可点的行、chip、标题胶囊、弹层 —— **能点的才给玻璃** |
| 内容层 | 近实心 `ContentSurfaceBrush` / `ContentSurfaceAltBrush`（`IsGlass = false`） | 正文、指标块、图表、表单、预览 —— 只是拿来读的，不该冒充可点 |

### `IsGlass`：同一块控件的两种渲染

`LiquidGlassPanel` 新增 `IsGlass`（默认 `true`）。`false` 时走内容层：

- 不连折射画刷，装饰层（假玻璃 / 顶部高光 / 悬停边 / 指针光）全部 `Collapsed`；
- 只留实心 `FallbackBody`（仍是连续曲率的 `SquirclePath`，形状语言不变）；
- 不投影、不响应指针光。

样式层切换，页面一行都不用改：`HeroPanelStyle` / `StatTileStyle` / `ContentCardStyle` / `InsetCardStyle`
四个样式里设 `IsGlass="False"` 并换成内容底画刷。

**内容块同时摘掉了 `motion:Motion.Interactive`**：悬停浮起 2px + 放大 1.2% 是「能点」的信号，
指标块浮起来会骗人。只给真的可点的行留。

### 知识库卡片行单独留玻璃

`InsetCardStyle` 转成内容层之后，知识库列表每行（整行可点进编辑）就不能再用它了，
新增 `GlassRowStyle` 承担这一类：**可点的列表行**。这是「能点就给玻璃」的直接结果 ——
列表容器（`ContentCardStyle`）是内容，行是玻璃。

### 开关与滑杆：按下才变玻璃（`Controls/PressGlass.cs`）

开关和滑杆平时是普通控件，**按住 / 拖动的那一刻才亮起玻璃，松手恢复原样**。

做法是在控件自己的轨道（`ToggleSwitch` 的 `SwitchKnobBounds`）或滑块（`Slider` 的 `HorizontalThumb` /
`VerticalThumb`）上叠一层 `LiquidGlassPanel`：不参与命中测试，位置与尺寸抄自被盖住的那一层，
所以控件的期望尺寸不变。淡入 120ms / 淡出 260ms，系统关闭动画时直接切换。

模板部件名是 WinUI 模板的实现细节，所以查找放在 `Loaded` 之后的低优先级回调里，
**找不到就安静地什么都不做** —— 部件名变了不该让页面崩。

当前只有两个 `ToggleSwitch` 挂了这个行为（知识库「只看收藏」、设置「启动后直接进入复习」），
项目里没有 `Slider`；行为本身同时支持两者。

### 取舍

- 内容层回到近实心之后，文字对比度不再依赖背景 —— 第 15 节为玻璃内容层写的那些
  「落在明亮氛围光上的说明文字不要用三级色」之类的约束随之作废。
- 代价是整屏不再「通透」：背景的色块与光带只在导航、工具栏、按钮这些玻璃后面露出来，
  内容区是安静的实心底。这正是想要的效果 —— 玻璃稀有，它才是个信号。

### 实测

编译 0 警告 0 错误，94 个单元测试全绿（Domain 54 / Application 25 / Infrastructure 15）。
**观感未做实机复核**：内容层与玻璃的对比是否够清楚、按下变玻璃的位置与时机是否自然，
都需要在真机上看；`PressGlass` 依赖 WinUI 模板部件名，WinUI 版本变化时可能静默失效。

## 20. 第十二轮：背景改纯白（颜色只留给有含义的东西）

**诉求**：颜色太多，用户眼睛不知道看哪 —— 把背景改成纯白。

这条推翻了第 16 节「背景要有色块与光带，玻璃才有东西可折射」在**浅色主题**下的结论：
背景一旦有颜色，它就在跟内容抢注意力。深色主题不在此列，仍保留系统材质与色块。

### 背景

- `CanvasFallbackBrush`（浅色）→ 纯白 `#FFFFFF`
- `AmbientBrush1` … `AmbientBrush6` / `AmbientBandBrush` / `AmbientBandTintBrush`（浅色）→ 全透明
- `ApplyBackdropLayer()`：浅色下 `AmbientLayer` 直接 `Collapsed`、`BackdropLayer.Opacity = 1.0`
  （不透桌面）；深色下行为不变。主题切换走 `RootGrid.ActualThemeChanged`

### 连带问题：白底上玻璃会消失

玻璃靠折射背后的东西显形，**折射一块白还是白**，着色器画的菲涅尔边缘光也是白的 —— 等于没画。
而第 19 节刚把「看到玻璃就知道能点」定为原则，所以玻璃必须换一种显形方式：

> **玻璃 = 边缘压暗（中性深色细边）+ 柔和投影**，内容 = 极浅中性灰、平、无投影。

真实玻璃板放在白纸上就是这样：看得见的是边缘和影子，不是玻璃本身。

- `GlassStrokeBrush`（浅色）：白色高光边 → 中性深色细边（左上浅、右下深）
- `LiquidRimBrush` / `LiquidPrismBrush`（浅色）：白色描边与青 / 品红色散 → 中性深色
  （色散那两圈彩色边在白底上尤其显眼）
- `LiquidHoverRimBrush`（浅色）：白底上没法「提亮」→ 改成强调色描边，悬停时亮出一圈 = 「能点」
- `GlassFillSubtleBrush`（浅色）：亚克力 → 极淡中性灰压暗（`AcrylicBrush` 换成 `SolidColorBrush`；
  三处用法都是 `Background`，没有任何地方把它当亚克力强转）
- `ApplyShadow()`：原来 `_glass != null`（真折射）时一律清掉投影 —— 浅色下改为**保留**，
  投影色由蓝 `#2B3A6B` 改中性灰 `#141824`、不透明度 0.3 → 0.2；深色行为不变

### 内容层

`ContentSurfaceBrush` `#F4FFFFFF`（96% 白）→ `#F6F7F9`，`ContentSurfaceAltBrush` → `#EFF1F4`：
纯白底上 96% 白的内容卡会直接隐形。`CardSurfaceBrush` 同步（图表数据点的描边读它）。

### 风险与未验证

- **投影会被真折射机身折射进去**（上一轮在有色背景上正是因此把面板压成灰板才关掉投影）。
  浅色下重新打开后，玻璃机身可能带一层灰 —— 是「玻璃有厚度」还是「灰板」，只能实机看。
  要调就动 `ApplyShadow()` 里的 0.2，或各样式上的 `ShadowDepth`。
- **观感未做实机复核**。
- 系统材质（Acrylic / Mica）仍然会装上，但被不透明的白色背景层完全盖住：视觉上是纯白，
  代价是多一层合成。要彻底去掉得在 `MaterialHelper.Apply` 里按主题跳过。
- 深色主题当时未动（后来在第 21、22 节重做）。

## 21. 第十三轮：深色改深灰 + 亮度阶梯 + 对比度硬指标 + 字重下调

**诉求**：深色背景用深灰不用纯黑；卡片和半屏面板一层比一层亮；每个颜色单独配深色版，
对比度不低于 4.5:1；全站文字粗细往下调一档。

### 背景与亮度阶梯

深色背景从「深蓝→紫渐变 + 六团色块」改成平涂深灰 `#1B1C1F`（不是纯黑）。
色块与光带在**两个主题下都关掉**，`BackdropLayer` 两个主题都不透明（桌面透不进来）。

亮度阶梯只靠灰阶，不靠颜色：

| 层 | 资源键 | 浅色 | 深色 |
| --- | --- | --- | --- |
| 背景 | `CanvasFallbackBrush` | `#FFFFFF` | `#1B1C1F` |
| 卡片 | `ContentSurfaceBrush` | `#F6F7F9` | `#24262A` |
| 内嵌块 | `ContentSurfaceAltBrush` | `#EFF1F4` | `#2D2F34` |
| 半屏面板 | `PanelSurfaceBrush`（新增） | `#F6F7F9` | `#363940` |

`HeroPanelStyle` 与复习空状态面板（`EmptyCard`）改用 `PanelSurfaceBrush`；玻璃样式统一挂
`TintBrush = GlassTintBrush`（浅色全透明、深色 10% 白），让玻璃机身在深色下也比背景亮一层。

### 对比度：按「最坏叠加」验，不是静态

深色下每个前景色对每一层底都 ≥ 4.5:1。真正费劲的是**叠层**：悬停叠层与按钮扫光都压在文字背后，
会把底提亮 —— 静态达标、叠上就塌。做法是把最坏叠加（悬停 2.1% + 扫光 3.5% ≈ 6% 白）当作
最亮的那层底来反推前景色，于是：

- 悬停 / 按下叠层从写死的 `#FFFFFF` / `#000000` 改成主题画刷，**深色下自身带透明度**，
  乘上动画的 14% 后只剩 2%；扫光核心从 `#40FFFFFF` 压到 `#0AFFFFFF`
- 评分提示行的 `Opacity="0.72"` **直接删掉**：72% 透明度物理上只有 2.9–3.8:1，
  怎么调色都过不了，层级改由字号（12 / 11）承担
- 深色强调按钮上的字从白改成深色（白字只有 3.7:1）；品牌标深色改用压暗的渐变配白字
- 日历「最多」格（整格强调色）深色下改用深字；代码里那套重复的调色板同步更新

脚本按 XAML 里的**实际取值**复核：56 组配对全部 ≥ 4.5:1，最低 4.56。

### 写死的颜色全部配深色版

品牌标渐变、按钮悬停 / 按下叠层、强调按钮描边与文字，原来是页面 / 模板里写死的颜色值，
两个主题共用一个值。现在全部提到 `Colors.xaml` 的两套主题词典里。

### 字重

全站显式 `SemiBold`（源码 46 处）降为 `Medium`；没有显式字重的文字由 `Normal` 降为 `Light`
（`App.xaml` 全局隐式 `TextBlock` 样式 + 各文字样式显式 Setter + 开关 / 数字框实例）。

### 没做 / 要知道

- **浅色主题没有按 4.5:1 整改**（用户只要求深色）：浅色下评分色 2.8–3.8:1、`TextTertiary` 3.1:1、
  强调按钮白字 2.5:1、品牌标白字 3.2–3.6:1。要一起整改的话说一声。
- 日历「非本月」格子仍是整格 40% 不透明度（两个主题），文字对比度不达标；它是刻意弱化的上下文。
- 日历图例色块用 `Opacity` 0.2–0.8 表达热度，它们不是文字，不受 4.5:1 约束。
- `Light`（300）在 11–12px 的中文上会偏细；系统缺 Noto Sans SC 时回落到雅黑，
  雅黑没有 Light，DirectWrite 会取最近的 Regular —— 效果因机器而异。
- **观感未做实机复核**。

## 22. 第十四轮：浅色按同一条原理重做

第 21 节只改了深色，用户要求浅色**按同样的原理来**。四条原理全部搬过来：

1. **背景不用极端值**：深色「深灰不用纯黑」→ 浅色「浅灰不用纯白」。`#FFFFFF` → `#E6E7EA`。
   这一条推翻了第 20 节的纯白结论。
2. **一层比一层亮**：浅色的阶梯方向从「卡片比背景暗」翻成与深色一致的「一层比一层亮」，
   白卡片浮在灰底上。
3. **每个颜色单独配版 + ≥ 4.5:1**：浅色下评分色（2.8–3.8:1）、三级文字（3.1:1）、
   强调按钮白字（2.5:1）、品牌标白字（3.2–3.6:1）原本都不达标，现在全部重配。
4. **不写死颜色**（第 21 节已做完）。

### 浅色阶梯

| 层 | 浅色 | 深色 |
| --- | --- | --- |
| 背景 | `#E6E7EA` | `#1B1C1F` |
| 卡片 | `#F1F2F4` | `#24262A` |
| 内嵌块 | `#F8F9FA` | `#2D2F34` |
| 半屏面板 | `#FFFFFF` | `#363940` |

### 浅色的最坏底与深色不同

深色怕「底被提亮」（悬停与扫光叠白），浅色怕「底被压暗」（按下叠黑）。
所以浅色按「玻璃机身（背景 + 40% 白）+ 按下叠层 5% 黑」验，深色按「面板层 + 悬停 2.1% + 扫光 3.5% 白」验。
浅色按下叠层因此从 10% 黑压到 5%（画刷自带 50% 透明度 × 动画 10%）。

### 强调按钮与品牌标

强调按钮是 62% 的强调色玻璃，浅色下底偏亮（`#8B98E4`），白字只有 2.7:1 ——
所以**浅色也用深字**，与深色一致。品牌标浅色改成压暗的渐变配白字（5.8:1）。
日历「最多」格在浅色下是整格强调色（`#5265D6`），白字 5.0:1 达标，保持白字。

### 验证

脚本按 XAML 实际取值复核：浅色 55 组、深色 55 组配对全部 ≥ 4.5:1
（浅色最低 4.61，深色最低 4.56）。编译 0 警告 0 错误，94 个测试全绿。

### 仍然没做

- 日历「非本月」格子仍是整格 40% 不透明度（两个主题），文字对比度不达标；它是刻意弱化的上下文。
- 日历图例色块用 `Opacity` 0.2–0.8 表达热度，不是文字，不受 4.5:1 约束。
- **观感未做实机复核**。

## 23. 第十五轮：取消全部悬停动画

**诉求**：取消悬停动画效果。问过后确认是**全部去掉，悬停不再有任何变化**。

去掉的东西：

- 按钮：悬停淡入叠层、悬停边缘光（`RimGlow`）、扫光（`GlareSweep`，指针进入时逐帧推动一道光带）
- 玻璃面板：指针跟随光（机身柔光 + 边缘光环）、悬停浮起（`HoverLift`）、悬停边（`HoverRim`）
- 导航项：悬停层淡入
- 知识库列表行：`motion:Motion.Interactive` 的悬停浮起与按下回弹

**保留**：按下与松手的反馈（按钮按下陷一下、导航项按下变暗）——那不是悬停。
开关与滑杆的「按住才变玻璃」（`PressGlass`）也保留。

### 顺手清掉的死代码

- `LiquidGlassPanel`：`HoverLift` / `LightRadius` / `LightStrength` / `IsLightEnabled` 四个属性整套删除，
  模板里的 `HoverRim`、`LightLayer`、`GlowBrush`、`RimLightBrush`、`Lift` 一并删除
- `Controls/GlareSweep.cs` 删除；`Helpers/Motion.cs` 的悬停 / 按压段（`Interactive` 附加属性）删除
- 失效的主题资源删除：`LiquidHoverRimBrush`、`LiquidGlareEdgeColor`、`LiquidGlareCoreColor`、
  `ButtonHoverOverlayBrush`
- 样式里对应的 Setter 一并删除

### 一个连带好处

对比度当初是按「悬停 + 扫光叠层最坏情况」验的，现在那两层叠层不存在了，
文字背后的底只会被「按下叠层」改一点点 —— **前景色的实际余量比验算时更大**，不需要重算。

### 没做

- 窗口标题栏的最小化 / 最大化 / 关闭按钮悬停是系统行为，没动。
- **观感未做实机复核**。

## 24. 第十六轮：浅色下玻璃不明显

**诉求**：浅色模式下液态玻璃并不明显，修掉。

### 两个原因

1. **按钮机身完全没着色**：`GlassButtonFillBrush` 是渐变画刷，而 `SyncGlassParameters` 只认
   实色与亚克力，渐变落进 `default: TintA = 0` —— 按钮的玻璃机身就是背景本身，
   在平涂的浅灰底上等于隐形。
2. **面板的三个显形手段都太弱**：提亮只有 40% 白（机身 `#F0F1F2`，与卡片 `#F1F2F4` 几乎同色）、
   边只有 11–25% 的深色细边、投影不透明度 0.2。

### 改法

- `GlassButtonFillBrush` 渐变 → 实色，与 `GlassTintBrush` 同值（浅色 `#E6FFFFFF`、深色 `#1AFFFFFF`）。
  深色一并改：按钮与面板从此是同一块玻璃。
- `GlassTintBrush` 浅色 40% → 90% 白：机身 `#FDFDFD`，比卡片亮一档。
- `GlassStrokeBrush` 浅色加强到 30% / 20% / 40% 深色细边。
- 浅色投影不透明度 0.2 → 0.3。

### 验证

脚本按 XAML 实际取值复核：两个主题各 58 组配对全部 ≥ 4.5:1（浅色最低 4.70，深色最低 4.85）。
玻璃机身：浅色 `#FDFDFD`（比卡片亮 0.095 相对亮度）、深色 `#323336`。

### 要知道

- 浅色 90% 的提亮意味着真折射基本被盖住：浅色下玻璃读的是「白机身 + 深边 + 投影」，不是折射。
  嫌它太像白卡片就把提亮降到 75% 左右，折射会透出来一些。
- **观感未做实机复核**。

## 25. 第二十轮：整体优化（清死代码 + 停掉被盖住的系统材质）

**诉求**：整体优化一下。体检后确认没有坏掉的东西（编译 0 警告、94 测试全绿、启动日志无新增），
攒下来的是死代码与一处纯浪费的性能开销。用户选了其中两项。

### 清死代码与死资源

- 颜色资源 8 个键（两个主题共 16 处）：`GlassFillStrongBrush`、`AccentGlowBrush`、
  `RatingAgainSoftBrush` / `RatingHardSoftBrush` / `RatingEasySoftBrush`、`AppCanvasBrush`、
  `MutedTextBrush`、`SidebarBrush`
- 样式 6 个：`DisplayText`、`TitleText`（Typography）· `GlassTileStyle`、`PlaneTileStyle`（Materials）·
  `NavFooterButtonStyle`（Navigation）
- `MaterialHelper.BackdropTintOpacity`（已无人调用）
- `CardEditorViewModel` 的 `headerText` / `hintText` / `metaText` / `hasMeta` 四个属性（页面标题删除后无人绑定）

保留：`SystemControlFocusVisual*`（框架默认焦点框读它）、`LiquidRimLayerStyle`（面板代码按名字取）、
`CardBorder` / `ChipBorder`（契约里的兼容键）、`PlaneRowStyle`（首页在用）。

### 停掉被盖住的系统材质

窗口背景层在两个主题下都是不透明的纯色画布，而系统材质（Acrylic / Mica）**每帧仍在合成一整窗模糊**，
结果被完全盖住 —— 纯浪费。改动：

- `MaterialHelper.Apply` 不再安装系统材质，只探测系统开关（透明效果 / 高对比度 / 动画）；
  `BackdropLevel` 枚举、`Current`、`CurrentName` / `CurrentDescription`、`Supports*` 探测一并删除
- 内容边缘模糊（`ScrollEdgeBlur`）的门槛从「材质档次」改成「系统透明效果是否开启」，
  保证模糊还在
- 设置页那一行从「系统材质」改成「窗口背景」，文字改为「纯色画布 · 系统材质未启用」

### 验证

编译 0 警告 0 错误，94 个测试全绿；死代码复查只剩上面列出的「保留项」。
**未实机复核**：需要确认内容边缘模糊还在（滚动时上下两条边仍然渐进模糊）、
设置页那行文字正常、窗口四角与阴影没有异常。


## 26. 第二十一轮：帧时间实测（31ms 是显示通路的节奏，不是应用成本）

**诉求**：卡顿。先加探针量清楚，再决定改哪一层 —— 不凭感觉砍效果。

### 探针（`Helpers/FrameProbe.cs`）

设 `EBBINGHAUS_PERF_LOG=1` 启动时启用，默认什么都不做。启用后：

- 慢帧（两帧间隔 > 20ms）连同「当时在跑什么」逐条写进 `%LOCALAPPDATA%\Ebbinghaus\perf.log`；
- 每 5 秒按标签汇总一次**全部帧**的间隔分布（桶 = ≤17 / 18-25 / 26-34 / 35-50 / >50 ms）；
- 标签覆盖 `wheel` / `press` / `scroll` / `theme` / `nav-capsule` / `page-enter` / `enter` / `fill` / `countup`，
  超过 600ms 没人重新打标签就记成 `idle`；
- 日志头部写清构建配置、架构、系统版本与当前开关；运行中把真折射是否启用、窗口尺寸、缩放、
  **所在显示器的工作区**与主题变化作为带时间戳的说明行追加进去（`FrameProbe.Note`）——
  一份日志自己就能说明是在什么条件下量的。

### 实测结论（12-13，自包含 Release 构建）

空闲时每帧间隔恒定 31–32ms（160 帧 / 5 秒 = 32fps）。**逐层关掉再测，帧间隔纹丝不动**：

| 配置 | 平均帧间隔 |
| --- | --- |
| 全部开启（基线） | 31.48 ms |
| 无真折射（退回亚克力机身） | 31.40 ms |
| 无投影 | 31.40 ms |
| 无边缘模糊 | 31.44 ms |
| **无玻璃机身**（面板只剩描边，没有任何读背景的画刷） | 31.48 ms |
| **窗口缩到 624×391**（像素少 4.4 倍） | 31.44 ms |

进程 CPU 占用 0.2–0.4% 单核。帧间隔与内容、窗口大小都无关 → **它由显示通路决定**：
这台机器的桌面只有一个 1920×1080 的显示区，且挂着向日葵 / ToDesk / AnyViewer / MuMu 四个虚拟显示器驱动。

**所以「整窗每帧成本 31ms、超 16.7ms 预算」是测量假象** —— 应用没有掉出通路的节奏。
注意探针量的是**帧间隔**（节奏）不是**渲染成本**：通路给 32Hz 时，每帧花 1ms 还是 30ms 看起来一样。
要量余量得上 GPU 计时，或换一块高刷新率的屏。

### 应用侧真正量得到的尖峰

- 启动首帧 2.4–3.7s（`page-enter`）：窗口创建 + 数据初始化 + 首屏布局，一次性。
- 启动 5.5s 后 `SettleGlassAsync` 故意翻转一次主题让玻璃重抓背景 → 那几帧 72–355ms。

### 诊断开关（`Helpers/PerfSwitches.cs`）

默认全部不生效，发布版不会设，行为与平时完全一致：

| 环境变量 | 作用 |
| --- | --- |
| `EBBINGHAUS_NO_GLASS=1` | 关掉真折射画刷（面板退回降级玻璃） |
| `EBBINGHAUS_NO_SHADOW=1` | 关掉所有面板的投影 |
| `EBBINGHAUS_NO_EDGE_BLUR=1` | 关掉内容上下两条边的渐进模糊 |
| `EBBINGHAUS_NO_GLASS_BODY=1` | 连降级机身也不画，面板只剩描边 |
| `EBBINGHAUS_WINDOW=宽x高` | 启动窗口尺寸（默认 1320×880） |
| `EBBINGHAUS_WINDOW_ON=largest` | 把窗口挪到工作区最大的那块屏 |

（`NO_GLASS` 单独测不出差别的原因：降级机身 `GlassFillBrush` 本身就是亚克力，一样要读背景。）
