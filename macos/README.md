# PawCursor 2.4.2 for macOS

从猫咪、仓鼠、雪貂和鸟类中挑个伴，也可以请来卜卜和五球。Mac 版复用 [PawCursor 2.4.2](../README.md) 的动作、造型和音效，用 AppKit 显示控制台和可以点击穿透的悬浮窗口。

**macOS 14 及以上** · Apple 芯片和 Intel 共用 Universal 安装包。音效、造型和动画均包含在本地，动画和互动可离线使用，无需另装 .NET。[查看 Mac 版本和校验文件](https://github.com/miniongk/PawCursor/releases/tag/v2.4.2) · [Gitee 下载](https://gitee.com/miniongk/PawCursor/releases/tag/v2.4.2)。

## 经典跟随

在「伙伴 → 陪伴方式」里选「经典跟随」，再点「换到桌面」。小猫会随指针变向，停下时回头坐好，点击时朝落点拍爪。向上移动时，它会给箭头留出空间。

- 光标变成文字插入符、十字线或窗口缩放箭头时，伙伴和玩具默认淡出。拖选文字时，伙伴会等你松手。从普通箭头开始拖动时，它可以继续跟着你。
- 选中经典跟随后，可在「设置」中选择「让开」「继续跟随」或「暂时隐藏」，也能分别调整指针避让、拖选保护和点击标记。经典跟随只需系统提供的指针信息，不读取文字，也不需要屏幕录制权限。

[查看经典跟随设置](../docs/studio-mac-classic.png)

## 智能陪伴

- 在「伙伴 → 陪伴方式」选择「智能陪伴」，到「设置 → 跟随距离」选近一点、适中或多留空间。单击松开时小猫会拍爪，拖选文字时它会等你。把指针快速甩远再停住，试试让它跑起来飞扑。沿着小猫身体绕一圈，看它会不会转晕。
- 喜欢贴紧指针可以选「贴身互动」。需要安静时，选择固定位置，或打开「减少动作，安静陪伴」。
- **就近找空白默认关闭**。关闭时按距离避让。打开「设置 → 就近找空白」后才会请求 macOS 的屏幕录制权限。可以拒绝，或随时关掉开关，其他互动仍可使用。允许后如有系统提示，请重新打开应用。
- 只在智能陪伴、非减少动作且指针停稳时，按需取指针附近一小块画面的颜色，每秒最多一次。只在本机计算边缘密度，采样图像不落盘、不上传。拖选、暂停或打开控制台时不会启动新取样。

## 安装和上手

1. 下载 [DMG 安装包](https://github.com/miniongk/PawCursor/releases/download/v2.4.2/PawCursor-2.4.2-macOS-Universal.dmg) 或 [ZIP 压缩包](https://github.com/miniongk/PawCursor/releases/download/v2.4.2/PawCursor-2.4.2-macOS-Universal.zip)，任选其一。
2. 打开 DMG，将 PawCursor 拖到 Applications，再推出映像。也可以解开 Universal ZIP，将 `PawCursor.app` 移到“应用程序”。两者只选一种。
3. 在“应用程序”启动 PawCursor。首次打开会进入控制台。选一位伙伴，点 **换到桌面** 或按回车键。之后按 **⌥ P** 或点菜单栏爪印可重新打开。
4. **Esc**、**⌘ W** 和左上角关闭按钮会收起面板，放弃尚未确认的试选。在菜单栏爪印里可以暂停、切回、静音或退出。

安装包使用本地临时签名，未做 Developer ID 签名和 Apple 公证。在下载目录运行 `shasum -a 256 PawCursor-2.4.2-macOS-Universal.dmg`（ZIP 请相应替换后缀），与 [SHA256SUMS-macOS.txt](https://github.com/miniongk/PawCursor/releases/download/v2.4.2/SHA256SUMS-macOS.txt) 中对应的值比对。仅在确认来源且信任这份副本的情况下，按照 [Apple 的首次打开说明](https://support.apple.com/zh-cn/102445) 操作。

在小伙伴页选择种类和预设，调整花色、配件或身体描边，先在预览区试试。也可以[看看小熊猫和凯米尔色缅因的动作](../docs/new-friends.gif)。

![PawCursor 的 macOS 控制台和小伙伴选择页](../docs/studio-mac.png)

## 检查更新

打开「设置 → 检查更新」，可以分别查看主程序和伙伴包。默认每天自动检查一次，可关闭或手动切换 Gitee 和 GitHub。确认下载后，程序会校验更新清单的签名和文件摘要。主程序更新使用通用 DMG，伙伴包可以在运行时更新。

## 互动

| 伙伴 | 点按 | 右键 | 中键或 ⌥ 点按 |
| --- | --- | --- | --- |
| 猫咪、小熊猫、仓鼠、雪貂 | 拍左爪 | 拍右爪 | 双爪拍击 |
| 小黄鸭、鹦鹉、麻雀、乌鸦 | 左翼轻拍 | 右翼轻拍 | 双翼拍击 |
| 蛇 | 向左轻点 | 向右轻点 | 探头轻点 |
| 奶蛙 | 左手拍击 | 右手拍击 | 双手拍击 |
| 23 款卜卜 | 弹跳 | 比心 | 应援 |
| 16 组五球造型 | 弹跳 | 比心 | 五球同台时向指针方向接力跳 |
| 暹罗猫 × 经典橙卜 | 弹跳互动 | 卜卜比心，小猫歪头 | 应援 |

- 用滚轮或触控板双指滚动试试翻滚。在“双宠”预览区左右移动指针，看卜卜从暹罗猫头顶跃过。
- 在“动作”里可以试洗脸、踩奶、三连拍、飞扑、追逐、并排休息等动作。打开控制台时，桌面伙伴会暂时收起。
- 小动物可以搭配激光红点、小鱼干、毛线球、羽毛、小老鼠或自定义 PNG。玩具跟在系统指针旁，不修改系统指针或点击位置。
- 所有伙伴都可固定在四角，或点“3 秒后取点”后移动鼠标。也可以把鼠标移到目标后按 F2（部分键盘需按 Fn），再按回车确认。固定位置时会避开菜单栏和程序坞。
- 伙伴、体型和位置需要确认。音量、静音、玩具和语言即时生效。四组音量独立保存，可切换简体中文、繁體中文、English、日本語和 한국어。
- 快捷键冲突时可从菜单栏打开，或在设置中关闭快捷键。程序读取鼠标位置、按键和滚动事件，快捷键使用系统注册接口。自定义图片在本机保存一份缩略图。程序不记录输入内容，自动检查更新可关闭。可选的局部取色详见上文。

## 从源代码构建

Mac 版的[构建源码](https://github.com/miniongk/PawCursor/tree/97b43036ae42b6995c52bb6c6cc7a6d15180a3b4)和[通用包验证记录](https://github.com/miniongk/PawCursor/actions/runs/52417452395/job/162146772790)可在 GitHub 查看。

需要安装 .NET 10 SDK、Rust 1.95、Xcode 命令行工具和 Python 3。首次还原 NuGet 依赖需要网络。以下命令从仓库根目录执行。

```sh
# 本机架构，输出到 bin/mac-<架构>/
bash macos/Scripts/build.sh

# 动画、透明缓冲区和动作触发的无窗口测试，可在 Windows 上运行
dotnet run -c Release --project macos/PawCursor.csproj -- --stress-test
```

分别在 Apple 芯片和 Intel Mac 上构建后，把同一提交生成的 `PawCursor-osx-arm64.zip` 和 `PawCursor-osx-x64.zip` 放入同一个目录。在 Mac 上执行以下命令即可生成通用安装包。

```sh
bash macos/Scripts/universal.sh /path/to/slices
```

[发布测试](../.github/workflows/runtime-lab.yml) 会在两种架构上分别编译并启动 AppKit 窗口，检查动画、音效资源、双宠图层、控制台和偏好恢复。合并时对五个 Mach-O 文件逐一核对架构、重新签名、打开 ZIP 并只读挂载 DMG。截图使用应用自身的视图缓存，测试不会移动系统指针或覆盖个人偏好。运行测试的 Mac 不一定有外接扬声器。

如果只调整打包过程，[Mac 专用工作流](../.github/workflows/macos.yml) 会先核对最近的构建。仅当推送者是仓库所有者、应用源文件和编译步骤完全相同、两台 Mac 都已验证通过且构建产物仍有效时，才会复用两份程序。Actions 记录会标出来源运行编号，仍会重新签名、安装和验证通用包。手动触发时始终重新编译。

## 代码和素材

- [Engine](Engine) 通过 NativeAOT 调用共享动作代码，以 SkiaSharp 生成透明帧和本地资源。
- [Native](Native) 处理 AppKit 入口、菜单栏、跨屏定位、独立透明窗口、触控板、音效及控制台。
- [Scripts](Scripts) 生成应用图标、组合二进制、签名、测试和打包。

自 v2.3.0 标签后的开发版本起，代码采用 [MIT + NO CLAUDE（MITNC-1.0）](../LICENSE)，再分发须保留第 2 条。卜卜、五球、奶蛙形象及其衍生素材的权利说明见 [NOTICE.txt](../NOTICE.txt)。这是非官方歌迷作品。感谢 Bitan Paul 的 [Cat Cursor](https://www.catcursor.space/) 带来的灵感，也欢迎大家购买原作支持作者。
