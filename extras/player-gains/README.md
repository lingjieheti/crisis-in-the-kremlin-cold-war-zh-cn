# 玩家收益倍率模组源码

Windows 上使用 Python 3.11 或以上版本，以及系统自带 .NET Framework 4.x 编译器。构建使用你本机的 Steam 游戏 **1.2.5.9（构建 27481091、27499628、27532544）**程序集和 [Lib.Harmony 2.4.3 NuGet 包](https://www.nuget.org/packages/Lib.Harmony/2.4.3)。Harmony 采用 MIT 许可。 [Harmony 许可证](LICENSE-Harmony.txt)

[下载 Lib.Harmony 2.4.3 的 .nupkg](https://api.nuget.org/v3-flatcontainer/lib.harmony/2.4.3/lib.harmony.2.4.3.nupkg)，放在当前目录。把下列第一项参数替换成你的 Steam 游戏根目录。

```powershell
py -3.12 build.py "D:\SteamLibrary\steamapps\common\Crisis in the Kremlin Cold War" .\dist .\lib.harmony.2.4.3.nupkg .\LICENSE-Harmony.txt
```

构建器会检查游戏程序集和 Harmony 包的 SHA-256。生成的模组位于 `dist\coldwar-player-gains`。可按[安装说明](../README.md)通过游戏模组界面安装，也可在关闭游戏后运行下面的安装器。

```powershell
py -3.12 install.py .\dist\coldwar-player-gains
```
