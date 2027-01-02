# 《克里姆林宫危机：冷战》简体中文汉化补丁

**[下载 Windows 安装程序（.exe）](https://github.com/lingjieheti/crisis-in-the-kremlin-cold-war-zh-cn/releases/latest/download/crisis-in-the-kremlin-cold-war-zh-cn-Setup.exe)**

退出游戏，双击安装程序。它会自动找到 Steam 游戏目录，点击 **安装汉化** 即可。从 Steam 启动游戏即可使用中文。

首次安装如缺少社区翻译底包，请保持 Steam 已登录，安装器会请求 Steam 下载。也可手动选择目录。游戏更新后，可点 **核验汉化** 检查当前安装。需要恢复原版时，点击 **还原原版**。

**v1.2.21** 校订“大区”版本的政策表决和谈判提示，明确单个政治人物的赞成票门槛、谈判后的得分，以及政治资本与资金成本。已安装 v1.2.20 的同构建玩家可离线升级。

**v1.2.20** 适配游戏 1.2.5.9“大区”更新（Steam 构建 27532544）。校订新版 726 项文本，覆盖大区、选举、经济投入、事件和人物链接；恢复新版的悬停、存读档、开局、设置和成就排版。[更新记录](games/coldwar/COMMUNITY-1.2.20.md)

**v1.2.19** 修正议会选举结果中的席位数、组阁门槛、在任官员留任以及下届选举时间。可直接升级。 [选举播报校订与验证](games/coldwar/COMMUNITY-1.2.19.md)

**v1.2.18.1** 安装器启动时直接读取 Steam 清单，支持拖入目录、按 Ctrl+V 粘贴路径、按 F5 重新检测。显示识别到的游戏构建号及适配情况。长目录保留末级文件夹名称，点击路径可选中完整内容。

v1.2.18 调整悬停正文与固定窗字体，突出正负值和小数。较长的固定提示使用游戏原生滚动。[更新说明](games/coldwar/COMMUNITY-1.2.18.md)

v1.2.16 可在游戏内打开预算完整效果，并校订外交、科研和决议的提示。[更新说明](games/coldwar/COMMUNITY-1.2.16.md)

本版适配 Steam Windows **1.2.5.9（构建 27532544）**。开局时可点“最后的英雄”文字切换模式，也可悬停查看单存档规则。另支持构建 26995703、26977018、26955082、26891377 和 26243566。首次给旧构建安装时，须有当时匹配的工坊底包。[v1.2.9 更新与实测](games/coldwar/COMMUNITY-1.2.9.md) · [存读档筛选和排版](games/coldwar/COMMUNITY-1.2.8.md) · [技术说明](games/coldwar/README.md)

如果成就卡仍是外文，可按游戏中的语言选项切换并重启。[成就显示设置](games/coldwar/README.md#选择简体中文)

可选内容可单独下载。[中国稳定度归零](extras/china-stability/README.md)默认对新开局和旧存档生效，也可只对选定存档生效。另有[玩家收益倍率模组和 28 张自定义头像](extras/README.md)。

<details>
<summary>从源码构建安装程序</summary>

在 Windows x64 和 Python 3.12 环境中运行：

```powershell
py -3.12 tools/build_setup.py
```

生成的独立 EXE 与 SHA-256 校验文件保存在 `dist` 目录。构建器从 Python.org 获取固定哈希的 Windows 嵌入式运行时。玩家直接使用上方的安装程序。

</details>
