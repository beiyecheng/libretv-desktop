# LibreTV Desktop（Windows 客户端）

把开源项目 [LibreTV](https://github.com/LibreSpark/LibreTV) 包成一个**原生桌面客户端**：Win32 窗口 + WebView2 内核，不套浏览器进程，附带一键部署脚本。

界面仍是 LibreTV 的网页，外面这层壳负责窗口、全屏、托盘和后台服务的生命周期。

## 特性

- **原生窗口**：Win32 窗口壳 + WebView2 内核，不是"浏览器套壳"；Per-Monitor V2 DPI 感知，150% 缩放下按物理像素渲染，文字和海报不发虚
- **自绘标题栏**：`#131B28`，与站点顶栏同色连成一条，没有系统浅色标题条；最小化 / 最大化 / 关闭都是自绘按钮
- **沉浸全屏**：播放器点全屏或按 F11 → 窗口铺满屏幕并置顶，盖住任务栏；Esc 或再点一次退出；鼠标静止 3 秒自动隐藏光标
- **窗口状态记忆**：位置、大小、是否最大化记在 `config.ini`，下次启动接着上次；换显示器 / 改缩放自动按新 DPI 重排
- **后台托管**：Next.js 服务随窗口自动启停，`127.0.0.1:8080` 只监听本机；托盘菜单可刷新页面、重启服务、看日志、退出
- **开箱可看直播**：预置 10 个公开直播源（央视/卫视 + Guovin / suxuang / aptv / zbds / et6jt3 综合源 + 港澳台海外 + IPv6 专用）；点播需自备有授权的接口

## 目录结构

```
src/LibreTVClient.cs    客户端完整源码（WinForms + WebView2，含服务托管、自绘标题栏、全屏、DPI）
scripts/deploy.ps1      一键部署：下载官方包 → 校验 → 解压 → 取 SDK → 打本地补丁 → 编译 → 建快捷方式
scripts/build.ps1       只编译（已有运行目录时用）
config.ini.example      配置模板（部署脚本会转成 GBK 写入 config.ini）
docs/使用说明.txt        交付给最终用户的说明书（窗口操作、密码与源、FAQ）
LICENSE                 MIT 许可（本仓库的客户端外壳代码）
```

## 快速开始

前置条件：

- Windows 10 / 11（x64）
- Node.js 18+（脚本会去 PATH、`C:\Program Files\nodejs` 找 `node.exe`）
- WebView2 运行时（Win11 自带；Win10 一般有，缺失时客户端会提示并回退到默认浏览器）
- .NET Framework 4.x 的 `csc.exe`（Win10/11 自带，无需装 Visual Studio）

```powershell
git clone https://github.com/beiyecheng/libretv-desktop.git
cd libretv-desktop
powershell -ExecutionPolicy Bypass -File scripts\deploy.ps1 -Dest E:\Myfile\LibreTV
```

脚本依次做这些事：

1. 下载 `libretv-2.24.0-standalone.tar.gz`（直连 GitHub，失败自动走 `ghfast.top` 镜像），校验 SHA256
2. 解压出 `.next` / `node_modules` / `public` / `server.js` 到目标目录
3. 从 NuGet 取 WebView2 SDK，放好三个 dll
4. 可选：给 bundle 打「本机免登录」补丁（`-KeepLogin` 可跳过）
5. 调 `build.ps1` 编译出 `LibreTV.exe`
6. 在桌面建「LibreTV」快捷方式

参数：

| 参数 | 说明 |
| --- | --- |
| `-Dest <路径>` | 部署目录，默认 `E:\Myfile\LibreTV` |
| `-Version <版本>` | 默认 `2.24.0` |
| `-KeepLogin` | 不打免登录补丁，保留 LibreTV 的登录框 |
| `-SkipBuild` | 只准备运行文件，不编译 |
| `-NoShortcut` | 不建桌面快捷方式 |
| `-Force` | 目标目录已有 server.js 时也重新下载解压 |

## 只编译

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -Dir E:\Myfile\LibreTV
```

需要目标目录里已有 `Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.WinForms.dll`、`WebView2Loader.dll` 和 `public\favicon.ico`。

## 配置

`config.ini` 用 GBK 编码，客户端启动时读取：

```
PORT=8080                 后台端口
HOST=127.0.0.1            仅本机；改 0.0.0.0 后局域网可访问
DEFAULT_LIVE_SOURCES=[...] 预置直播源（单行 JSON）
WINDOW_BOUNDS=左,上,宽,高   客户端自动维护
WINDOW_MAXED=0/1          客户端自动维护
```

除 `PORT` / `HOST` / `WINDOW_*` 外的键会作为环境变量传给后台服务。

## 已知限制

- **仅 x64**：编译参数写死 `/platform:x64`，依赖的 WebView2 dll 也是 x64
- **免登录补丁是版本相关的**：它按 v2.24.0 打包后的函数片段做字符串替换，升级 LibreTV 后片段可能变化，脚本找不到就跳过并在结尾提示；打补丁前会自动备份到 `.backup\`
- **不含点播源**：电影/电视剧接口请自行在有授权的前提下添加
- **仓库不含编译产物**：没有 exe、没有 `.next` / `node_modules`，都靠脚本生成

## 协议与致谢

- 本仓库只有客户端外壳代码（`src/`、`scripts/`），以 **MIT** 发布，见 [LICENSE](LICENSE)
- 界面、播放与源管理逻辑来自 [LibreSpark/LibreTV](https://github.com/LibreSpark/LibreTV)，按其 **AGPL-3.0** 授权发布；本仓库不包含、也不再分发它的代码，部署时由脚本从上游官方 Release 下载
- 直播源为第三方公开维护的 M3U 列表，版权归各电视台，仅供个人调试播放链路
- 免登录补丁只针对**自己本机单人使用**的场景；若把实例开放到局域网或公网，请保留登录框（`-KeepLogin`）
- WebView2 运行时与 SDK 由 Microsoft 提供
