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

## 批量外交回归检查

用隔离的新局和旧档副本，分别在关闭和开启倍率时检查地图国家面板的「经济」页。核对以下行为。

1. 单选、多选和反复切换标签后，经济页只出现一行批量按钮。原有外交按钮仍能单独使用。
2. 逐国对照原版按钮 2、11、55、58 的可见性、条件、费用和冷却时间。贸易须跳过已经处于贸易状态或已有激活记录的国家，即使两项记录不一致。预览和取消不改变游戏状态或地图选区。
3. 核对整批资源不足、无目标、确认前跨日和重复确认都不产生额外扣费。正常执行后对照逐国操作的扣费和外交效果。原有贸易协定不得被撤销。
4. 存档重读，推进到下月，再核对协议、冷却和原生结算。新构建若调整费用、按钮编号、确认界面或筛选条件，需先更新实现和回归检查。
