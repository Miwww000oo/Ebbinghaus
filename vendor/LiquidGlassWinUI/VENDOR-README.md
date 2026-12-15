# vendor/LiquidGlassWinUI —— 参考源码（未参与构建）

来自 https://github.com/luckyelysia/LiquidGlassWinUI （MIT，见同目录 LICENSE）。

## 为什么只放在 vendor 里，不引用进主项目

- 它要求 `TargetPlatformMinVersion = 10.0.22621.0`（Win11 22H2），而 Ebbinghaus 最低支持 Win10 1809（17763）。
- 它依赖 **Win2D 1.4.0** 与 HLSL 像素着色器（`LiquidGlass.hlsl` / `BlurH.hlsl` / `BlurV.hlsl`），
  在 Win10 与远程会话下不可用。
- 直接 `ProjectReference` 会把整个应用的最低系统要求抬到 Win11，违反"Win10 兼容"约束。

因此：**源码在此留存，供 Win11 增强档接入时使用；不加入任何 .csproj，不参与编译**。

## 它提供什么

`LiquidGlassBrush : XamlCompositionBrushBase`，可直接写进任意元素的 `Background`：

```xml
<Rectangle.Background>
  <lg:LiquidGlassBrush BlurAmount="1.93" DispersionRange="0.39" GlareAngle="-135"
                       RefFresnelFactor="21.96" RefThickness="80" ShapeRoundness="3.84" ... />
</Rectangle.Background>
```

参数覆盖：折射（`RefFactor/RefThickness/RefDispersion`）、色散（`DispersionRange`）、
菲涅耳边缘光（`RefFresnelFactor/Hardness/Range`）、镜面高光（`GlareAngle/Hardness/Convergence/Range`）、
色彩（`Brightness/Contrast/Saturation/Temperature/Vibrance`）、形状（`ShapeRadius/ShapeRoundness`）。

## 启用路径（需 Win11 22H2 实机）

1. 新建独立项目 `src/Ebbinghaus.Glass.Win11`（TFM `net10.0-windows10.0.22621.0`），引用本目录源码或 NuGet 包；
2. 在主项目里**不静态引用**它，改为运行时探测 + `Assembly.Load` 动态加载；
3. 探测失败（Win10 / RDP / 关闭透明效果）时回退 `AcrylicBrush`（现有 `MaterialHelper` 已实现）；
4. 只覆盖导航面板、顶部工具栏、按钮，内容卡片继续用 `ContentCardStyle` 近实心材质。

