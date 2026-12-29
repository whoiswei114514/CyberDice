# CyberDice · 赛博骰子

用 J3R180 智能卡的片上真随机数生成器掷骰子。双击打开 3D 骰子，在终端里用同一个 EXE 批量取数，也可以直接向 Java Card 应用发送 APDU。

**[下载 Windows 完整包](https://github.com/whoiswei114514/CyberDice/releases/latest/download/CyberDice-Windows.zip)** · [中文使用说明及 APDU 协议](使用说明.md) · [D100 等比例面形图](D100-faces.png) · [MITNC-1.1](LICENSE)

![D100 实卡投掷界面，12 个五边形和 88 个六边形](D100.png)

## 快速使用

需要 Windows 10/11、.NET Framework 4.8、PC/SC 实体读卡器和已安装 CyberDice 的 J3R180。首次安装需要一张允许加载应用并支持 `RandomData.ALG_TRNG` 的开发卡，用自己的 GlobalPlatform 配置加载 `CyberDice.cap`。包 AID 为 `F043594245524449`，应用实例 AID 为 `F04359424552444901`。

解压后双击 `CyberDice.exe`，或在该目录打开 PowerShell：

```powershell
.\CyberDice.exe status
.\CyberDice.exe D100 -n 12
.\CyberDice.exe roll 24 -n 1000 --out dice.csv
.\CyberDice.exe random --min -0.01 --max 0.01 --digits 5 -n 20 --format json
.\CyberDice.exe raw 32
```

无卡时可以旋转和预览模型。投掷与取数必须连接实体卡；设备不可用时程序会报错。D2 至 D32767 由智能卡直接返回点数。为使各点数等概率，卡内会丢弃分配不均的多余随机值并重新抽取，这叫「拒绝采样」。D32768 及以上和自定义范围由桌面端使用卡片返回的随机字节计算。

## 模型

D4 至 D256 的默认模型按实际平面面积等分。球形拟合先生成球面泰森分区，再调整支撑平面，使多边形的平面面积相等。可以切换菱形十二面体、六四面体和三八面体等模型。D257 以上使用明确标注的百面示意图，实际取数上限为 D2147483647。

## 构建和验证

从仓库根目录运行。经典模型目录已包含在仓库中；泰森多面体由桌面端 C# 求解器按面数实时计算，无需 Python 即可构建 Windows 端并验证几何与界面预览。

```powershell
.\source\build.ps1
.\tests\run.ps1
```

卡端使用 JDK 21、Java Card 3.0.5 API 和 JCDK Tools 26.0。`-Dev` 指向本地 SDK 根目录，布局见 [构建脚本](source/build-card.ps1)。构建和离卡验证不会向卡片写入数据。

```powershell
.\source\build-card.ps1 -Dev D:\JavaCardDev
.\tests\run.ps1 -WithCard
py -3.12 .\tools\package.py
```

`-WithCard` 需要实体卡和 Python 3.12，涵盖 WPF 投掷、CLI 批处理、有效数字、跨 APDU 取数及 CSV 导出。重新生成经典模型目录需要 NumPy，图标脚本需要 Pillow。面形图是发布包中的静态示例。详见[使用说明](使用说明.md)。

## English

CyberDice is a hardware-backed dice roller and batch random number generator for Windows. A Java Card applet reads `ALG_TRNG` on a J3R180. The same executable provides a WPF interface and CLI, and the [APDU examples](使用说明.md) work independently. Use `CyberDice.exe status` to check the card, then `CyberDice.exe D20 -n 10` to roll. There is no host RNG fallback.

## License

Copyright (c) 2026 whoiswei114514. [MIT + No Capture 1.1](LICENSE) (`LicenseRef-MITNC-1.1`), a source-available license with exclusions. See [the upstream license](https://github.com/the-shop/mitnc/tree/v1.1) for background.
