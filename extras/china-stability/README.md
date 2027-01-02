# 中国稳定度归零 1.1.0

[下载 Windows 版 ZIP](https://github.com/lingjieheti/crisis-in-the-kremlin-cold-war-zh-cn/releases/download/china-stability-v1.1.0/coldwar-china-stability.zip)

启用后，**所有新开局和已有存档**的中国剧情稳定度都固定为 **0**。无需选档，也无需重新开局。模组直接作用于「中国状况」的计分和剧情判定，读档、跨月或改变政策都不会涨分。

适用于 Steam Windows 版《克里姆林宫危机：冷战》1.2.5.9，构建 27532544。可独立使用，也可与简体中文汉化、玩家收益倍率一起使用。遇到未经验证的游戏程序集时会跳过补丁，并在 Player.log 中记录警告。

## 安装与关闭

1. 退出游戏，解压 ZIP。按 Win + R，输入 `%USERPROFILE%\AppData\LocalLow\Nostalgames\CrisisInTheKremlin2\mods` 并回车。若没有 `mods` 文件夹，请先创建。
2. 升级时请先把旧版文件夹备份到 `mods` 之外。把解压出的 `local-china-stability-zero` 整个文件夹复制到 `mods` 下。确认 `info.json`、`code.dll`、`scope.txt` 在这个文件夹里。
3. 在游戏模组列表中启用「中国稳定度归零」并重启游戏。1989 年相关事件判定前，可在「中国状况」中查看稳定度和生效范围。
4. 要恢复原版计分，关闭该模组并重启游戏。模组不会给存档增加必须加载它的要求。

模组不改苏联政体、政策、外交关系或中国常规经济和社会政治数值。已经发生的剧情不会重演，想体验另一条分支请读取事件判定前的存档。剧情结束后，游戏会显示结果，不再展示稳定度。

## 仅用于选定存档

**1.0 用户请注意**，新版随包配置为 `all`，会覆盖全部战役。若要沿用旧版范围，请在首次启动前将已安装模组的 `scope.txt` 内容改为 `marked` 并保存。改回 `all` 即恢复全档模式。更改后需重启游戏。配置缺失、无法读取或内容有误时，模组仅对已标记存档生效。

- 在 `marked` 模式下，原有标记继续有效。要指定其他存档，先退出游戏，再双击解压目录中的 `Set-ChinaStability.cmd`，选择一个 `.citk2save` 文件。工具会在同目录保留一份带时间戳的 `.bak` 备份。标记随手动保存和自动保存传递。
- 要移除某份存档的标记，在解压目录打开 PowerShell，运行 `.\Set-ChinaStability.cmd -Remove` 并选择对应文件。已另存的进度各自保留标记。移除标记不会影响 `all` 模式。
- 只有选档工具会直接编辑指定的存档文件。全档模式无需运行工具，不会向存档写入新标记。

## 从源码构建

在仓库的 `extras/china-stability` 目录中使用 Windows、Python 3.11 或更高版本和 .NET Framework 4.x 编译器。下载 [Lib.Harmony 2.4.3](https://api.nuget.org/v3-flatcontainer/lib.harmony/2.4.3/lib.harmony.2.4.3.nupkg) 并放在当前目录。请将游戏路径替换为本机实际位置。

```powershell
py -3.12 build.py "D:\SteamLibrary\steamapps\common\Crisis in the Kremlin Cold War" .\lib.harmony.2.4.3.nupkg
```

构建器核对游戏程序集和 Harmony DLL 的 SHA-256，生成 `dist\coldwar-china-stability.zip`。发行包附有 Harmony 的 MIT 许可证，不包含游戏程序集或玩家存档。
