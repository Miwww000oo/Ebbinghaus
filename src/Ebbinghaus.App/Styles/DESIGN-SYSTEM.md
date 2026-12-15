# Ebbinghaus · Liquid Glass 设计系统（契约文档）

> 本文件是 Lead 与各页面负责人之间的**唯一契约**。页面 XAML 只允许使用下面列出的资源键。
> Styles/*.xaml 由 Lead 负责编写，所有页面**不得**修改 Styles、App.xaml、MainWindow。
> 只改写自己负责的 Views\*.xaml，**保持所有 x:Name、Binding 路径、Click/SelectionChanged 等事件名不变**。
> 不要运行 dotnet build / 不要打包：集成构建由 Lead 统一负责。

## 1. 三层结构与材质分配

| 层 | 用途 | 材质 |
| --- | --- | --- |
| 背景层 | 窗口底色 | 浅色**浅灰** `#E6E7EA` · 深色**深灰** `#1B1C1F`。都不用极端值（不纯白、不纯黑），不放色块、不放光带、不透桌面，**也不装系统材质**（Acrylic / Mica 装上只会被不透明背景层完全盖住） |
| 玻璃交互层 | 导航、工具栏、按钮、可点的列表行、弹层 | LiquidGlassPanel（真折射玻璃机身，探测不通过时退回 Acrylic 机身 + 装饰层） |
| 内容层 | 卡片正文、指标块、图表、表单、预览 | 中性灰内容底（`ContentSurfaceBrush` / `ContentSurfaceAltBrush`），不是玻璃 |

**背景是纯色，颜色只留给有含义的东西**（强调色、评分色、选中态）。背景不再提供氛围，
眼睛一眼就知道该看哪。代价是玻璃读不出折射 —— 底上折射一块灰还是灰，
所以**玻璃靠三件事显形：机身比背景亮一层 + 边缘压暗（中性深色细边）+ 投影**：
真实玻璃板放在纸上就是这样。三者缺一样，浅色下玻璃就隐形（见第 24 节）。

**两个主题同一条亮度阶梯：一层比一层亮**：

| 层 | 资源键 | 浅色 | 深色 |
| --- | --- | --- | --- |
| 背景 | `CanvasFallbackBrush` | `#E6E7EA` | `#1B1C1F` |
| 卡片 | `ContentSurfaceBrush` | `#F1F2F4` | `#24262A` |
| 内嵌块（卡内再一层） | `ContentSurfaceAltBrush` | `#F8F9FA` | `#2D2F34` |
| 半屏面板 | `PanelSurfaceBrush` | `#FFFFFF` | `#363940` |

「半屏面板」= `HeroPanelStyle`（hero、复习大卡、完成面板、空状态面板）。新加大面板一律用 `HeroPanelStyle`，
不要拿 `ContentCardStyle` 顶 —— 那样会暗一层，层级就塌了。

**对比度硬指标**：**两个主题**下每一个前景色对每一层底都 **≥ 4.5:1**，而且是按「按下叠层最坏情况」验的
（叠层会改掉文字背后的底，静态达标不够）。改颜色后必须用脚本重算，不要目测。

**悬停不再有任何反馈**：按钮、玻璃面板、导航项、列表行一律不动 —— 没有淡入、没有边缘光、没有扫光、
没有指针跟随光、没有浮起。按下与松手的反馈保留（那不是悬停）。新加控件不要再写悬停动画。
正因为这条，评分提示行**不能再用 `Opacity` 压暗**（72% 透明度物理上只有 2.9–3.8:1），
层级改由字号承担。

**玻璃是交互层的信号：看到玻璃，就知道这一层能点；底下才是内容。**

所以内容一律落在实心底上（`IsGlass="False"`），不要给内容容器开玻璃 —— 内容冒充可点会把这个信号废掉。
反过来，凡是可以点的东西都要给玻璃：导航、工具栏、按钮、可点的列表行、标签 chip、标题胶囊、弹层。

**开关与滑杆**：平时是普通控件，按住 / 拖动的那一刻才亮起玻璃，松手恢复原样
（`glass:PressGlass.IsEnabled="True"`）。它们本来就该「平时不亮」——玻璃一亮就是「我在操作它」。

**玻璃着色只认 `TintBrush`**：容器样式统一设成 `GlassTintBrush`（浅色 90% 白、深色 10% 白，
把玻璃机身抬到比背景亮一层）。**着色画刷必须是实色或亚克力** —— 渐变会被当成「不染色」，
玻璃就成了完全透明的一块，在平涂底色上等于隐形（按钮机身 `GlassButtonFillBrush` 踩过这个坑）。
页面不要自己给面板加 `TintBrush`，也不要把 `Background` 换成近实心的纯色。

**字重全站下调过一档**：原来显式 `SemiBold` 的地方现在是 `Medium`，其余文字由 `Normal` 降为 `Light`
（`App.xaml` 的全局隐式 `TextBlock` 样式 + 各文字样式里的显式 Setter）。新加文字不要再写 `SemiBold`。

## 2. 画笔（Brushes，见 Styles/Colors.xaml）

背景（`MainWindow.BackdropLayer` 用，页面不要直接引用）：
- `CanvasFallbackBrush` 窗口底色：浅色浅灰 `#E6E7EA`，深色深灰 `#1B1C1F`
- `AmbientBrush1` … `AmbientBrush6` / `AmbientBandBrush` / `AmbientBandTintBrush`：
  **两个主题下全部是透明**（整层 `AmbientLayer` 直接 `Collapsed`）
- **不要再往背景里加颜色**：背景一有颜色，眼睛就不知道该看哪了

玻璃层：
- `GlassFillBrush` 标准玻璃填充（Acrylic，玻璃不可用时的降级机身）
- `GlassFillSubtleBrush` 次级面（导航项按下时的反馈底、预览底）：浅色是极淡的中性灰压暗，深色是 10% 白
- `GlassStrokeBrush` 玻璃的边：**浅色是中性深色细边**（左上浅、右下深，30% / 20% / 40%），
  深色是白色高光边。浅色下玻璃主要靠这圈边读得出轮廓
- `GlassButtonFillBrush` 按钮机身：与 `GlassTintBrush` 同值的实色（实色才着色，渐变不着色）
- `GlassStrokeSoftBrush` 单色弱描边（内容卡的边）

液态玻璃装饰（`LiquidGlassPanelTemplate` 内部使用，页面不要直接引用）：
- `LiquidRimBrush` 软边折射圈（几圈与机身同形的描边叠出来；**浅色下是中性深色**，白底上白色描边等于没画）
- `LiquidBevelBrush` 定向斜面光 · `LiquidPrismBrush` 棱镜色散（**浅色下已改成中性深色**，原来的青 / 品红会在白底上留两圈彩边）· `LiquidDepthBrush` 机身纵深
- `LiquidSelectionBrush` / `LiquidSelectionStrokeBrush` 导航选中胶囊
- `FocusVisualPrimaryBrush` / `FocusVisualSecondaryBrush` 键盘焦点框

内容层（**内容容器用这一套**，极浅中性灰，不带蓝调）：
- `ContentSurfaceBrush` 内容底 · `ContentSurfaceAltBrush` 次级内容底（内嵌块）· `PanelSurfaceBrush` 半屏面板底
- `CardSurfaceBrush` 图表数据点的描边，**必须跟内容底同色**，否则点会镶一圈不对的边
- `DividerBrush` 分隔线

按钮叠层与「压在彩色上的字」（**页面不要写死颜色**，每个都有深色版）：
- `ButtonPressOverlayBrush` 按下叠层。**必须压得很低**：它叠在文字背后，再深就会把文字对比度拖到 4.5 以下
  （画刷自身已带透明度，乘上动画的 10% 后只剩 2%–5%）。悬停叠层与扫光已删除
- `AccentButtonStrokeBrush` 强调按钮描边 · `OnAccentTextBrush` 强调按钮上的字
  （**深色是深字**：深色下强调色偏亮，白字只有 3.7:1）
- `BrandGradientBrush` 品牌标渐变 · `OnBrandTextBrush` 品牌标上的字
- `GlassTintBrush` 玻璃提亮（浅色 90% 白，深色 10% 白）

内容上、下边缘的渐进模糊（`glass:ScrollEdgeBlur` 专用，页面不要引用）：
- `ScrollEdgeBrush` **只是降级机身**：合成层建不起来时退回 24 条亚克力条带，条带用它。
  正常路径是真高斯模糊（Win2D + 遮罩），不碰这个画刷。
- **不要给它加 tint**：`TintOpacity` 与 `TintLuminosityOpacity` 都必须是 0。
  带一点着色，整条边就会蒙上一层灰雾，卡片下方没有内容的地方也会变成一条灰带。

文字：
- `TextPrimaryBrush` / `TextSecondaryBrush` / `TextTertiaryBrush`

强调色：
- `AccentBrush` 主强调
- `AccentSoftBrush` 强调浅底（chip、选中底、图表轨道）
- `SelectionFillBrush` 导航选中底
- `ChipFillBrush` 标签底

评分四档（复习页）与收藏状态：
- `RatingAgainBrush` / `RatingHardBrush` / `RatingGoodBrush` / `RatingEasyBrush`
- 对应浅底：`RatingGoodSoftBrush`（复习完成面板的图标底）
- `FavoriteStarBrush` 收藏实心星标（浅色 `#8A5A00`、深色 `#F7C948`，对按钮玻璃及按下叠层均 ≥ 4.75:1）

## 3. 文字（Styles/Typography.xaml）

`HeadlineText`(20) `SubheadText`(16) `BodyText`(14)
`BodySecondaryText`(13, 次色) `CaptionText`(12, 次色) `MicroText`(11, 三级色, 字距)
`MetricText`(30, 数字指标) `MonoText`(12, Consolas)

兼容键（旧页面仍可用）：`SectionTitle` `MetricValue` `MutedCaption` `TinyCaption`

版式文字（Styles/Layout.xaml，页面排版优先用这一套）：
`HeroTitleText`(30, 行高 40) `HeroNumberText`(56) `StatNumberText`(26)
`SectionTitleText`(16, 区块标题) `SectionMetaText`(12, 区块右上角说明) `StatLabelText`(12) `StatHintText`(11)

字体栈只有两个资源，`DisplayFontFamily` / `TextFontFamily`：
`Segoe UI Variable *` → `Segoe UI` → `Noto Sans SC` → `Microsoft YaHei UI`。
中文回退**固定用 Noto Sans SC**（带可变字重轴，SemiBold 有真实字面），不要改回雅黑 / 等线 /「系统默认」：
雅黑与等线只有 Regular 与 Bold，请求 SemiBold(600) 时 DirectWrite 找不到对应字面，
会退化成「常规体 + 合成粗体」，13px 下笔画密的字（如「刷」）会糊成一块黑。
新增文字样式或控件样式时必须显式 `FontFamily="{StaticResource TextFontFamily}"`；
没有显式 Style 的 TextBlock 由 App.xaml 里的隐式样式兜底。

## 4. 容器（Styles/Materials.xaml）

容器分两类，**先想清楚这一块可不可点**再选：

**玻璃（可点 / 交互层）** —— `glass:LiquidGlassPanel`，`IsGlass` 默认 true：

- `GlassPanelStyle` 侧栏导航：圆角 28，内边距 22
- `GlassToolbarStyle` 悬浮工具栏：圆角 18，内边距 14,8
- `GlassCardStyle` 弹层 / 遮罩卡片
- `TitleCapsuleStyle` 页面标题小胶囊（`GlassToolbarStyle` 的变体）：圆角 999、内边距 22,7，按标题文字收宽并居中
- `GlassFieldCapsuleStyle` **输入控件的玻璃胶囊**（`GlassToolbarStyle` 的变体）：圆角 12、内边距 2。
  把 `TextBox` / `ComboBox` 各自包成一块自己的玻璃，控件自身设 `Background="Transparent"`、
  `BorderBrush="Transparent"`、**`MinHeight="32"`**（胶囊 = 32 + 2×2 = **36**，与按钮那一排对齐）
- `GlassRowStyle` **可点的列表行**：圆角 18，内边距 14（知识库每行整行可点，所以整行是玻璃）
- `GlassChipStyle` 标签胶囊：圆角 999，内边距 9,3

**一行控件不要共用一整条工具栏玻璃**：按钮本来就自带玻璃机身，输入框 / 下拉框用
`GlassFieldCapsuleStyle` 各自包一块，控件之间留间距。玻璃粒度越细，「看到玻璃就知道能点」越准。
开关与滑杆例外 —— 它们平时不该是玻璃，按住才亮（`PressGlass`）。

**同一排的控件高度必须一致（36）**：`GlassButtonStyle` / `GlassAccentButtonStyle` / `GlassIconButtonStyle`
本来就是 36；`GlassPillButtonStyle` 自身是 30，排进按钮那一排时要单独 `MinHeight="36"`；
胶囊靠「里面控件 32 + 内边距 2」对齐。开关是例外，它保持自身高度、垂直居中。

**内容（不可点）** —— 同样是 `glass:LiquidGlassPanel`，但样式里设了 `IsGlass="False"`，
渲染成近实心底，折射、装饰层、投影全部关掉：

- `ContentCardStyle` 内容卡片（**正文默认用它**）：圆角 26，内边距 22
- `InsetCardStyle` 内嵌块（表单区块、预览、路径展示）：圆角 18，内边距 14
- `HeroPanelStyle` 整页唯一的大块焦点（Layout.xaml）：圆角 28，内边距 28
- `StatTileStyle` 指标块（Layout.xaml）：圆角 24，内边距 20,18
- 兼容键：`CardBorder`、`ChipBorder`

**手写 `LiquidGlassPanel` 必须带 Template**：样式键自带模板，页面里直接写 `<glass:LiquidGlassPanel>` 时
要显式 `Template="{StaticResource LiquidGlassPanelTemplate}"`，否则模板部件取不到，面板什么都不画。
机身在探测通过时是真折射画刷（`LiquidGlassBrush`，真实折射 + 色散 + 菲涅尔边缘光），
探测不通过时自动退回 Acrylic 机身 + 装饰层，页面不需要写分支。

**`motion:Motion.Interactive` 已删除**（悬停浮起与按下回弹整套），页面不要再挂。

**圆角一律是连续曲率，轮廓由 `glass:SquirclePath` 自己描**：面板与按钮的描边、斜面光、顶部高光、按下叠层
全部是 `SquirclePath`，它按超椭圆（`Squircle`，n = 2.8、角占位 = 1.5 × 标称半径）描轮廓，
和着色器画出来的机身同源，所以每一层都贴着机身走。写 `CornerRadius` 时把它当「标称半径」即可，
**不要再自己算胶囊圆角**：`CornerRadius="999"` 在 WinUI 里按宽高分别收圆，扁长的控件会被描成椭圆，
而 `SquirclePath` 会按实际尺寸把角占位收到短边一半以内。普通 `Border` / `Control`（没有换 `SquirclePath` 的）
挂 `glass:PillShape.IsEnabled="True"` 兜底。

`SquirclePath` 的三个几何属性：`ReferenceInset` 是机身边缘相对本元素盒子的内缩，`Offset` 是这一层相对机身边缘
往外扩的距离（两者一减才是这一层自己的内缩），`BandHeight > 0` 时只保留贴着上边的那一条带（顶部高光用）。
**装饰层不参与测量**：`SquirclePath` 的 `MeasureOverride` 恒返回 0，轮廓按排版给的尺寸重画，
所以往模板里加装饰层不会撑大控件的期望尺寸（早期把扫光层写死 `Width="150"` 曾把所有玻璃按钮的最小宽度
撑到 150px）。

**内容上、下两条边的渐进模糊**（`Controls/ScrollEdgeBlur.cs`，只在 `MainWindow` 里放一个，页面不要自己加）：
底部进来的内容由模糊渐渐变清楚，顶部滚出的内容由清楚渐渐变模糊；页面到顶 / 到底时对应那条边淡出。
模糊是真的高斯模糊：每条边叠三层不同半径（2.5 / 7 / 16）的 Win2D `GaussianBlurEffect`，
各用一条纵向渐变遮罩在相邻两层之间过渡，越靠边越糊、内容始终看得见形状。
模糊带在贴边那头由 0 拉到满强度（`OuterRamp = 10`），所以 `MainWindow` 里它的负外边距（-12）不能改小。
**不要改用 `LiquidGlassBrush`**：它的原生运行时读不了「背后还有另一块真折射玻璃」的区域，
带子一到卡片上面就整片失效（详见 `docs/DESIGN-LIQUID-GLASS.md` §17）。
它只接管**页面根是 `ScrollViewer`** 的页面（首页 / 统计 / 设置）；根是 `Grid` 的页面
（知识库 / 今日复习 / 学习日历，内容在卡片内部滚动）两条边保持隐藏。
页面要的是整页滚动时，把根写成 `ScrollViewer`（`PageScrollStyle`）即可，两条边会自动跟上。

## 5. 控件（Styles/Controls.xaml）

- `GlassButtonStyle` 标准玻璃按钮
- `GlassAccentButtonStyle` 主行动按钮（强调）
- `GlassIconButtonStyle` 圆形图标按钮（36x36）
- `GlassPillButtonStyle` 胶囊次级按钮
- `RatingButtonStyle` 复习评分按钮（宽 100+，配 Tag 用 `Rating*Brush`）
- `GlassTextBoxStyle` / `GlassComboBoxStyle` 表单控件
- `GlassButtonTemplate` 只剩按压底一层装饰（`glass:SquirclePath`，期望尺寸恒为 0，不会撑大控件）；
  悬停边、悬停叠层、扫光都已删除，`Controls/GlareSweep.cs` 也已删除
- 按钮机身是同一块真折射玻璃（`BodyBrightness="0"`、`RefThickness="12"`、`RefFresnelRange="16"`、`GlareRange="18"`）：
  提亮会让浅色背景上的按钮糊成白板，折射带按面板的默认值会把四十来像素高的按钮整块弯成一团。
  页面不要自己再套一层玻璃机身，轮廓靠着色器边缘光 + 1px `GlassStrokeBrush`
- 按钮的着色取自 `Background`（模板里 `TintBrush="{TemplateBinding Background}"`）：
  次级 / 图标 / 胶囊 / 评分按钮的 `GlassButtonFillBrush` 是渐变画刷 → 无色透明；
  主行动按钮的 `AccentGlassBrush` 是纯色 → 保留着色（白字对比度需要）。换填充画刷时留意这一点
- `SlimProgressBarStyle` 5px 细进度条
- `ChipTextStyle` 标签文字（配 `GlassChipStyle` 用）
- 兼容：`AccentButtonStyle`（WinUI 内置，仍可用）

**开关与滑杆：按下才变玻璃**（`Controls/PressGlass.cs`）

挂 `glass:PressGlass.IsEnabled="True"`：平时是普通控件，按住 / 拖动的那一刻在轨道（`ToggleSwitch`）
或滑块（`Slider`）上叠一层玻璃，松手淡出恢复原样。系统关闭动画时直接切换不淡入。

- 玻璃层不参与命中测试，位置与尺寸抄自被盖住的那一层，控件的期望尺寸不变；
- 找模板部件（`SwitchKnobBounds` / `HorizontalThumb` / `VerticalThumb`）在 `Loaded` 之后的低优先级回调里做，
  找不到就安静地什么都不做 —— 部件名是 WinUI 模板的实现细节，变了不该让页面崩。

## 6. 版式（Styles/Layout.xaml）

三条硬规则：

1. **一屏一个焦点**：每页最多一块 `HeroPanelStyle`（大内容块），其余内容一律降到 `StatTileStyle` / `ContentCardStyle`。
2. **玻璃只给可点的东西**：导航、工具栏、按钮、可点的行、弹层是玻璃；内容一律近实心。
   内容块不要开 `IsGlass`（`motion:Motion.Interactive` 已删除，没有可挂的了）。
3. **间距只用 4 / 8 / 12 / 16 / 20 / 28**，页面外边距统一 `PageMargin`（28,24,28,28）。

骨架与容器：

- `PageScrollStyle`（ScrollViewer，自带 `PageMargin`）· `PageGridStyle`（Grid，自带 `PageMargin`）
- `HeroPanelStyle` 整页唯一的大玻璃：圆角 28，内边距 28
- `StatTileStyle` 玻璃指标块：圆角 24，内边距 20,18
- `IconBadgeStyle` / `IconBadgeGlyphStyle` 指标块左上角的图标底与图标
- `HairlineStyle` 1px 分隔线

复习页：卡片和评分条放在同一个 `MaxWidth=860 / MinWidth=640` 的容器里，两者永远等宽
（分开摆时评分条会按内容收缩，比卡片窄一截）。

趋势图：`glass:TrendLineChart`（`Controls/TrendLineChart.xaml(.cs)`），页面只给高度并绑定
`ItemsSource="{Binding Trend}"`（`DayBar` 集合）。控件自己按「容器宽度 ÷ 条目数」等分列、
用 Catmull-Rom 样条画平滑曲线、填充强调色渐变面积、画带描边的数据点与数值 / 日期标签，
数据到位后从左到右画线；配色全部取自 `AccentBrush` / `CardSurfaceBrush` / `DividerBrush` 与
`StatLabelText` 样式，页面不需要再写尺寸计算或主题判断。