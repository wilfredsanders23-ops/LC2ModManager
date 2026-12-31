# Mod 作者接入指南 / Mod Author Integration Guide

**LC2 Mod Manager** 为《失落城堡 2》Mod 作者提供**零侵入**的接入方式，无需引用管理器 DLL 或编写任何额外 C# 代码。

> **协议说明**：`lc2mod.json` 与 `registry/mods.json` 的 JSON 字段格式本身可自由使用，无论你的 Mod 采用 MIT、GPL、CC 还是其他许可协议，都可以放心接入。

---

## 一、为 Mod 添加 `lc2mod.json` 清单（可选）

将 `lc2mod.json` 放在以下任一位置即可被管理器自动识别：
1. **Mod 压缩包根目录或插件文件夹内**（安装时自动读取并保存）；
2. **GitHub 仓库根目录（`main` 或 `master` 分支）**（在线商店浏览时自动拉取并展示）。

### 完整示例

```json
{
  "schema": 1,
  "id": "author.MyAwesomeMod",
  "name": "My Awesome Mod",
  "name_zh": "我的超实用模组",
  "author": "YourName",
  "version": "1.0.0",
  "summary": "Brief English description shown in the store.",
  "summary_zh": "显示在在线商店和已安装列表中的中文简介。",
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
| `schema` | 清单版本，当前固定为 `1` |
| `id` | 推荐填写 BepInEx 插件 GUID 或 `作者.模组名`，用于去重与冲突检测 |
| `name` / `name_zh` | 英文 / 中文展示名称 |
| `summary` / `summary_zh` | 英文 / 中文简介 |
| `categories` | 分类标签数组，支持：`hud`、`gameplay`、`coop-safe`、`tool`、`visual`（也可用单字符串 `category`） |
| `coopSafe` | `true` = 仅客户端安全联机；`false` = 建议单人或同款联机使用 |
| `cover` | 仓库相对路径图片（如 `assets/preview.png`）或外链 `https://...`（不会抓取 GitHub 默认头像） |
| `configFile` | 对应的 BepInEx 配置文件名（如 `author.mod.cfg`），用于在 Config 编辑器显示友好标题 |
| `dependencies` | 依赖列表，支持 `BepInEx>=版本号`、`github:owner/repo`、`nexus:ModID` 或插件 GUID |
| `conflicts` | 互斥模组列表，格式同 `dependencies`；启用时会在「兼容性检测」中提示警告 |
| `configSections` | Config 分区中文名映射（优先级高于内置词典） |
| `configLabels` | Config 参数中英文标签与说明（格式为 `"Section.Key"`，提供后不再触发机翻） |

---

## 二、提交 GitHub Mod 到远端在线商店（`registry/mods.json`）

管理器启动时会自动拉取仓库中的 [`registry/mods.json`](../registry/mods.json)，**无需用户更新管理器客户端**，所有旧版本玩家都能立即看到新收录的 Mod。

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

## 三、`lc2mm://` 一键安装与方案分享链接（免费纯本机协议）

用户只需在管理器「设置 → 在线下载与 Nexus Mods 账号」中点击一次 **「注册 `lc2mm://` 协议」**（纯本机 `HKCU` 注册表项，无需管理员权限或域名/服务器），即可直接响应以下链接：

| 场景 | 链接格式 |
| :--- | :--- |
| 打开管理器 | `lc2mm://open` |
| 一键安装 GitHub Mod 最新 Release | `lc2mm://install/github/<owner>/<repo>` |
| 定位并打开 Nexus Mod 详情抽屉 | `lc2mm://install/nexus/<modId>` |
| 一键导入联机方案（含 GitHub Mod 自动补装提示） | `lc2mm://preset/<base64url>` |

你也可以在管理器右侧 **Mod 详情抽屉**点击 **「复制链接」**，或在 **「导出方案」**弹窗中点击 **「复制一键链接」**快速生成。
