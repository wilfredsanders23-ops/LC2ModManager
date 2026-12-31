# LC2 Mod Manager

[![Release](https://img.shields.io/github/v/release/wilfredsanders23-ops/LC2ModManager?label=Release&color=4f8cff)](https://github.com/wilfredsanders23-ops/LC2ModManager/releases/latest)
![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078d4)
![.NET](https://img.shields.io/badge/.NET-10%20WPF-512bd4)
[![License](https://img.shields.io/badge/License-Non--Commercial-orange)](LICENSE)

轻量、现代化的 **《失落城堡 2》(Lost Castle 2)** 源码公开（仅限非商用）模组管理器（Windows 10/11 WPF）。

A lightweight, source-available (non-commercial) mod manager for *Lost Castle 2* (Steam AppID `2445690`).

## 界面预览 / Screenshots

| 在线商店（Nexus + GitHub） | 已安装 Mod 管理 |
| :---: | :---: |
| ![在线商店](docs/screenshots/store.png) | ![已安装 Mod](docs/screenshots/installed.png) |
| **Mod 详情抽屉（Markdown / 依赖）** | **Config 可视化编辑器** |
| ![Mod 详情抽屉](docs/screenshots/detail.png) | ![Config 可视化编辑器](docs/screenshots/config.png) |

## 核心功能 / Features

- **组合启动按钮与纯净原版防呆**：一键切换 BepInEx Doorstop 加载模式；切回纯净原版时主启动按钮自动变为绿色 **`▶ 纯净原版启动`** 并翻转下拉菜单项，匹配路人联机一目了然；菜单内支持一键备份存档。
- **自动检测 Steam 游戏目录**：依次扫描运行目录、Windows 卸载表、Steam 注册表（HKCU/HKLM）、`libraryfolders.vdf`、`appmanifest_2445690.acf` 及常见磁盘目录，无需手动配置路径。
- **方案切换、`LC2P:` 分享码与 `lc2mm://` 一键链接**：保存多套启用清单，导出/导入分享码或 JSON 给好友快速同步联机配置；支持注册本机免费的 `lc2mm://` 协议，实现 GitHub Mod 一键拉取安装、Nexus Mod 定位及方案一键导入（含缺失 GitHub Mod 自动补装提示）。
- **一键游戏存档备份与安全还原**：支持同时备份 `LocalLow` 本地存档与 Steam 云存档目录（`userdata\<id>\2445690`）；还原前自动检测游戏是否运行、阻止路径穿越，并先创建一份 `pre_restore` 安全备份防止误操作。
- **在线商店（Nexus Mods + GitHub 跨源识别）**：
  - 单行分类胶囊筛选（`界面/HUD`、`玩法/数值`、`联机安全`、`工具/前置`、`外观/材质`）、隐藏外语包/过旧 Mod、`近期热门` 排序与正倒序切换，并配有清晰的空状态引导。
  - GitHub 源免登录直下最新 Release，自动抓取项目真实封面与 Star 数（无数据时隐藏）；支持远端社区清单 [`registry/mods.json`](registry/mods.json)（无需升级管理器即可同步新上架 Mod）；Nexus 源支持内置 WebView2 登录与监听下载自动安装。
  - **跨源同 Mod 自动识别**：当同一个 Mod 同时出现在 Nexus 与 GitHub 时自动关联识别为更新/覆盖，防止新旧 `.dll` 并存冲突。
- **标准元数据接入生态（`lc2mod.json` + Thunderstore `manifest.json`）**：同时兼容本项目 `lc2mod.json` 与标准 Thunderstore `manifest.json` + `icon.png`，并提供 JSON Schema（[`schemas/lc2mod.schema.json`](schemas/lc2mod.schema.json)、[`schemas/registry.schema.json`](schemas/registry.schema.json)），详见 [docs/MOD_AUTHOR_GUIDE.md](docs/MOD_AUTHOR_GUIDE.md)。
- **右侧可拖宽 Mod 详情抽屉**：支持 Markdown 标题、递增有序列表、行内代码高亮渲染，统一展示单语摘要、`更新日志` 与 `前置依赖` 就绪状态。
- **已安装页整理与兼容性检测报告**：默认已禁用沉底，支持批量启用/禁用/更新与卡片选中态高亮；检测报告采用统一深色弹窗主题，支持点击模组卡片直接跳转定位，并可在提醒卡片内一键以纯净原版启动。
- **可视化双语 Config 编辑器 & IDE 风格日志排查页**：
  - Config 编辑器自动显示 Mod 中文/友好名，支持最近修改排序、分类折叠、图形化开关、Unity 按键友好化显示（如 `1 (Alpha1)`）、未保存蓝点联动与单项撤销、以及防误触的收起式删除菜单（移入 Windows 回收站）。
  - 日志排查页支持 `Error` / `Warn` 快捷状态胶囊过滤、关键词搜索、自动换行与一键滚到底部。
- **5 分类设置页与底部状态栏快捷语言切换**：设置细分为 `常规与启动`、`游戏与框架`、`下载与协议`、`存档与数据`、`关于`；点击底部状态栏地球图标即可实时切换中/英文界面与模组/配置描述字段汉化。
- **本地下载缓存与隐私脱敏诊断**：重装/切换方案直接秒装同版本缓存；一键复制诊断信息自动对 Windows 用户名路径脱敏。

## 快速使用（玩家 / 同学开箱即用）

1. **环境要求**：Windows 10 / 11 (x64)。
   - 普通版 zip (`LC2ModManager-v*-win-x64.zip`) 需安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)；
   - 独立版 zip (`LC2ModManager-v*-standalone.zip`) 内含运行时，**无需安装任何额外运行库**，解压直接双击 `LC2ModManager.exe` 即可运行。
   - 使用内置 Nexus 登录窗口需要 Edge WebView2 Runtime（Windows 10/11 通常已自带）。
2. **首次打开**：程序会自动定位 Steam 中的《失落城堡 2》目录。若未找到，点击界面上的 **「自动检测」** 或 **「浏览选择」** 指定包含 `LostCastle2.exe` 的文件夹。
3. **安装框架与 Mod**：进入左侧 **「在线商店」**，先点击顶部置顶的 **BepInEx 6 (Unity IL2CPP x64)** 一键安装，再浏览并安装喜欢的 Mod。

## 从源码构建 / Build from Source

```powershell
# 运行单元测试（23/23）
dotnet run --project tests\LC2ModManager.Tests\LC2ModManager.Tests.csproj

# 打包发布（框架依赖版，体积小）
.\build-release.ps1

# 打包独立运行版（含 .NET 运行时，适合发给未装 .NET 10 的同学）
.\build-release.ps1 -SelfContained

# 静默离屏 UI 截图回归验收（不抢焦点、不挪鼠标、只读零副作用）
.\publish\LC2ModManager.exe --dump-ui .\ui_dump_out
```

打包产物位于 `release\` 目录。

## 给 Mod 作者 / For Mod Authors

只需在 Mod 压缩包或 GitHub 仓库根目录放置可选的 `lc2mod.json`（或标准 Thunderstore `manifest.json` + `icon.png`），或通过 PR / Issue 向 [`registry/mods.json`](registry/mods.json) 提交仓库地址，即可零代码接入 LC2 Mod Manager（元数据格式本身可自由使用，不影响 Mod 自身开源协议）。

完整字段说明、Schema 与示例请见：[docs/MOD_AUTHOR_GUIDE.md](docs/MOD_AUTHOR_GUIDE.md)。

## 许可协议、合规与免责声明 / License, Compliance & Disclaimer

- 版权与作者：`Copyright (c) 2026` [wilfredsanders23-ops](https://github.com/wilfredsanders23-ops)。
- 本项目为**非官方社区源码公开工具**，与 **Hunter Studio**（《失落城堡 2》开发商）、**Nexus Mods** 或 **BepInEx** 官方无隶属关系。
- 严格遵守 **Nexus Mods** 与 **GitHub** 服务条款：不绕过免费账号下载限制、人机验证或 API 权限；不修改游戏 DRM，不解锁任何未购买的 DLC。
- 本软件**不包含任何遥测或数据上报**。配置、登录 Cookie、缩略图与下载缓存均仅保存在本机 `%APPDATA%\LC2ModManager\`。
- 删除配置文件、清理缓存或清除登录缓存均统一**移入 Windows 回收站**，可随时还原。
- 本项目使用 **LC2ModManager Non-Commercial Source-Available License ([LICENSE](LICENSE))**：
  - 仅限个人学习、交流与非商业用途，**严禁用于任何商业用途**（包括但不限于售卖、付费整合包、商业产品集成或营利性机构使用）；
  - **明确禁止 Anthropic（Anthropic, PBC 及其关联方）以任何形式使用**本项目源码、构建产物或文档（含模型训练、微调、评估或集成）；
  - 第三方依赖库（如 SharpCompress 等）仍遵循其各自许可协议，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
