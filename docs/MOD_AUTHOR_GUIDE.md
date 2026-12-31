# Mod 作者接入指南 / Mod Author Integration Guide

**LC2 Mod Manager** 为《失落城堡 2》Mod 作者提供**零侵入、分层兼容**的接入方式，无需引用管理器 DLL 或编写任何额外 C# 代码。

> **协议说明**：`manifest.json`（Thunderstore / r2modman 通用格式）、`lc2mod.json` 与 `registry/mods.json` 的 JSON 字段格式及 [JSON Schema](../schemas/) 可自由使用，无论你的 Mod 采用 MIT、GPL、CC 还是其他许可协议，都可以放心接入。

---

## 一、三级兼容机制（零改造成本优先）

管理器按以下优先级自动识别 Mod 元数据、封面图与依赖关系：

| 层级 | 文件 | 说明 |
| :--- | :--- | :--- |
| **Tier 0（零配置）** | 无清单文件 | 直接读取 GitHub Release、README 首张真实截图以及 `.dll` 文件版本信息与 `[BepInDependency]` 特性 |
| **Tier 1（行业标准）** | `manifest.json` + `icon.png` | 原生兼容 **Thunderstore / r2modman / Gale** 通用包格式，自动读取名称、版本、简介、官网链接、图标与依赖 |
| **Tier 2（可选增强）** | `lc2mod.json` | 在基础信息之外补充中英文双语名称/简介、联机安全标记、互斥冲突规则以及 Config 中文标签 |

> 当压缩包或仓库同时存在 `lc2mod.json` 与 `manifest.json` 时，**优先使用 `lc2mod.json`**；没有 `lc2mod.json` 时自动回退到标准 `manifest.json` 与 `icon.png`。

---

## 二、Tier 1：使用通用 `manifest.json` + `icon.png`（推荐跨平台作者）

如果你已经为 Thunderstore / r2modman 或其他管理器维护了标准的 `manifest.json` 和 `icon.png`，**无需做任何改动**，直接放在以下位置即可被自动识别：
1. **Mod 压缩包根目录或插件文件夹内**（安装时会自动缓存 `icon.png` 作为已安装卡片封面）；
2. **GitHub 仓库根目录（`main` 或 `master` 分支）**（在线商店浏览时自动拉取并展示）。

### 标准示例

```json
{
  "name": "LC2ArmorHud",
  "version_number": "1.2.0",
  "website_url": "https://github.com/YourName/LC2ArmorHud",
  "description": "Real-time armor stack HUD overlay for Lost Castle 2.",
  "dependencies": [
    "BepInEx-BepInExPack_IL2CPP-6.0.794",
    "baixiaoxiao831-LC2_ModSettings-0.1.11"
  ]
}
```

### 自动识别规则
- `website_url` 为 GitHub 链接时会自动提取仓库 owner 作为默认作者名；
- `BepInEx-BepInExPack_IL2CPP-<version>` 会自动识别为 BepInEx 6 框架依赖并在详情抽屉中提示建议版本，**不会误报缺失插件**；
- 其他 `Author-Package-Version` 依赖会按包名规范化匹配已安装模组与在线商店条目，用于依赖提示与兼容性检测；
- 非 Mod 的清单文件（例如包含 `manifest_version` 的浏览器扩展或包含 `start_url` / `short_name` 的 PWA 清单）会被自动忽略。

---

## 三、Tier 2：添加可选增强清单 `lc2mod.json`

如需提供中英文双语名称/简介、联机安全标识、互斥冲突声明或 Config 编辑器友好中文标签，可添加 `lc2mod.json`（已提供标准 JSON Schema：[`schemas/lc2mod.schema.json`](../schemas/lc2mod.schema.json)）。

### 完整示例

```json
{
  "$schema": "https://raw.githubusercontent.com/wilfredsanders23-ops/LC2ModManager/main/schemas/lc2mod.schema.json",
  "schema": 1,
  "id": "author.MyAwesomeMod",
  "name": "My Awesome Mod",
  "name_zh": "我的超实用模组",
  "author": "YourName",
  "version": "1.0.0",
  "summary": "Brief English description shown in the store.",
  "summary_zh": "显示在在线商店和已安装列表中的中文简介。",
  "websiteUrl": "https://github.com/YourName/MyAwesomeMod",
  "categories": ["hud", "coop-safe"],
  "coopSafe": true,
  "cover": "assets/preview.png",
  "configFile": "author.myawesomemod.cfg",
  "dependencies": [
    "BepInEx>=6.0.0-be.794",
    "github:baixiaoxiao831/LC2-ModSettings"
  ],
  "conflicts": [
    "nexus:99"
  ],
  "configSections": {
    "General": "常规设置"
  },
  "configLabels": {
    "General.Enabled": {
      "zh": "启用模组",
      "en": "Enable Mod",
      "desc_zh": "控制是否开启此模组功能",
      "desc_en": "Toggle this mod feature"
    }
  }
}
```

