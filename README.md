# Git 推送助手

Windows 原生 WPF 桌面 Git 推送工具：登录 GitHub，选择本地文件夹，一键提交并推送。

当前目录同时包含源码和已编译程序：

- 源码：根目录下的 `.xaml`、`.cs`、`Core/`、`GitPushTool.Wpf.csproj`
- 程序：`release/`
- 截图：`docs/main.png`

![主界面](docs/main.png)

## 直接运行

双击：

```text
启动 Git 推送助手.bat
```

或运行：

```text
release\GitPushTool.exe
```

`release` 目录中的 4 个文件需要放在一起。

运行要求：

- Windows 10 / 11 x64
- Git for Windows，`git.exe` 已加入 PATH
- .NET 9 Desktop Runtime

## 编译

需要 .NET 9 SDK。

双击：

```text
构建程序.bat
```

或：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-all.ps1
```

也可以直接：

```powershell
dotnet build GitPushTool.Wpf.csproj -c Release
dotnet run --project GitPushTool.Wpf.csproj
```

编译结果会发布到 `release/`。

## 目录结构

```text
git-push-tool/
├─ App.xaml / App.xaml.cs
├─ MainWindow.xaml / MainWindow.xaml.cs
├─ LoginWindow.xaml / LoginWindow.xaml.cs
├─ RepoPickerWindow.xaml / RepoPickerWindow.xaml.cs
├─ CreateRepoWindow.xaml / CreateRepoWindow.xaml.cs
├─ Core/                     # GitHub API、Git 操作、DPAPI、自检
├─ Assets/icon.ico
├─ docs/main.png
├─ release/                  # 已编译程序
│  ├─ GitPushTool.exe
│  ├─ GitPushTool.dll
│  ├─ GitPushTool.deps.json
│  └─ GitPushTool.runtimeconfig.json
├─ GitPushTool.Wpf.csproj
├─ app.manifest
├─ GlobalUsings.cs
├─ build-all.ps1
├─ 构建程序.bat
├─ 启动 Git 推送助手.bat
├─ README.md
└─ .gitignore
```

## 使用

1. 点击 **登录 GitHub**
2. 粘贴访问令牌
   - 细粒度令牌：`Contents` = Read and write，`Metadata` = Read
   - 经典令牌：勾选 `repo`
3. 选择本地文件夹
4. 选择已有仓库，或新建仓库
5. 确认分支和提交说明，点击 **提交并推送**

如果文件夹还不是 Git 仓库，程序会询问是否初始化。

## 推送当前文件夹

可以直接用本程序选择 `git-push-tool` 文件夹：

- 分支：`main`
- 提交说明：例如 `更新 Git 推送助手源码与程序`
- 点击“提交并推送”

`.gitignore` 只忽略 `bin/`、`obj/` 等编译缓存，不会忽略源码和 `release/`。

## 安全

- 令牌使用 Windows DPAPI 加密，保存到 `%APPDATA%\GitPushTool\auth.dat`
- 令牌不写入项目文件、remote URL、`.git/config` 或日志
- 只接受 `github.com` 的 HTTPS 仓库地址
- 强制推送使用 `--force-with-lease` 并二次确认

## 版本

`1.0.2` · WPF / .NET 9
