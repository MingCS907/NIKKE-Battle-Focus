# 资源与依赖

## 视频解码环境

有配套 Windows 成品时，可以将其中完整的 `video-runtime` 文件夹复制到本项目根目录，保留运行库中的许可证文件。执行以下命令验证本地环境并同步脚本。

```powershell
.\build.ps1
.\video-runtime\python.exe -I -B -c "import av; print(av.__version__)"
```

也可自行准备运行库。当前配套版本使用 Windows x64 嵌入式 CPython 3.12.10 和 PyAV 19.1.0。以下命令供已有 Python 3.12 x64 和 pip 的开发者使用，安装依赖需要联网或本地 wheel 缓存。

1. 从 [Python 官网](https://www.python.org/downloads/windows/) 取得对应的 Windows embeddable package (64-bit)，将内容直接解压到空的 `video-runtime`，确保 `video-runtime/python.exe` 存在。保留 `python312._pth` 中的当前目录条目 `.`。
2. 用系统 Python 将 PyAV 安装到这个目录。保留随包分发的动态库和许可证。

```powershell
py -3.12 -m pip install --only-binary=:all: --target .\video-runtime -r .\requirements-video.txt
.\build.ps1
.\video-runtime\python.exe -I -B -c "import av; print(av.__version__)"
```

`VideoScan.Analyze` 以独立进程运行同目录下的 `decode.py`，从标准输出读取倒计时区域和低分辨率画面。视频在本机解码。请使用可信的 Python 和 PyAV 文件，避免把其他脚本或个人数据放进运行库目录，打包脚本会复制此目录。

## 编译时嵌入的数据

三个 `.bin` 文件是识别用的像素样本和颜色特征。记录连续排列，读取方式见对应源码。它们不包含可执行代码，缺少任意一个都会影响构建。

| 文件 | 记录格式 | 用途 |
| --- | --- | --- |
| `src/digits.bin` | 142 条，每条含分钟、秒钟各 1 字节及 52×21 灰度像素 | `TimerReader.cs` 识别倒计时 |
| `src/slots.bin` | 20 条，每条含 1 字节名称长度、UTF-8 名称和 9×8×3 颜色特征 | `VideoSlots.cs` 识别五个站位 |
| `src/cutins.bin` | 64 条，每条含区域编号、名称长度各 1 字节、UTF-8 名称和由区域决定长度的 RGB 数据 | `VideoScan.cs` 的 `zones` 定义各区域和降采样倍率 |

`src/sample.txt` 是内置演练轴。识别数据取自游戏画面，包内没有原始录像。当前提供已生成的数据，未提供从零重建倒计时和爆裂动画样本的完整素材及工具。`tests/build_slots.py` 可从指定原录像重新提取站位特征。

## 附加测试

以下测试针对特定原始录像的时间点和角色排列，不能仅靠同名的任意录像复现。无对应素材时只需运行基础测试。

- `tests/VideoChecks.cs` 用到「女王个突水莲刀99e展示」「蝎子boss」「喷子队」「水晶洞穴-水莲」「水晶洞穴-水莲刀-实战」。对应 MP4 放入根目录下的 `视频` 文件夹，准备好视频运行库后执行 `.\build.ps1 -VideoTest`。
- `tests/burst_frames.py` 从指定的 1080p 录像生成局部帧，可选「重开示例」和「bug待解决」。完整数据需约 5 GB 临时空间。以下测试仅回放像素，不会向游戏发键。

```powershell
.\video-runtime\python.exe -I -B tests\burst_frames.py
.\build.ps1 -BurstTest
```

- `tests/replay.py` 依赖 PyAV 和 Pillow，用于对照原始蝎子录像的倒计时识别结果。Pillow 仅用于这项附加测试。

## 发布说明

项目许可证待作者确定。游戏名称、画面衍生数据、示例及第三方依赖需分别确认使用和再分发范围。输入模块参考了 mouse 项目的实现，见 `src/BurstInput.cs` 与 `src/RapidClick.cs`。此处未附带 mouse 项目、Python、PyAV 或 FFmpeg 的运行文件。
