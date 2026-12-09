# 冷战可选内容

[打开新版倍率模组发布页](https://github.com/lingjieheti/crisis-in-the-kremlin-cold-war-zh-cn/releases/tag/extras-v1.1.0)

## 玩家收益倍率

[下载倍率模组 ZIP](https://github.com/lingjieheti/crisis-in-the-kremlin-cold-war-zh-cn/releases/download/extras-v1.1.0/coldwar-player-gains.zip)。解压后，把其中整个 `coldwar-player-gains` 文件夹放入游戏的 `mods` 目录。升级时先退出游戏，再替换旧模组文件夹。Windows 默认路径是 `%USERPROFILE%\AppData\LocalLow\Nostalgames\CrisisInTheKremlin2\mods`。在游戏的模组界面启用「玩家收益倍率」，再重启游戏。

在「新游戏」页的「信息显示方式」下方，可打开「玩家收益倍率」并选择 **2–10 倍**。新战役默认关闭，选定倍率随战役存档保存。倍率作用于本方每月的国库收入、政治资本正增量、科研产出和开局创建人物的初始可分配点数。

### 国库月结与预算显示

月结按「本月收入 × 所选倍率 − 本月支出 − 地下经济流失 − 泡沫损失」入账。支出按原额扣除，原先会亏损的月份也能拿到收入加成。举例来说，基础收入 3,826、支出 4,199 时，开 7 倍后的实收为 26,782，月结增加 22,583。

预算页左上的「收入」圆环显示最近一次月结的实收，悬停可见「收入倍率加成」。「下月国库预测」按同一公式计算，月内事件可能改变实际收入的基础数。

现有存档沿用已选倍率，新规则从下一次月结生效。之前结算的月份按当时的账目显示。自由模式若启用了游戏自带的某项双倍，该项按原生双倍结算。

此版本在 Steam Windows **1.2.5.8 热修（构建 26995703）**验证，支持与简体中文汉化同时启用。启用后写出的存档会记录此模组，读取这些存档时需要继续启用。可以在创建角色前先选择倍率。

[源码、构建方法和项目依赖](player-gains/README.md)

## 自定义头像

[下载头像包](https://github.com/lingjieheti/crisis-in-the-kremlin-cold-war-zh-cn/releases/download/extras-v1.0.0/coldwar-portraits-28.zip)。28 张头像为 AI 生成的原创虚构人物，男女各 14 张，含电影写真、古典油画、二次元、复古漫画、科幻写实、装饰艺术和冷战人物肖像。

- `game-portraits/` 收录游戏用的 125 × 120 PNG。首次安装时，可将这些文件复制到游戏数据根目录的 `custom_chars` 文件夹，再启动游戏。
- `originals/` 收录高清原图。已有自定义头像时，可在「新游戏 → 创建额外政治家」点「添加」，选择想导入的高清图。游戏支持最多 30 张本地头像。
- 在创建角色界面点头像两边的箭头切换。游戏用文件编号识别头像，合集沿用原编号，跳过 23、24 号。
