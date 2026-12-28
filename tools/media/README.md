# Windows 固定媒体包

在仓库根目录用 Python 3 标准库离线生成基包和索引。以下命令使用独立的构建目录。

```powershell
$out = 'bin\split'
python tools\media\pack.py --out "$out" --index "$out\obj\MediaIndex.g.cs"
```

编译 Windows 主程序时定义 `PAW_SPLIT`，把生成的 `MediaIndex.g.cs` 和 `src\MediaStore.cs` 一起交给编译器。保留原有的品牌图和图标嵌入参数，去掉下表所列资源的 `/resource` 参数。发布时把 `Content` 放在主程序旁，索引源文件只在编译时使用。未定义 `PAW_SPLIT` 的构建沿用原有嵌入方式。

| `Content` 下的文件 | v2.3 原始资源 | 文件数 |
| --- | --- | ---: |
| `portraits.pawbase` | `assets/cat0.png` 至 `cat13.png` | 14 |
| `pocket.pawbase` | `assets/Parts.bin`、`assets/Shelf.png` | 2 |
| `effects.pawbase` | `sounds/*.wav` | 11 |
| `voices.pawbase` | `tools/animals/sounds/pal-*.wav` | 33 |

每个基包由固定清单中的原始文件按顺序连接。索引把包名、包大小、条目偏移、长度和 SHA-256 固定在主程序里。单个条目最大 2 MiB，单包最大 4 MiB。更新这些素材时需要把基包和主程序一起重新构建。运行时新增伙伴沿用独立的加载流程。

程序启动时沿用公仔图的完整性预检，按 64 KiB 分块读取。实际解码和混音前再读取并校验所需条目。公仔图不可用时保留猫模式，旧头像损坏时使用现有模型生成头像，缺失的录音使用短静音片段。最近一次失败可从 `MediaStore.LastError` 读取。`MediaStore.VerifyAll()` 逐项检查，遇到错误立即抛出包含包名和条目名的异常。

在 Windows 上执行 `python tools\media\check.py` 可用 .NET Framework 的 C# 5 编译器独立验证嵌入版和分包版。测试在临时目录中比较原始字节、头像、货架图及四档音量的混音结果，随后模拟丢包、截短、追加字节和首尾单比特损坏。
