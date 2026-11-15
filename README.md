# 知微

一块常驻 Windows 桌面的硬件看板。机器的状态和手边的开关都在一屏里，扫一眼就知道，顺手就能调。

![知微默认外观](docs/shots/theme-light.png)

## 它能干什么

- **看硬件**：CPU、内存、存储（多分区）、显卡、网络、开机时长、系统版本
- **调开关**：音量（点按静音）、亮度（多屏 DDC/CI）、麦克风静音、蓝牙、Wi-Fi
- **放生活**：天气、汇率、时钟
- **用着顺手**：音乐控制、待办清单
- **随便改**：22 种卡片自由开关、11 套主题、拖拽排序、贴边停靠、紧凑模式

详细说明（含 20 多张截图）：**[功能.md](功能.md)**

## 下载

到 [Releases](../../releases) 下 `zhiwei-v0.1.0-win-x64.zip`，解压后双击 `知微.exe`，免安装。（压缩包名用拼音 `zhiwei` 是为了跨系统下载不出错，程序本身叫知微。）

**不需要装 .NET 运行时**：exe 自带运行时，解压即用（所以体积有 66 MB）。

> 没有做代码签名，首次运行 Windows 会弹 SmartScreen，点「更多信息 → 仍要运行」。

系统要求：Windows 10 1809+ / Windows 11，x64。

## 自己编

需要 .NET 10 SDK。

```bash
dotnet publish src/BentoPanel/BentoPanel.csproj -c Release -r win-x64 \
  --self-contained true -p:PublishSingleFile=true \
  -p:EnableCompressionInSingleFile=true -o dist
```

产物：`dist/知微.exe`（单文件，约 66 MB，自带 .NET 运行时）。

想换体积小一点的框架依赖版（目标机器需装 .NET 10 Desktop Runtime，约 25 MB），把 `--self-contained false` 传进去。

跑自检（57 项，含离屏截图）：

```bash
dist/知微.exe --selftest
```

截图输出到 `selftest-out/`。

## 隐私

只联网两个公开接口，不需要账号、不需要 API key：汇率（open.er-api.com，60 秒）、天气（open-meteo，10 分钟）。

没有遥测、没有埋点、没有崩溃上报、没有自动更新。其余数据全部来自本机系统 API。

## 目录结构

```
src/BentoPanel/     主程序（.NET 10 + WPF）
  Cards/            22 种卡片的注册表与视图
  Controls/         圆环、横条、浮层、右键菜单等自绘控件
  Services/         硬件采样、音量、亮度、麦克风、汇率、天气
  State/            版面与设置的本地存储
tools/              显示器探测等小工具
docs/shots/         文档截图
方案.md             改造记录
功能.md            功能说明（含截图）
```

## 许可

[MIT](LICENSE)
