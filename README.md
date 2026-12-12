# Git 推送助手

Windows WPF 图形化 Git 推送工具：登录 GitHub，选择文件夹，一键提交并推送。

![主界面](docs/main.png)

## 运行

要求：Windows 10/11 x64、Git for Windows（`git.exe` 在 PATH）、.NET 9 Desktop Runtime。

双击 `启动 Git 推送助手.bat`，或运行 `release\GitPushTool.exe`。`release` 中的 4 个文件需放在一起。

## 编译

需要 .NET 9 SDK。双击 `构建程序.bat`，或：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-all.ps1
```

输出到 `release/`。也可以：

```powershell
dotnet run --project GitPushTool.Wpf.csproj
```

## 使用

1. 点击 **登录 GitHub**，粘贴访问令牌
   - 细粒度令牌：`Contents` = Read and write，`Metadata` = Read
   - 经典令牌：勾选 `repo`
2. 选择本地文件夹
3. 选择已有仓库，或点击“新建仓库”
4. 确认分支和提交说明，点击 **提交并推送**

非 Git 文件夹会询问是否初始化。`.gitignore` 只忽略 `bin/`、`obj/` 等编译缓存，源码和 `release/` 都会保留。

## 安全

- 令牌使用 Windows DPAPI 加密，保存在 `%APPDATA%\GitPushTool\auth.dat`
- 令牌不写入项目文件、remote URL、`.git/config` 或日志
- 仅支持 `github.com` 的 HTTPS 仓库；强制推送使用 `--force-with-lease`

源码在仓库根目录，项目文件为 `GitPushTool.Wpf.csproj`。

版本 `1.0.2` · WPF / .NET 9
