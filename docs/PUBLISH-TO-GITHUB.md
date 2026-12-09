# 发布到 GitHub 的完整方案

## 一、先决策：用什么形式分发

| 形式 | 用户要做什么 | 证书 | 自动更新 | 适合 |
| --- | --- | --- | --- | --- |
| **绿色版 zip**（推荐先用） | 解压双击 exe | 不需要 | 无（手动下新版） | 个人/小范围，GitHub Release 直发 |
| 自签 MSIX | 先信任 .cer 再装 | 自签 | 可用 .appinstaller | 内测、同事机器 |
| 受信证书 MSIX | 双击安装 | OV/EV/Trusted Signing | 可用 | 对外正式分发 |
| Microsoft Store | 商店点安装 | 商店签名 | 商店负责 | 面向普通用户 |
| winget | `winget install` | 跟随包本身 | winget 升级 | 已有一定用户量 |

**本机实测结论（2026-12-09）**：修掉 `App.xaml` 缺 `XamlControlsResources` 的问题后，
`WindowsPackageType=None` 的绿色版发布**可以正常启动**（进程存活、窗口正常、无错误日志）。
所以 GitHub 上最省事、且不牵扯证书争议的路线是：**主发绿色版 zip，MSIX 作为可选附加资产**。

## 二、证书这件事怎么解决

### 2.1 绝对不能做的

- ❌ 把 `ebbinghaus-dev.pfx` 提交进仓库：私钥一经公开，任何人都能签出「与你同 Publisher 身份」的包，
  等于身份被永久冒用（证书链、Publisher 名、包名都可复制）。
- ❌ 把密码写进 workflow、`.ps1`、README。只能进 GitHub Secrets。

### 2.2 三条可选路线

**A. 自签（零成本）**
```powershell
New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=你的标识" `
  -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(5)
```
- 把 **.cer 公钥**放进仓库（`certs/dev-signing.cer`），README 写明「需手动信任」；
- 用户侧要执行一次 `Import-Certificate ... Cert:\LocalMachine\TrustedPeople`（需管理员）；
- 仅适合内测，不适合陌生用户。

**B. Azure Trusted Signing（推荐的正式方案）**
- 微软官方托管签名服务，无需自购证书硬件，个人开发者也可申请；
- CI 用 OIDC 联邦凭据，**不需要把证书做成文件塞进 secret**；
- 按签名次数计费，成本远低于 OV 证书。

**C. OV / EV 代码签名证书**
- 要过组织/个人身份审核，证书在云 HSM 或硬件 token 里；
- EV 证书在部分场景能更快建立 SmartScreen 信誉。
## 三、Publisher 与证书必须严格对应

`Package.appxmanifest` 里：

```xml
<Identity Name="Ebbinghaus.App" Publisher="CN=你的标识" Version="1.0.0.3" />
```

- `Publisher` 必须与签名证书 Subject **逐字一致**，否则安装报 `0x80073CF3` / 证书不匹配；
- 换证书就等于换身份，老版本无法覆盖升级（用户要卸载重装）；
- 所以：**先把 Publisher 名字定下来，再申请证书**。若走 Microsoft Store，Publisher 用 Partner Center 分配的身份。

## 四、CI 怎么做（仓库已带现成 workflow）

| 文件 | 触发 | 作用 |
| --- | --- | --- |
| `.github/workflows/ci.yml` | push / PR | 还原、构建三层、跑 85 个测试、上传 trx |
| `.github/workflows/release.yml` | 打 `v*` tag | 发布绿色版 zip + MSIX（有 secret 才签名）+ appinstaller + 建 Release |

### 4.1 需要在仓库配置的 Secrets

| Secret | 内容 | 用途 |
| --- | --- | --- |
| `SIGNING_PFX_BASE64` | pfx 的 base64（`[Convert]::ToBase64String([IO.File]::ReadAllBytes("x.pfx"))`） | 签名 MSIX |
| `SIGNING_PFX_PASSWORD` | pfx 口令 | 同上 |

没配 secret 时 workflow 不会失败，只是产出未签名包（脚本里用 `steps.cert.outputs.signed` 控制）。

### 4.2 发一次版的完整流程

```powershell
# 1) 改版本：打 tag 即可，workflow 会把 tag 写进包清单
git tag v1.0.0.4
git push origin v1.0.0.4
# 2) GitHub Actions 自动产出：
#    Ebbinghaus-1.0.0.4-win-x64-portable.zip   （主推）
#    Ebbinghaus-1.0.0.4-x64.msix               （有 secret 时才签名）
#    Ebbinghaus.appinstaller                   （自动更新入口）
```

### 4.3 签名必须带时间戳

```powershell
signtool sign /fd SHA256 /td SHA256 /tr http://timestamp.digicert.com `
  /f signing.pfx /p $env:PFX_PASSWORD app.msix
