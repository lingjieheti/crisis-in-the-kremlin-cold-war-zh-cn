# 中国稳定度归零 1.0.0

[下载 Windows 版 ZIP](https://github.com/lingjieheti/crisis-in-the-kremlin-cold-war-zh-cn/releases/download/china-stability-v1.0.0/coldwar-china-stability.zip)

适用于 Steam Windows 版《克里姆林宫危机：冷战》1.2.5.9，构建 27532544。可单独启用，也可与简体中文汉化、玩家收益倍率一起使用。

## 使用方法

1. 完全退出游戏，解压整个 ZIP。按 Win + R，输入 `%USERPROFILE%\AppData\LocalLow\Nostalgames\CrisisInTheKremlin2\mods` 并回车。若没有 `mods` 文件夹，请先创建。
2. 将解压出的 `local-china-stability-zero` 文件夹完整复制到 `mods` 下。确认 `info.json` 和 `code.dll` 就在该文件夹内。选档工具留在解压目录。
3. 双击 `Set-ChinaStability.cmd`，选中一个 `.citk2save` 文件。工具会在存档旁保留一份带时间戳的 `.bak` 备份，然后写入标记。已标记的存档无需重复处理。
4. 启动游戏，在模组列表中启用「中国稳定度归零」，重启游戏后读取选中的存档。在 1989 年相关剧情判定前，查看「中国状况」即可确认稳定度为 **0**。

标记会随手动保存和自动保存传递。此前的存档、其他战役和新游戏保持原有规则。模组只影响中国领导层的剧情稳定度，保留苏联政体、政策和对外关系。已确定的事件分支不会追溯改变。

## 如何恢复

- 暂时恢复正常计算时，关闭该模组并重启游戏。标记仍保留，再次启用即可生效。
- 只移除某个存档的标记时，先退出游戏，在解压目录打开 PowerShell，运行下面的命令并选择存档。每个已经另存的文件都有自己的标记。
- 需要完整回退时，先保留当前进度，再将对应的备份复制到存档目录，去掉文件名最后的时间戳和 `.bak` 后缀。

```powershell
.\Set-ChinaStability.cmd -Remove
```

## 从源码构建

在仓库的 `extras/china-stability` 目录中使用 Windows、Python 3.11 或更高版本和 .NET Framework 4.x 编译器。下载 [Lib.Harmony 2.4.3](https://api.nuget.org/v3-flatcontainer/lib.harmony/2.4.3/lib.harmony.2.4.3.nupkg) 并放在当前目录。请将游戏路径替换为本机实际位置。

```powershell
py -3.12 build.py "D:\SteamLibrary\steamapps\common\Crisis in the Kremlin Cold War" .\lib.harmony.2.4.3.nupkg
```

构建器核对游戏程序集和 Harmony DLL 的 SHA-256，生成 `dist\coldwar-china-stability.zip`。发行包附有 Harmony 的 MIT 许可证，不包含游戏程序集或玩家存档。
