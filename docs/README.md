# 轻档 QingArchive

曾叔说财的 Windows x64 桌面压缩工具。支持创建 ZIP、7z，浏览和解压 ZIP、7z、RAR。

[下载 Windows x64 便携版](https://github.com/alida82/QingArchive/releases/latest/download/QingArchive-Windows-x64.zip) · [查看版本记录](https://github.com/alida82/QingArchive/releases)

## 开始使用

解压整个便携包，进入 `app` 文件夹，双击 `QingArchive.exe`。移动应用时，请一起移动旁边的 `engine` 文件夹。

- 把压缩包拖进窗口即可浏览目录、大小和 CRC-32。可解压全部内容，也可按 Ctrl 多选文件再解压。
- 点击“解压到同名文件夹”，`照片.2026.zip` 会解压到旁边的 `照片.2026` 目录。也可以直接解压到当前文件夹。遇到已存在的同名文件会跳过。
- 点击“新建压缩包”可将文件或文件夹保存为 ZIP 或 7z。
- 在“设置”中启用资源管理器右键菜单后，即可右键压缩或解压。右键解压在后台完成，出错时会弹出提示。双击压缩包仍会打开浏览窗口。

当前支持未加密的单卷压缩包。完整操作说明见 [使用说明](../app/使用说明.txt)。

## 从源码构建

在装有 .NET Framework 4.x 编译器的 64 位 Windows 上，从仓库根目录运行 PowerShell 命令：

```powershell
.\tools\build.ps1
```

输出文件为 `app/QingArchive.exe`。桌面界面使用 C# 和 Windows Forms，程序图标使用「曾叔说财」的橙色哑光圆标拉链设计。

## 第三方组件

本项目使用 Igor Pavlov 的 7-Zip 26.06。引擎采用 GNU LGPL 及其余适用条款，RAR 解码部分另有 unRAR 限制。详见 [7-Zip 许可说明](../app/engine/License.txt)、[上游源码](https://github.com/ip7z/7zip/tree/26.06) 和 [7-Zip 官网](https://www.7-zip.org/)。发布页也提供对应的原版引擎源码包。