```

带时间戳后，即使证书过期，**已经发出去的包仍然有效**；不带时间戳的包会在证书到期当天集体失效。
## 五、自动更新（MSIX 才有）

`.appinstaller` 指向固定的 latest 下载地址，用户装一次之后由 App Installer 负责升级：

```xml
<AppInstaller Uri="https://github.com/USER/REPO/releases/latest/download/Ebbinghaus-1.0.0.4-x64.msix" ...>
  <MainPackage Name="Ebbinghaus.App" Version="1.0.0.4" Publisher="CN=你的标识"
               ProcessorArchitecture="x64"
               Uri="https://github.com/USER/REPO/releases/latest/download/Ebbinghaus-1.0.0.4-x64.msix" />
  <UpdateSettings><OnLaunch HoursBetweenUpdateChecks="12" /><AutomaticBackgroundTask /></UpdateSettings>
</AppInstaller>
```

要点：
- 资产文件名必须**随版本变化**并同步更新 appinstaller 里的 URL，否则 `latest/download` 永远指向老包；
- 版本号必须递增（四段式），否则 App Installer 认为没更新；
- 绿色版没有自动更新，靠 README 提示 + Release 订阅。

## 六、winget 与 Microsoft Store

**winget**（`microsoft/winget-pkgs` 提 PR）：
```yaml
PackageIdentifier: YourName.Ebbinghaus
PackageVersion: 1.0.0.4
Installers:
  - Architecture: x64
    InstallerType: zip          # 绿色版用 zip
    NestedInstallerType: portable
    NestedInstallerFiles:
      - RelativeFilePath: Ebbinghaus.App.exe
        PortableCommandAlias: ebbinghaus
    InstallerUrl: https://github.com/USER/REPO/releases/download/v1.0.0.4/Ebbinghaus-1.0.0.4-win-x64-portable.zip
    InstallerSha256: <zip 的 sha256>
```
`InstallerType` 也可用 `msix`（需要包已签名且证书受信任）。

**Microsoft Store**：注册开发者账号 → 在 Partner Center 上传 msix → 商店用自己的证书重签 →
用户端无需信任任何证书，还自带更新。代价是审核与账号成本。

## 七、发布前 checklist

- [ ] `.gitignore` 已排除 `*.pfx` / `out/` / `AppPackages/`（仓库已配）
- [ ] 私钥只存在于 GitHub Secrets 或本机，**没有出现在任何提交历史里**
      （若曾误提交：立刻作废该证书并 `git filter-repo` 清理历史）
- [ ] `Package.appxmanifest` 的 `Publisher` 与签名证书 Subject 一致
- [ ] 版本号四段式且递增
- [ ] 签名命令带 `/tr` 时间戳
- [ ] Release 说明写清「绿色版 vs MSIX」「要不要信任证书」
- [ ] 真机跑一次：安装 → 启动 → 建卡 → 复习 → 备份 → 卸载
- [ ] 绿色版解压后能直接启动（本仓库已实测通过）

## 八、这个项目现在的状态

- 源码 115 个文件、85 个测试全绿，`dotnet build` 0 警告 0 错误；
- 本机已用自签证书走通「打包 → 签名 → 安装 → 启动 → 交互」全链路；
- 仓库里已有 ci.yml / release.yml，推到 GitHub 后配 2 个 secret 就能自动发版；
- 证书与安装包在 `out/dist/`（已被 git 忽略），需要时自行上传或改用 Trusted Signing。
## 九、本次真正跑通 CI 踩到的坑（已修，务必保留这些配置）

| 现象 | 根因 | 修法 |
| --- | --- | --- |
| restore 在 50ms 内失败，报 `MSB4181 RestoreTask returned false but did not log an error`，没有任何 NU 错误 | GitHub runner 自带的 .NET SDK 10.0.4xx 对「项目级 restore」有缺陷（解决方案级正常） | `global.json` 锁 `{ "version": "10.0.201", "rollForward": "latestPatch" }`，并在 workflow 里 `dotnet-version: '10.0.201'` |
| 打包报 `'v1.0.0.5' is not a valid version string` | workflow 里 `env: VERSION: ${{ github.ref_name }}` 被 MSBuild 当作程序集版本属性 | 环境变量改名 `TAG_NAME`，版本单独算成四段 `APP_PACKAGE_VERSION` |
| 测试步骤 `dotnet test --no-build` 失败 | 构建步骤只 build 了 src 三个项目，测试项目没构建 | 去掉 `--no-build`，让 `dotnet test` 自己构建 |
| 空仓库调 `POST /git/blobs` 返回 409 `Git Repository is empty` | Git Data API 要求仓库至少有一个 commit | 先用 Contents API PUT 一个文件（如 `.gitattributes`）建立初始提交，再走 blob→tree→commit→ref |
| `git push` 报 `Recv failure: Connection was reset` | 当前网络对 GitHub 的 git 智能 HTTP 不稳定（API 正常） | 改用 Git Data API 上传；能直连时首选普通 `git push` |
| `Invoke-RestMethod` 上传 96MB 资产失败 | 大 body 通过 PowerShell 内存流容易断 | 改用 `curl.exe --data-binary "@file" --retry 3` |

另外两个**只有真跑才会暴露**的前端坑（已在 1.0.0.3 修）：

1. `App.xaml` 必须合并 `XamlControlsResources`，否则所有内置控件样式缺失，启动直接 `XamlParseException`；
2. `AccentFillColorDefaultBrush` 是 WinUI 2 的资源键，WinUI 3 里不存在，要用 `SystemAccentColor` 或写死色值。