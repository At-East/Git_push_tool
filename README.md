# Git 推送助手（GitPushTool）

一个 Windows 原生图形化 Git 推送工具：登录 GitHub，选择本地文件夹，一键提交并推送。界面使用 **C# WinForms（.NET 9）**，窗口采用系统默认标题栏和原生控件，不依赖 PyQt5、Electron 或第三方 UI 框架。

![主界面](docs/main.png)

## 功能

- **GitHub 登录**
  - 访问令牌（经典令牌 / 细粒度令牌）
  - OAuth App 设备流浏览器授权（需要自己的 Client ID）
  - 登录状态加密保存，下次启动自动恢复并校验
- **指定文件夹推送**
  - 文件夹选择、最近文件夹、拖拽文件夹到窗口
  - 自动检测 Git 仓库、当前分支、origin、未提交变更、领先/落后提交
  - 非 Git 文件夹可一键初始化
  - 为没有 Git 身份的仓库自动配置 GitHub noreply 提交身份
- **提交与推送**
  - 暂存全部变更（遵守 `.gitignore`）
  - 自定义提交说明、本地分支
  - 推送并设置 upstream
  - 可选强制推送，使用 `--force-with-lease` 并二次确认
  - 大文件预检查：超过 50 MB 提醒，超过 100 MB 给出明确警告
- **GitHub 仓库操作**
  - 从当前账号的仓库列表中选择目标仓库（含私有仓库）
  - 直接创建空仓库，创建后自动填入地址
- **可视化反馈**
  - 实时彩色 Git 日志
  - 变更文件列表（状态、路径、大小），双击定位文件
  - 顶部概览：变更数、待推送提交、当前分支
  - 内置使用说明和常见问题

## 截图

| 登录 GitHub | 选择仓库 |
|---|---|
| ![登录](docs/login.png) | ![选择仓库](docs/repo-picker.png) |

| 新建仓库 | 提交流程 |
|---|---|
| ![新建仓库](docs/create-repo.png) | ![提交卡片](docs/push-card.png) |

## 运行要求

