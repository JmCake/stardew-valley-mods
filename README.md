# 星露谷自用 Mod

| Mod | 功能 |
| --- | --- |
| [今天去哪儿](mods/ValleyGuide) · 1.5.0 | `F7` 向导、调速和常用地点传送，`F8` 每日计划。向导旁的书本打开中文离线百科、生日和节日准备提醒，以及日志任务路线。 |
| [村民地图与农场信息](mods/ValleyMapAndHud) · 3.5.3 | 合并 NPC Map Locations 和 UI Info Suite 2。保留村民地图、小地图、农场提示、`B` 日历和 `H` 任务板。两份 Mod 一起安装时，可以在 `M` 地图选传送点。 |

## 安装

下载安装包，将其中的 Mod 文件夹解压到游戏的 `Mods` 目录，再用 SMAPI 启动。已用 Stardew Valley 1.6.15、SMAPI 4.1.10 对应的游戏程序集做命令行测试。[安装包](https://github.com/JmCake/stardew-valley-mods/releases/latest)

升级时先将旧 Mod 文件夹移出 `Mods`，把原来的配置复制到新版目录。从独立的 NPC Map Locations 和 UI Info Suite 2 首次迁入时，村民地图的 `config.json` 放进 `ValleyMapAndHud`，UI Info Suite 2 的 `config.json` 改名为 `hud-config.json` 放进同一目录。UI Info Suite 2 里的 `data` 文件夹也可复制过去。

## 构建和测试

Windows 上使用 PowerShell 7.4 或更新版本。将命令中的游戏路径替换成装有 SMAPI 的 Stardew Valley 目录。编译直接引用该目录的游戏程序集。

```powershell
$game = '你的 Stardew Valley 游戏目录'
pwsh -File .\scripts\package.ps1 -GameDir $game
pwsh -File .\scripts\test.ps1 -GameDir $game
```

安装包生成在仓库根目录的 `build`。测试需要可用的 .NET 6 运行时，便携版可通过 `-Dotnet` 指定可执行文件路径。测试覆盖百科检索和提前准备、F7/F8 日程，以及地图传送。

## 来源

- 中文百科采用 2026-08-11 的 Wiki 快照，词条保留原文链接及许可说明。[百科来源](mods/ValleyGuide/BOOK-SOURCES.md)
- 地图和农场提示合并版保留上游作者、许可及音效署名。[地图合并版署名](mods/ValleyMapAndHud/THIRD-PARTY.md)