### 字段说明

| 字段 | 说明 |
| :--- | :--- |
| `$schema` | 可选，指向 [`schemas/lc2mod.schema.json`](../schemas/lc2mod.schema.json) 以获得编辑器自动补全与校验 |
| `schema` | 清单版本，当前固定为 `1` |
| `id` | 推荐填写 BepInEx 插件 GUID 或 `作者.模组名`，用于去重与冲突检测 |
| `name` / `name_zh` | 英文 / 中文展示名称 |
| `summary` / `summary_zh` | 英文 / 中文简介 |
| `websiteUrl` | 可选，项目主页或仓库链接（兼容 `manifest.json` 的 `website_url`） |
| `categories` | 分类标签数组，支持：`hud`、`gameplay`、`coop-safe`、`tool`、`visual`（也可用单字符串 `category`） |
| `coopSafe` | `true` = 仅客户端安全联机；`false` = 建议单人或同款联机使用 |
| `cover` | 仓库/压缩包相对路径图片（如 `assets/preview.png`）或外链 `https://...`（不会抓取 GitHub 默认头像） |
| `configFile` | 对应的 BepInEx 配置文件名（如 `author.mod.cfg`），用于在 Config 编辑器显示友好标题 |
| `dependencies` | 依赖列表，支持 `BepInEx>=版本号`、`github:owner/repo`、`nexus:ModID`、Thunderstore `Author-Package-Version` 或插件 GUID |
| `conflicts` | 互斥模组列表，格式同 `dependencies`；启用时会在「兼容性检测」中提示警告 |
| `configSections` | Config 分区中文名映射（优先级高于内置词典） |
| `configLabels` | Config 参数中英文标签与说明（格式为 `"Section.Key"`，提供后不再触发机翻） |

---

## 四、提交 GitHub Mod 到远端在线商店（`registry/mods.json`）

管理器启动时会自动拉取仓库中的 [`registry/mods.json`](../registry/mods.json)（校验规则见 [`schemas/registry.schema.json`](../schemas/registry.schema.json)），**无需用户更新管理器客户端**，所有旧版本玩家都能立即看到新收录的 Mod。

### 收录条件
1. 仓库已在 GitHub **公开发布 Release**，并附带可直接安装的 `.zip` / `.7z` / `.rar` / `.dll` 资产；
2. 不包含恶意代码、不绕过游戏 DRM / 未购买 DLC。

### 提交方式
向本仓库提交 **Pull Request**（修改 `registry/mods.json` 添加一项）或新建 **Issue** 留言你的仓库地址即可：

```json
{
  "repo": "YourName/YourRepo",
  "name": "中文展示名",
  "name_en": "English Display Name",
  "author": "YourName",
  "summary_zh": "一句话中文简介",
  "summary_en": "One-line English summary",
  "categories": ["hud", "coop-safe"],
  "coopSafe": true
}
```

---

## 五、`lc2mm://` 一键安装与方案分享链接（免费纯本机协议）

用户只需在管理器「设置 → 在线下载与 Nexus Mods 账号」中点击一次 **「注册 `lc2mm://` 协议」**（纯本机 `HKCU` 注册表项，无需管理员权限或域名/服务器），即可直接响应以下链接：

| 场景 | 链接格式 |
| :--- | :--- |
| 打开管理器 | `lc2mm://open` |
| 一键安装 GitHub Mod 最新 Release | `lc2mm://install/github/<owner>/<repo>` |
| 定位并打开 Nexus Mod 详情抽屉 | `lc2mm://install/nexus/<modId>` |
| 一键导入联机方案（含 GitHub Mod 自动补装提示） | `lc2mm://preset/<base64url>` |

你也可以在管理器右侧 **Mod 详情抽屉**点击 **「复制链接」**，或在 **「导出方案」**弹窗中点击 **「复制一键链接」**快速生成。