- Windows 10 / Windows 11（x64）
- [Git for Windows](https://git-scm.com/download/win)，且 `git.exe` 已加入 `PATH`
- **.NET 9 Desktop Runtime**（运行 `dist` 中的版本需要）

检查运行时：

```powershell
dotnet --list-runtimes
```

应能看到 `Microsoft.WindowsDesktop.App 9.x`。

## 直接运行

已发布的程序位于：

```text
git-push-tool\dist\GitPushTool.exe
```

双击运行，或：

```powershell
.\git-push-tool\dist\GitPushTool.exe
```

> **高 DPI 缩放**：程序使用 Per-Monitor V2 DPI 感知，并根据 96 DPI 设计尺寸自动缩放；在 125% / 150% 缩放下文字清晰、布局按比例放大，窗口大小会自动限制在当前屏幕工作区内。

`dist` 目录中的 4 个文件需要放在一起；也可以把整个目录压缩后复制到其他机器，但目标机器仍需安装 .NET 9 Desktop Runtime。若希望完全免运行时，请参考下方“打包为独立程序”。

## 从源码运行

需要 .NET 9 SDK：

```powershell
cd git-push-tool
dotnet run --project GitPushTool.csproj
```

或双击 `run.bat`（有 `dist` 时优先启动已发布版本）。

## 使用步骤

1. 点击右上角 **登录 GitHub**。
2. 推荐使用**细粒度访问令牌**：目标仓库的 `Contents` 设为 `Read and write`，`Metadata` 设为 `Read`。也可以使用勾选了 `repo` 权限的经典令牌。
3. 选择本地文件夹。如果文件夹还不是 Git 仓库，程序会询问是否初始化。
4. 填写仓库地址（`owner/repo` 或 `https://github.com/owner/repo.git`），或点击 **选择仓库** / **新建仓库**。
5. 确认分支和提交说明，点击 **提交并推送**。
6. 推送成功后可直接在浏览器打开仓库页面。

也可以把文件夹直接拖进窗口。

## 登录方式

### 方式一：访问令牌（推荐，开箱即用）

打开登录窗口的 **访问令牌** 标签页，粘贴令牌即可。

- 创建经典令牌：<https://github.com/settings/tokens/new?scopes=repo&description=Git%20%E6%8E%A8%E9%80%81%E5%8A%A9%E6%89%8B>
- 创建细粒度令牌：<https://github.com/settings/personal-access-tokens/new>

细粒度令牌至少需要：

- `Contents`：Read and write
- `Metadata`：Read

经典令牌需要勾选 `repo`。如果组织启用了 SAML SSO，还需要为令牌授权该组织，否则推送可能返回 403。

使用“新建仓库”功能时，令牌还需要有创建仓库的权限；部分细粒度令牌不支持创建仓库，这时请先在 GitHub 网页创建空仓库，再用“选择仓库”填入地址。

### 方式二：OAuth App 设备流

适合不想手动创建 PAT 的场景，但需要先创建自己的 OAuth App：

1. 打开 <https://github.com/settings/developers> → **OAuth Apps** → **New OAuth App**。
2. 填写任意名称和主页地址；Authorization callback URL 可以填 `https://github.com`（设备流不使用回调）。
3. 创建后在 OAuth App 设置中勾选 **Enable Device Flow**。
4. 复制 **Client ID**（不是 Client Secret），填入登录窗口的 **浏览器授权** 标签页。
5. 点击 **开始浏览器授权**，程序会显示一个 8 位代码并自动打开 GitHub 授权页，确认后自动完成登录。

## 安全设计

- 访问令牌使用 **Windows DPAPI**（`CryptProtectData`）加密，绑定当前 Windows 用户和本机，保存为 `%APPDATA%\GitPushTool\auth.dat`；不会以明文写入配置或日志。
- 推送时令牌通过 Git 的临时环境配置 `http.https://github.com/.extraheader` 传入，不会写进 remote URL、仓库 `.git/config` 或命令行参数。
- 程序只接受 `github.com` 的 HTTPS 仓库地址，避免把令牌发送到其他主机。
- 仓库地址中如果包含账号或令牌，程序会拒绝，避免凭据泄漏到 remote。
- 强制推送使用 `--force-with-lease`，并要求再次确认。
- 日志会对常见 GitHub Token 格式做脱敏。

> 说明：令牌需要交给本机 `git.exe` 用于 HTTPS 认证；同一 Windows 用户下的其他程序理论上可以读取进程环境。若对安全要求极高，建议使用 SSH 远程并自行管理密钥，或使用细粒度令牌并限制到单个仓库。

## 推送行为说明

- 提交前执行 `git add -A`，然后提交；`.gitignore` 中的文件不会被加入。
- 如果工作区没有新变更但已有本地提交，会直接推送这些提交。
- 分支不存在时自动创建；推送使用 `git push -u origin <branch>`。
- 非 Git 文件夹初始化时，可选生成基础 `.gitignore`（Windows/macOS 系统文件、IDE、常见缓存）。
- 仓库没有配置 `user.name` / `user.email` 时，使用 GitHub 账号和 `ID+login@users.noreply.github.com` 设置**仓库本地**身份，不修改全局 Git 配置。
- 不会自动执行 `git pull` / `merge` / `rebase`。远程有新提交时，推送会被拒绝并提示先拉取合并。
- 不自动使用 Git LFS；超过 100 MB 的文件需要先移出仓库或改用 LFS。

## 构建 / 发布

### 框架依赖发布（当前 `dist`）

推荐双击 `build.bat`（会自动绕过 PowerShell 脚本执行策略）。也可以手动运行：

```powershell
cd git-push-tool
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

输出：

```text
dist\GitPushTool.exe
dist\GitPushTool.dll
dist\GitPushTool.deps.json
dist\GitPushTool.runtimeconfig.json
```

目标机器需要 .NET 9 Desktop Runtime。

### 打包为独立程序（可选）

如果希望目标机器不安装 .NET 运行时，可以将项目改为自包含发布：

```powershell
dotnet publish GitPushTool.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o dist-standalone
```

首次执行需要从 NuGet 下载 Windows Desktop 运行时包，生成的单文件体积会明显增大（约 100 MB 以上）。当前 `dist` 采用框架依赖方式，体积更小。

## 自检与测试

程序内置无界面自检，会创建系统临时目录中的两个本地 Git 仓库，验证初始化、提交、推送、状态解析和 DPAPI 加密往返：

```powershell
.\git-push-tool\dist\GitPushTool.exe --self-test
Get-Content .\self-test.log
```

预期最后一行：

```text
自检结果：全部通过
```

其他诊断参数：

```powershell
GitPushTool.exe --version
GitPushTool.exe --ui-smoke
GitPushTool.exe --screenshot out.png
```

## 常见问题

**提示未找到 Git**

安装 Git for Windows 后重启终端/程序，或确认 `git.exe` 所在目录在 `PATH` 中。

**401 / 登录已失效**

令牌过期或被撤销。重新登录并创建新令牌。

**403 / 没有权限**

- 确认令牌拥有 `Contents: Read and write`（经典令牌为 `repo`）。
- 组织仓库可能需要 SAML SSO 授权。
- 分支可能受保护，需要改用 Pull Request。

**推送被拒绝（non-fast-forward）**

远程分支包含本地没有的提交。先执行 `git pull` 合并，再推送；确认不会覆盖他人工作时才使用强制推送。

**文件太大**

GitHub 单文件上限 100 MB。移出大文件、加入 `.gitignore`，或使用 Git LFS。

**无法连接 GitHub / SSL 错误**

检查系统代理、防火墙和网络。程序使用 .NET 系统代理访问 GitHub API，使用 Git 自身的代理配置执行推送。可设置 `HTTP_PROXY` / `HTTPS_PROXY` 环境变量后重启程序。

**中文文件名显示为转义字符**

程序向 Git 传入了 `-c core.quotepath=false`；如果仍然出现，检查 Git 版本或仓库配置。

## 项目结构

```text
git-push-tool/
├─ App/
│  ├─ AppSettings.cs        # 设置、日志路径、原子写入
│  ├─ SecureStore.cs        # Windows DPAPI
│  ├─ Models.cs             # 账号、仓库、变更模型与安全存储
│  ├─ GitHubClient.cs       # GitHub REST API、OAuth 设备流
│  ├─ GitService.cs         # Git 命令、状态解析、错误翻译
│  ├─ Formatting.cs         # 大小/计数格式化、Token 脱敏
│  └─ SelfTest.cs           # 端到端自检
├─ UI/
│  ├─ Theme.cs              # 配色、字体、图标、控件工厂
│  ├─ Controls.cs           # 圆角卡片/按钮、步骤头、统计卡
│  ├─ MainForm.cs           # 主窗口与推送流程
│  ├─ LoginForm.cs          # 两种 GitHub 登录方式
│  ├─ RepoPickerForm.cs     # 仓库列表选择
│  └─ CreateRepoForm.cs     # 新建空仓库
├─ Assets/icon.ico
├─ docs/                    # 界面截图
├─ Program.cs               # 入口、单实例、异常处理、诊断模式
├─ GitPushTool.csproj
├─ app.manifest             # 标准窗口、Per-Monitor V2 DPI
├─ build.ps1
├─ build.bat
├─ run.bat
└─ README.md
```

## 已知限制

- 仅支持 Windows（DPAPI 与 WinForms）。
- 仅支持 `github.com`，暂不支持 GitHub Enterprise。
- 不内置 Git LFS、Pull Request、Issue 管理或分支合并功能。
- 暂不处理 Git 子模块（submodule）的递归推送。
- 框架依赖版本需要目标机器安装 .NET 9 Desktop Runtime。

## 版本

`1.0.1` · 2026-12
