<!--markdownlint-disable MD001 MD033 MD041 MD051-->

<div align="center">

# <image src="ClassIsland/Assets/AppLogo_AppLogo.svg" height="28" width="28"/> ClassIsland

<!-- 上方 Banner 与下方软件截图来自上游原版项目，仅用于展示 ClassIsland 的基础界面。 -->

![Banner（上游原版）](https://res.classisland.tech/banners/banner-v2-1.webp)

[![Stars](https://img.shields.io/github/stars/4444ji/ClassIsland?label=Stars&style=flat-square)](https://github.com/4444ji/ClassIsland/stargazers)
[![开发版 Release](https://img.shields.io/github/v/release/4444ji/ClassIsland?include_prereleases&style=flat-square&color=%23e3a008&label=%E5%BC%80%E5%8F%91%E7%89%88%20Release)](https://github.com/4444ji/ClassIsland/releases)
[![下载量](https://img.shields.io/github/downloads/4444ji/ClassIsland/total?style=social&label=%E4%B8%8B%E8%BD%BD%E9%87%8F&logo=github)](https://github.com/4444ji/ClassIsland/releases)<br/>
![.NET 版本](https://img.shields.io/badge/.NET-8-512bd4?style=flat-square)
![GitHub Repo size](https://img.shields.io/github/repo-size/4444ji/ClassIsland?style=flat-square&color=3cb371)
[![GitHub Repo Languages](https://img.shields.io/github/languages/top/4444ji/ClassIsland?style=flat-square)](https://github.com/4444ji/ClassIsland/search?l=c%23)


ClassIsland 是一款适用于班级多媒体屏幕的跨平台课表信息显示工具，可以在 Windows PC、Mac 及 Linux 设备屏幕上显示各种信息。<br/>
本应用的名字灵感源于 iOS 灵动岛（Dynamic Island）功能。

#### [📦 本分支 Releases](https://github.com/4444ji/ClassIsland/releases) | [🐛 本分支 Issues](https://github.com/4444ji/ClassIsland/issues) | [📚 上游帮助文档（原版功能参考）](https://docs.classisland.tech)

本项目基于 [上游 ClassIsland 项目](https://github.com/ClassIsland/ClassIsland) 修改。上方徽章及本页的下载、反馈、开发状态和 Star 历史均指向 **本 fork `4444ji/ClassIsland`**；原版官网、QQ 频道/群组等上游社区渠道仅面向上游原版。

</div>

## ⚠️ AI 修改版声明（非官方）

> [!WARNING]
> 本仓库的 [`my-classisland`](https://github.com/4444ji/ClassIsland/tree/my-classisland) 分支是**个人维护的非官方修改版**，与 ClassIsland 官方无关。
>
> 本分支相对上游 `master` 新增和修改的代码主要由 **AI 编程助手生成**，再由仓库维护者审核后提交。AI 生成内容可能存在错误、遗漏或兼容性问题，请勿将其视为官方实现或经过完整验证的稳定版本。
>
> 使用前请自行备份 `data`、`Settings.json`、`Profiles` 等用户数据。遇到问题时请勿向 ClassIsland 官方反馈，而应向本分支维护者 [4444ji](https://github.com/4444ji) 反馈。

> [!NOTE]
> README 顶部的 Stars、Release、下载量、仓库大小、语言统计、Issues 徽章，以及“开始使用”“获取帮助”“开发”“Stars 历史”中的相关链接均统计或指向**本 fork**，不再追踪上游仓库。上游官方的文档、软件截图、贡献者名单、赞助商与代码签名声明仅作为原版参考和署名保留，不代表本分支获得上游官方背书。

### 相对上游的主要改动

- **本地设置密码**：使用 Argon2id 哈希校验密码；首次打开设置时强制创建密码，之后每次打开设置先验证密码，再执行原有的集控管理授权。校验记录由平台安全存储保护（Windows DPAPI、macOS Keychain、Linux Secret Service），并带有事务日志与中断恢复；移除密码后设置窗口会关闭。
- **随机学号**：主菜单新增“随机学号…”，在指定范围内不重复抽取，关闭窗口后保留本轮进度。
- **更新中心改版（实验性）**：改为从本 fork 的 GitHub Releases 获取更新，使用 SHA-512 与 RSA-PSS 校验更新包签名，并尝试在午休时间由独立的 Updater 程序部署更新。
- **开发版发布流程**：推送 `my-classisland` 分支会触发 GitHub Actions，构建 Windows x64 自包含包、生成版本号并创建开发版 Release。
- **版本号**：CI 生成的数值版本写入程序集版本；`ProductVersion` 带有完整 Git 提交哈希，更新检查通过提交哈希识别当前版本。
- **自托管集控管理（实验性）**：新增 `ClassIsland.ManagementServer` 服务端和管理后台，支持设备注册、15 秒心跳/在线状态、限制策略、受管 JSON 资源、重载/重启/通知命令与审计；客户端新增 `SelfHosted` 连接模式。详见 [自托管集控说明](ClassIsland.ManagementServer/README.md)。

> [!NOTE]
> 本分支的自动化构建重点面向 Windows x64。macOS Keychain 和 Linux Secret Service 的实现尚未在对应真实平台上完整验证；自动更新链路也仍处于实验阶段。

## 功能

> [!TIP]
>
> 您可以点击查看 [ClassIsland 文档](https://docs.classisland.tech) 了解更多。
>
> 以下功能列表沿用上游原版说明，其中文档链接指向上游官方文档；本分支的新增与差异以顶部“相对上游的主要改动”为准。

### 课表信息显示

- [x] 显示当天的课表、当前进行课程的信息
- [x] 在上下课等重要时间点发出 [提醒](https://docs.classisland.tech/app/notifications)，自选搭配音效、强调特效、语音和置顶效果的 [强调提醒](https://docs.classisland.tech/app/notifications#强调提醒)
- [x] 自选课表隐藏条件、临时隐藏与鼠标穿透，不影响授课

### 课表编辑与管理

- [x] 简洁直观的 [课表编辑工具](https://docs.classisland.tech/app/classplan)
- [x] 从 Excel 表格、[CSES](https://github.com/SmartTeachCN/CSES) 或其他软件 [导入课表](https://docs.classisland.tech/app/profile/#%E4%BB%8E%E8%A1%A8%E6%A0%BC%E5%AF%BC%E5%85%A5)
- [x] 将课表信息导出到 Excel 表格
- [x] 多周轮换、快速录入时间表、自定义设置
- [x] 单日/跨天临时换课
- [x] 提前预定要临时启用的课表

### 自定义

- [x] 通过 [组件](https://docs.classisland.tech/app/basic#组件)（日期、时间、天气简报、倒计日等）自定义显示的内容。支持多行显示组件、组件轮播和组件滚动
- [x] 通过 [插件](https://docs.classisland.tech/app/basic#组件) 扩展应用功能，高度自定义你的 ClassIsland
- [x] 通过主题系统高度定制应用主界面外观

### 其它功能

- [x] 通过[自动化](https://docs.classisland.tech/app/automation.html)在特定事件发生时/特定时间自动执行某些操作（如显示提醒、打开应用/文件/网页等），提高教学效率
- [x] 显示当前的[天气](https://docs.classisland.tech/app/advanced#天气)信息、降水提示、6 小时 / 3 天天气预报和极端天气预警等信息，支持根据定位获取天气信息
- [x] 自动同步软件时间、手动对齐铃声
- [x] 使用密码等认证方式保护应用设置和课表配置
- [x] 丝滑、流畅的过渡动画
- [x] 自动获取与系统配色搭配的主题色
- [x] 自动软件更新
- [x] [集控管理（本分支自托管实现）](ClassIsland.ManagementServer/README.md)_（实验性）_
- [ ] ……

## 软件截图

> 背景图片来自 [Pixiv@辰暮 sora](https://pixiv.net/artworks/110847880)
>
> 以下截图来自**上游原版 ClassIsland**，仅用于展示基础界面；本分支新增的本地设置密码、随机学号等功能未在截图中体现。

### 主界面

##### 1. 软件效果

![软件截图 - 整体效果](https://res.classisland.tech/screenshots/ClassIsland/Snipaste_2025-03-28_11-47-04.png)

##### 2. 演示上课提醒视频

<video src="https://res.classisland.tech/screenshots/ClassIsland/notifications.mp4" loop label="软件截图 - 上课提醒" autoplay muted></video>

<details>
<summary>查看更多软件截图……</summary>

### 档案编辑器

##### 1. 课表编辑

![软件截图 - 课表编辑](https://res.classisland.tech/screenshots/ClassIsland/1.png)

##### 2. 时间表编辑

![软件截图 - 时间表编辑](https://res.classisland.tech/screenshots/ClassIsland/3.png)

##### 3. 科目编辑

![软件截图 - 科目编辑](https://res.classisland.tech/screenshots/ClassIsland/4.png)

##### 4. 预定调课

![软件截图 - 跨天换课](https://res.classisland.tech/screenshots/ClassIsland/5.png)

![软件截图 - 预定课表](https://res.classisland.tech/screenshots/ClassIsland/6.png)

### 设置界面

##### 1. 基本设置

![软件截图 - 应用设置](https://res.classisland.tech/screenshots/ClassIsland/Snipaste_2025-03-29_09-33-56.png)

##### 2. 组件设置

![软件截图 - 组件设置](https://res.classisland.tech/screenshots/ClassIsland/Snipaste_2025-03-28_11-47-25.png)

</details>

## 开始使用

**首先，请确保您的设备满足以下推荐需求：**

- Windows 10 或更高版本
- macOS Big Sur 11 或更高版本 [^1]
- Debian（或其衍生版）10 或更高版本，X11 图形环境 [^1]
  
[^1]: 仅适用于 1.7.105.1 及更高版本的 ClassIsland

对于 Windows PC 上运行上游原版的非自包含构建，需要安装 [.NET 8.0 桌面运行时](https://dotnet.microsoft.com/zh-cn/download/dotnet/thank-you/runtime-desktop-8.0.7-windows-x64-installer)。**本分支通过 GitHub Actions 发布的 Windows x64 开发版为 self-contained 自包含包，无需额外安装 .NET 桌面运行时。**

ClassIsland 与部分窗口美化工具（特别是如 Mica For Everyone 这类修改窗口材质的工具）**不兼容**，与这些工具同时使用 ClassIsland 时请将 ClassIsland 添加到这些工具的排除列表中。

> [!IMPORTANT]
> **详细安装说明请参阅 [ClassIsland 文档](https://docs.classisland.tech/app/setup)。**
>
> 不建议在 Windows 10 以下的系统运行本应用。在 Windows 7 中，.NET 运行时会产生**严重的内存泄漏问题**。如果您执意要在 Windows 7 中使用 ClassIsland，请参阅 [在 Windows 7 中安装 ClassIsland](https://docs.classisland.tech/app/setup#检查系统需求)。
>
> 要在 Linux 中安装并运行本应用，需要 X11 桌面环境，不支持 Wayland。通过 XWayland 运行不属于 ClassIsland 的支持范围，部分功能可能无法正常运行。


本分支只通过自己的 GitHub Releases 分发开发版，不通过上游官网分发：

- [**本分支 GitHub Releases（推荐）**](https://github.com/4444ji/ClassIsland/releases/)：由 `my-classisland` 分支的 `Development Release` 工作流构建的 Windows x64 自包含开发版。
- [上游原版 GitHub Releases](https://github.com/ClassIsland/ClassIsland/releases/)：ClassIsland 官方原版，**不包含本分支的 AI 修改**。

## 获取帮助与反馈

- **本分支反馈渠道**：[提交本分支 Issue](https://github.com/4444ji/ClassIsland/issues/new/choose) | [查看本分支 Issues](https://github.com/4444ji/ClassIsland/issues) [![本分支 GitHub Issues](https://img.shields.io/github/issues-search/4444ji/ClassIsland?query=is%3Aopen&style=flat-square&logo=github&label=Issues&color=%233fb950)](https://github.com/4444ji/ClassIsland/issues)
- **上游原版帮助文档**：[docs.classisland.tech](https://docs.classisland.tech/app)。文档主要描述原版功能，可能未包含或不同于本分支的改动。
- 提交反馈时请附上版本号（`ProductVersion` 中的提交哈希）、操作步骤和相关日志。AI 生成的修改可能存在问题，请勿将本分支的问题提交给 ClassIsland 官方仓库或上游社区。

## 开发

本分支目前只维护 AI 辅助修改的开发线：

| 分支 | 说明 | 构建状态 |
|------|------|----------|
| [`my-classisland`](https://github.com/4444ji/ClassIsland/tree/my-classisland) | 个人修改版开发分支，包含 AI 生成的改动；由 `Development Release` 工作流构建并发布自包含开发版 | [![Development Release](https://github.com/4444ji/ClassIsland/actions/workflows/dev_release.yml/badge.svg?branch=my-classisland)](https://github.com/4444ji/ClassIsland/actions/workflows/dev_release.yml) |

本地上游开发环境配置可参考上游文档[配置 ClassIsland 本体开发环境](https://docs.classisland.tech/dev/get-started/development.html)（上游通用说明，未包含本分支的版本生成与发布设置）。本分支的版本号、更新校验和发布流程变更见顶部“相对上游的主要改动”。

欢迎向本分支提交 [Pull Request](https://github.com/4444ji/ClassIsland/pulls) 或 [Issue](https://github.com/4444ji/ClassIsland/issues)。提交前请阅读仓库中的 [贡献指南](CONTRIBUTING.md)；AI 生成的代码必须经过人工审核，并在 Windows 上完成构建和实机测试后再合并。

上游原版的项目结构说明可参考 [上游 DeepWiki](https://deepwiki.com/ClassIsland/ClassIsland)（可能未包含本分支的 AI 改动）。

## 致谢

### 本分支维护者

<table>
  <tr>
    <td align="center" valign="top" width="120">
      <a href="https://github.com/4444ji">
        <img src="https://avatars.githubusercontent.com/u/175571222?v=4?s=100" width="100px;" alt="4444ji"/>
        <br/><sub><b>4444ji</b></sub>
      </a>
      <br/>🛠️ 本分支维护者
    </td>
  </tr>
</table>

[**4444ji**](https://github.com/4444ji)：本 fork 的创建者与维护者，负责提出需求、设计功能方向、审核并测试 AI 编程助手生成的改动、维护发布流程和处理分支问题反馈。该身份仅针对 `my-classisland` 分支，不代表上游 ClassIsland 官方贡献者或官方背书。

### 上游原版致谢（沿用上游）

> [!NOTE]
> 以下上游原版的贡献者名单、赞助商、代码签名策略和许可证说明沿用上游 ClassIsland 项目。名单中的贡献者、赞助商和签名机构支持的是上游原版，**不表示他们参与、赞助或背书本 AI 修改分支**。贡献者链接指向其在上游仓库的提交记录；本分支新增改动的责任由本分支维护者承担。

<!-- ALL-CONTRIBUTORS-BADGE:START - Do not remove or modify this section -->
[![All Contributors](https://img.shields.io/badge/all_contributors-53-orange.svg?style=flat-square)](#contributors-)
<!-- ALL-CONTRIBUTORS-BADGE:END -->

本项目受到 [DuguSand/class_form](https://github.com/DuguSand/class_form) 的启发而开发。

感谢以下同学为本项目的开发提供支持（[✨](https://allcontributors.org/docs/zh-cn/emoji-key)）：

<!-- autocorrect-disable -->
<!-- ALL-CONTRIBUTORS-LIST:START - Do not remove or modify this section -->
<!-- prettier-ignore-start -->
<!-- markdownlint-disable -->
<table>
  <tbody>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/HelloWRC"><img src="https://avatars.githubusercontent.com/u/55006226?v=4?s=100" width="100px;" alt="HelloWRC"/><br /><sub><b>HelloWRC</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=HelloWRC" title="Code">💻</a> <a href="#design-HelloWRC" title="Design">🎨</a> <a href="https://github.com/ClassIsland/ClassIsland/commits?author=HelloWRC" title="Documentation">📖</a> <a href="#ideas-HelloWRC" title="Ideas, Planning, & Feedback">🤔</a> <a href="#maintenance-HelloWRC" title="Maintenance">🚧</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Doctor-yoi"><img src="https://avatars.githubusercontent.com/u/106463935?v=4?s=100" width="100px;" alt="Doctor-yoi"/><br /><sub><b>Doctor-yoi</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Doctor-yoi" title="Code">💻</a> <a href="#question-Doctor-yoi" title="Answering Questions">💬</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://www.jiangyin14.top/"><img src="https://avatars.githubusercontent.com/u/106649516?v=4?s=100" width="100px;" alt="姜胤"/><br /><sub><b>姜胤</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=jiangyin14" title="Documentation">📖</a> <a href="#ideas-jiangyin14" title="Ideas, Planning, & Feedback">🤔</a> <a href="https://github.com/ClassIsland/ClassIsland/issues?q=author%3Ajiangyin14" title="Bug reports">🐛</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://fossa.com/"><img src="https://avatars.githubusercontent.com/u/29791463?v=4?s=100" width="100px;" alt="fossabot"/><br /><sub><b>fossabot</b></sub></a><br /><a href="#infra-fossabot" title="Infrastructure (Hosting, Build-Tools, etc)">🚇</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://allcontributors.org/"><img src="https://avatars.githubusercontent.com/u/46410174?v=4?s=100" width="100px;" alt="All Contributors"/><br /><sub><b>All Contributors</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=all-contributors" title="Documentation">📖</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/TV-ZHU"><img src="https://avatars.githubusercontent.com/u/88492699?v=4?s=100" width="100px;" alt="DSZDev"/><br /><sub><b>DSZDev</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=TV-ZHU" title="Documentation">📖</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/LiuYan-xwx"><img src="https://avatars.githubusercontent.com/u/66517348?v=4?s=100" width="100px;" alt="流焰xwx"/><br /><sub><b>流焰xwx</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=LiuYan-xwx" title="Documentation">📖</a> <a href="https://github.com/ClassIsland/ClassIsland/commits?author=LiuYan-xwx" title="Code">💻</a></td>
    </tr>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/TuanZiGit"><img src="https://avatars.githubusercontent.com/u/46892455?v=4?s=100" width="100px;" alt="团子"/><br /><sub><b>团子</b></sub></a><br /><a href="#example-TuanZiGit" title="Examples">💡</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://www.gusui.site/"><img src="https://avatars.githubusercontent.com/u/170245818?v=4?s=100" width="100px;" alt="吕璟辰"/><br /><sub><b>吕璟辰</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=GusuiCommunity" title="Documentation">📖</a> <a href="#promotion-GusuiCommunity" title="Promotion">📣</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/jizilin6732"><img src="https://avatars.githubusercontent.com/u/162853646?v=4?s=100" width="100px;" alt="jizilin6732"/><br /><sub><b>jizilin6732</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=jizilin6732" title="Documentation">📖</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://www.khyan.top/"><img src="https://avatars.githubusercontent.com/u/56215525?v=4?s=100" width="100px;" alt="clover_yan"/><br /><sub><b>clover_yan</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=clover-yan" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/DryIce-cc"><img src="https://avatars.githubusercontent.com/u/165131008?v=4?s=100" width="100px;" alt="干冰DryIce"/><br /><sub><b>干冰DryIce</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=DryIce-cc" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/RoboMico"><img src="https://avatars.githubusercontent.com/u/59791306?v=4?s=100" width="100px;" alt="RoboMico"/><br /><sub><b>RoboMico</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=RoboMico" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/user111192"><img src="https://avatars.githubusercontent.com/u/67212831?v=4?s=100" width="100px;" alt="user111192"/><br /><sub><b>user111192</b></sub></a><br /><a href="#example-user111192" title="Examples">💡</a></td>
    </tr>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://lyrin-owo.top/"><img src="https://avatars.githubusercontent.com/u/141834038?v=4?s=100" width="100px;" alt="零音LyRin"/><br /><sub><b>零音LyRin</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=LyRin-owo" title="Documentation">📖</a> <a href="#promotion-LyRin-owo" title="Promotion">📣</a></td>
      <td align="center" valign="top" width="14.28%"><a href="http://lipoly.ink"><img src="https://avatars.githubusercontent.com/u/110595296?v=4?s=100" width="100px;" alt="LiPolymer"/><br /><sub><b>LiPolymer</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=LiPolymer" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="http://www.mczhiguang.icoc.me/"><img src="https://avatars.githubusercontent.com/u/53519310?v=4?s=100" width="100px;" alt="Amiya"/><br /><sub><b>Amiya</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=mcAmiya" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="http://xiaowuap.com"><img src="https://avatars.githubusercontent.com/u/44547885?v=4?s=100" width="100px;" alt="Enzo Wu"/><br /><sub><b>Enzo Wu</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=xiaowuap" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://itshenryz.com"><img src="https://avatars.githubusercontent.com/u/58730749?v=4?s=100" width="100px;" alt="itsHenry"/><br /><sub><b>itsHenry</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=itsHenry35" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="http://blog.tsxc.xyz"><img src="https://avatars.githubusercontent.com/u/94750616?v=4?s=100" width="100px;" alt="星澜曦光"/><br /><sub><b>星澜曦光</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=tsxc-github" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/kaokao221"><img src="https://avatars.githubusercontent.com/u/88539021?v=4?s=100" width="100px;" alt="kaokao221"/><br /><sub><b>kaokao221</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=kaokao221" title="Code">💻</a></td>
    </tr>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/AWDNDWindowsXP"><img src="https://avatars.githubusercontent.com/u/132193112?v=4?s=100" width="100px;" alt="爱玩电脑的WindowsXP"/><br /><sub><b>爱玩电脑的WindowsXP</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=AWDNDWindowsXP" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/FengzihangCode"><img src="https://avatars.githubusercontent.com/u/91676896?v=4?s=100" width="100px;" alt="DannyFeng"/><br /><sub><b>DannyFeng</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=FengzihangCode" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/garyxxxx2021"><img src="https://avatars.githubusercontent.com/u/106256371?v=4?s=100" width="100px;" alt="garyxxxx2021"/><br /><sub><b>garyxxxx2021</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=garyxxxx2021" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/wjj-8283"><img src="https://avatars.githubusercontent.com/u/82750345?v=4?s=100" width="100px;" alt="wjj"/><br /><sub><b>wjj</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=wjj-8283" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/diann34"><img src="https://avatars.githubusercontent.com/u/95152427?v=4?s=100" width="100px;" alt="Nikoa"/><br /><sub><b>Nikoa</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=diann34" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Griseo-bh3rd"><img src="https://avatars.githubusercontent.com/u/121101691?v=4?s=100" width="100px;" alt="【繁星】格蕾修"/><br /><sub><b>【繁星】格蕾修</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Griseo-bh3rd" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/sjzyQwQ"><img src="https://avatars.githubusercontent.com/u/68456645?v=4?s=100" width="100px;" alt="Misaka10072"/><br /><sub><b>Misaka10072</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=sjzyQwQ" title="Code">💻</a></td>
    </tr>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/HuYihe2008"><img src="https://avatars.githubusercontent.com/u/76118866?v=4?s=100" width="100px;" alt="JamYido"/><br /><sub><b>JamYido</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=HuYihe2008" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://cszj.wang/"><img src="https://avatars.githubusercontent.com/u/41245552?v=4?s=100" width="100px;" alt="吕舒君"/><br /><sub><b>吕舒君</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Lvshujun0918" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/tlnkmc"><img src="https://avatars.githubusercontent.com/u/122972130?v=4?s=100" width="100px;" alt="Mux_Yang"/><br /><sub><b>Mux_Yang</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=tlnkmc" title="Documentation">📖</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://www.pizero.top/"><img src="https://avatars.githubusercontent.com/u/71167373?v=4?s=100" width="100px;" alt="Pizero"/><br /><sub><b>Pizero</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=pizeroLOL" title="Code">💻</a> <a href="#platform-pizeroLOL" title="Packaging/porting to new platform">📦</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/lrsgzs"><img src="https://avatars.githubusercontent.com/u/99574908?v=4?s=100" width="100px;" alt="lrs2187"/><br /><sub><b>lrs2187</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=lrsgzs" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://im.baiyao105.top/"><img src="https://avatars.githubusercontent.com/u/121741105?v=4?s=100" width="100px;" alt="白杳"/><br /><sub><b>白杳</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=baiyao105" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Pulsar33550336"><img src="https://avatars.githubusercontent.com/u/226428598?v=4?s=100" width="100px;" alt="Pulsar"/><br /><sub><b>Pulsar</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Pulsar33550336" title="Code">💻</a></td>
    </tr>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://blog.lao-shui.top/"><img src="https://avatars.githubusercontent.com/u/79132480?v=4?s=100" width="100px;" alt="LaoShui"/><br /><sub><b>LaoShui</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=laoshuikaixue" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/windflag-studio"><img src="https://avatars.githubusercontent.com/u/143715287?v=4?s=100" width="100px;" alt="Ivan"/><br /><sub><b>Ivan</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=windflag-studio" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/denglihong2007"><img src="https://avatars.githubusercontent.com/u/98096191?v=4?s=100" width="100px;" alt="denglihong2007"/><br /><sub><b>denglihong2007</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=denglihong2007" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/unDefFtr"><img src="https://avatars.githubusercontent.com/u/83688818?v=4?s=100" width="100px;" alt="谭麒峰"/><br /><sub><b>谭麒峰</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=unDefFtr" title="Documentation">📖</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/IsHPDuwu"><img src="https://avatars.githubusercontent.com/u/120182813?v=4?s=100" width="100px;" alt="HPD HE"/><br /><sub><b>HPD HE</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=IsHPDuwu" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://yusancky.github.io/"><img src="https://avatars.githubusercontent.com/u/83524927?v=4?s=100" width="100px;" alt="yusancky"/><br /><sub><b>yusancky</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=yusancky" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/oldernewbee"><img src="https://avatars.githubusercontent.com/u/209997500?v=4?s=100" width="100px;" alt="oldernewbee"/><br /><sub><b>oldernewbee</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=oldernewbee" title="Code">💻</a></td>
    </tr>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Hongbro886"><img src="https://avatars.githubusercontent.com/u/185684679?v=4?s=100" width="100px;" alt="Hongbro886"/><br /><sub><b>Hongbro886</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Hongbro886" title="Documentation">📖</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://xfyweb.cn/home"><img src="https://avatars.githubusercontent.com/u/194925706?v=4?s=100" width="100px;" alt="xfy2412"/><br /><sub><b>xfy2412</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=xfy2412" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Chineseshuaji"><img src="https://avatars.githubusercontent.com/u/173371838?v=4?s=100" width="100px;" alt="SyntaxError"/><br /><sub><b>SyntaxError</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Chineseshuaji" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/OutHimic"><img src="https://avatars.githubusercontent.com/u/136602369?v=4?s=100" width="100px;" alt="OutHimic"/><br /><sub><b>OutHimic</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=OutHimic" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/wan-an-zz"><img src="https://avatars.githubusercontent.com/u/158546327?v=4?s=100" width="100px;" alt="晚安"/><br /><sub><b>晚安</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=wan-an-zz" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Akiyama-Mizuki-44"><img src="https://avatars.githubusercontent.com/u/63501294?v=4?s=100" width="100px;" alt="Lewis Hamilton"/><br /><sub><b>Lewis Hamilton</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Akiyama-Mizuki-44" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="http://jbyc.cc"><img src="https://avatars.githubusercontent.com/u/177214309?v=4?s=100" width="100px;" alt="Jbyccc"/><br /><sub><b>Jbyccc</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Braydenccc" title="Code">💻</a></td>
    </tr>
    <tr>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Victory-Aogu"><img src="https://avatars.githubusercontent.com/u/294148985?v=4?s=100" width="100px;" alt="TZ^"/><br /><sub><b>TZ^</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Victory-Aogu" title="Documentation">📖</a></td>
      <td align="center" valign="top" width="14.28%"><a href="http://winddrift.top"><img src="https://avatars.githubusercontent.com/u/115442729?v=4?s=100" width="100px;" alt="浮笙-WindDrift"/><br /><sub><b>浮笙-WindDrift</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=WindDrift" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/HickoryTrail"><img src="https://avatars.githubusercontent.com/u/80823417?v=4?s=100" width="100px;" alt="HickoryTrail"/><br /><sub><b>HickoryTrail</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=HickoryTrail" title="Code">💻</a></td>
      <td align="center" valign="top" width="14.28%"><a href="https://github.com/Senlinmu116"><img src="https://avatars.githubusercontent.com/u/218382517?v=4?s=100" width="100px;" alt="Senlinmu"/><br /><sub><b>Senlinmu</b></sub></a><br /><a href="https://github.com/ClassIsland/ClassIsland/commits?author=Senlinmu116" title="Documentation">📖</a></td>
    </tr>
  </tbody>
</table>

<!-- markdownlint-restore -->
<!-- prettier-ignore-end -->

<!-- ALL-CONTRIBUTORS-LIST:END -->
<!-- autocorrect-enable -->
<!--markdownlint-disable MD001 MD033 MD041 MD051-->

本项目使用了[这些第三方库和框架](./doc/Dependencies.md)。

感谢 [JetBrains](https://www.jetbrains.com.cn/) 为本项目的开发人员提供的[开源开发许可证](https://www.jetbrains.com.cn/community/opensource/)。

详细的致谢信息请前往[【应用设置】->【关于 ClassIsland】](classisland://app/settings/about)界面中查看。

## 赞助商 / Sponsors（上游原版）

以下赞助商信息沿用上游原版 README，感谢上游赞助商对 ClassIsland 原版项目的支持；本分支未获得下列赞助。

<table>
  <tr>
    <td>
      <img alt="SignPath" src="https://signpath.org/assets/favicon-50x50.png" />
    </td>
    <td>
    Free code signing on Windows provided by <a href="https://signpath.io">SignPath.io</a>, certificate by <a href="https://signpath.org/">SignPath Foundation</a>
    </td>
  </tr> 
  <tr>
    <td>
      <img alt="苏州晔淞信息科技有限公司" src="https://res.classisland.tech/sponsors/ystron.png" width="50" height="50"/>
    </td>
    <td>
    由<a href="https://www.yesongit.com">苏州晔淞信息科技有限公司</a>提供云计算支持。苏州晔淞信息科技有限公司以自主创新、灵活开放的理念，以行业领先的云计算平台助力云上业务创新。
    </td>
  </tr> 
</table>

## 代码签名策略 / Code signing policy（上游原版）

> [!IMPORTANT]
> 以下代码签名策略仅适用于上游官方发布。本分支的 AI 修改开发版由本 fork 的 GitHub Actions 构建，**没有使用 SignPath 的免费代码签名**，也不是上游官方签名版本；本分支的更新包使用自己保管的 RSA 密钥对更新 ZIP 进行签名校验。

- Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).<br/>
  由 [SignPath.io](https://about.signpath.io/) 提供免费代码签名，由 [SignPath Foundation](https://signpath.org/) 提供证书。
- Committers and reviewers: [Members team](https://github.com/orgs/ClassIsland/teams/members)<br/>
  提交者和审阅者：[团队成员](https://github.com/orgs/ClassIsland/people)
- Approvers: [Owners](https://github.com/orgs/ClassIsland/people?query=role%3Aowner)<br/>
  审批人：[所有者](https://github.com/orgs/ClassIsland/people?query=role%3Aowner)
- [Privacy policy](./doc/Privacy.md)<br/>
 [隐私政策](./doc/Privacy.md)

## 许可证

本项目中的以下项目基于 GNU Lesser General Public License v3.0 获得许可：

- [ClassIsland.PluginSdk](ClassIsland.PluginSdk)
- [ClassIsland.Core](ClassIsland.Core)
- [ClassIsland.Shared.Ipc](ClassIsland.Shared.Ipc)
- [ClassIsland.Shared](ClassIsland.Shared)

本项目的其余部分（包括但不限于应用本体）基于 [GNU General Public License v3.0](LICENSE.txt) 获得许可。

上述许可证划分沿用上游原版。本分支的 AI 修改同样按这些开源许可证提供，不附带任何担保；FOSSA 报告仅针对上游原项目，因此本分支 README 不再嵌入上游的 FOSSA 状态徽章。

## Stars 历史

[![本分支 Star 历史](https://starchart.cc/4444ji/ClassIsland.svg?variant=adaptive)](https://starchart.cc/4444ji/ClassIsland)

<div align="center">

如果这个 AI 修改分支对您有帮助，请点亮本分支仓库的 Star ⭐；原版 ClassIsland 的 Star 请点给[上游项目](https://github.com/ClassIsland/ClassIsland)。

</div>
