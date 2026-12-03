# WinRemain

Windows 系统备份与还原工具（WinUI 3 / .NET 10）。

把「重装系统后要恢复的一切」打包成一个可识别的备份目录：应用列表、开始菜单、用户文件夹、Program Files、ProgramData、字体、主题、驱动、开机启动项、打开方式、右键菜单、环境变量、Wi-Fi 配置。

## 特性

- **TrustedInstaller 提权**：内置托管实现，无需外部 NSudo 可执行文件。程序以管理员身份启动后，通过 `winlogon` 的 SYSTEM 令牌拉起自身 helper，helper 再取得 `TrustedInstaller.exe` 服务进程令牌，以 `CreateProcessWithTokenW` 运行 robocopy / reg / pnputil / netsh，因此连管理员都读不到的目录（如 `C:\Windows\CSC`）也能备份。
- **单项失败即时询问**：任一备份项失败时立刻弹窗，可选择「重试」「跳过」或「取消全部」，而不是等全部跑完只报一句「备份失败」。
- **三态勾选**：树形勾选支持父节点半勾选（减号），自绘覆盖层保证在浅色/深色主题下都能看清。
- **备份识别与还原**：读取备份目录中的 `manifest.json` 还原全部项目，逐项显示大小与状态。
- **中英双语**、浅色/深色主题跟随系统。

## 目录结构

```
winui/                  WinUI 3 前端与全部业务逻辑
  Program.cs            自定义入口（支持 --ti-helper 子进程模式）
  TrustedInstaller.cs   托管提权实现（P/Invoke）
  BackupRunner.cs       备份执行引擎（robocopy / reg / pnputil / netsh）
  Restore.cs            还原引擎
  MainWindow.xaml(.cs)  主界面
  *Catalog.cs           各类项目的枚举器
src/                   旧版 Win32 C++ 实现（已由 winui 取代，保留参考）
tools/make_icon.py     用 Pillow 生成图标与多尺寸 ico
assets/                图标源文件
```

## 构建

```bat
build.bat
```

等价于：

```bat
dotnet publish winui\WinRemain.csproj -c Release -o dist
```

产物为 `dist\WinRemain.exe`，需要 .NET 10 桌面运行时。

## 使用

1. 启动后程序会请求管理员权限（UAC）。
2. 在「备份」页勾选要备份的项目，选择目标目录。
3. 勾选「提高权限」以 TrustedInstaller 身份执行，能覆盖更多受保护路径，但速度较慢。
4. 点击「开始备份」。还原时切换到「还原」页，选择备份目录即可。

## 说明

备份目标默认 `D:\SystemBackup`，可在界面修改；配置保存在 exe 同目录的 `config.json`。
