# CodePack · 代码合并

把一个项目里的源码合并成 **一份 UTF-8 TXT**，每个文件前都标有相对路径。适合在网页 AI 对话限制附件数量时，分享一组相关代码。

**[下载 Windows 版 CodePack.exe](https://github.com/Deadgoa14/CodePack/releases/latest/download/CodePack.exe)** · [查看发布记录与校验值](https://github.com/Deadgoa14/CodePack/releases)

Windows 10 / 11 · .NET Framework 4.8 或更高版本 · 单个 EXE，免安装 · 本地处理，无需联网

![使用 CodePack 预览天气项目，排除 debug.ts 与 tests，加入 README.md 并导出 TXT](docs/demo.gif)

## 快速开始

1. 把项目文件夹拖到 EXE 图标上，或打开程序后点击「选择文件夹」。不传路径时，程序扫描当前工作目录。
2. 展开目录，**点复选框决定是否合并，点文件名预览内容**。默认选中常见源码、脚本和配置文件。也可以手动勾选 Markdown、TXT 等文本。
3. 点击「合并为 TXT」并选择保存位置。演示中省略了系统保存对话框。完成后点击「定位文件」，如有跳过项，可点「查看详情」。

| 列表样式 | 含义 |
| --- | --- |
| 绿色底、对勾 | 已选中，会写入 TXT |
| 蓝色底、横线 | 文件夹内仅选中部分文件，右侧显示已选数和可选数 |
| 浅灰底、删除线 | 未选中，勾选后即可加入 |
| 深灰底、删除线 | 被规则排除或无法选择，原因显示在右侧 |

蓝色边框标出当前预览的项目，不影响勾选。搜索按文件名或相对路径过滤列表，**搜索不会取消隐藏项的勾选**。「仅选代码」和「全部取消」对整个项目生效。

## 输出示例

以 WeatherDesk 项目为例，输出文件默认为 `WeatherDesk-代码合并.txt`。

```text
===== 代码合并 TXT =====
项目: WeatherDesk

===== 文件: src/forecast.ts =====
export function forecast(city: string, degrees: number) {
  return city + ' · ' + degrees + '°C';
}

===== 文件: src/index.ts =====
import {forecast} from './forecast';
console.log(forecast('上海', 26));
```

> 上传前请检查源码和配置中的密钥、个人信息及保密内容。程序不会自动脱敏。合并可以减少附件数量，单文件大小和模型上下文仍受平台限制。

## 排除文件和目录

在右侧编辑规则，点击「应用规则」。名称不区分大小写，支持逗号、分号或换行分隔，路径可用正斜杠或反斜杠。

| 示例 | 匹配范围 |
| --- | --- |
| `.idea, .gitignore, .Build, .bin` | 任意层级的同名文件或目录 |
| `src/private` | 项目根目录下的指定路径 |
| `*.log, *.generated.cs` | 匹配文件名，星号不跨目录 |
| `src/**/test?.py` | 匹配 src 及子目录中的 test1.py 等文件，问号代表一个字符 |

默认排除 `.git`、`node_modules`、`.env`、常见构建目录等。被排除的目录只显示名称，不扫描内部文件。要重新允许某项，请移除对应规则并应用。程序不解析 `.gitignore` 的内容。链接和其他重解析点会跳过，常见二进制文件不可勾选。

## 记住项目设置

- 即使没有导出，勾选和已应用的规则也会自动保存。按 F5 刷新或重新打开同一目录即可恢复。
- 勾选整个文件夹会选中其中所有可选文件。新增文件继承所属目录的手动选择。没有手动设置时，按文件类型判断。
- 「仅选代码」清除项目的手动选择。「恢复默认」再点「应用规则」可恢复默认排除规则。
- 设置保存在当前账户注册表 `HKEY_CURRENT_USER\Software\CodePack\Projects`。以项目完整路径的 SHA-256 哈希区分项目，记录相对路径、选择和规则，不写入项目配置文件，不保存源码内容。移动或重命名根目录会视为新项目。

## 编码和保存

支持 UTF-8、带 BOM 的 UTF-16 和 UTF-32。无 BOM 的 UTF-8 解码失败后尝试 GB18030，旧编码可能误判。输出为带 BOM 的 UTF-8。程序跳过自己生成的合并文件，先写临时文件，再替换目标。按 Esc 可取消。底部大小按源文件估算。

## 从源码构建

在 Windows 下进入仓库目录，用 PowerShell 运行以下命令。构建使用 .NET Framework 自带的 C# 编译器，不需要 NuGet。

```powershell
.\build.ps1
.\build.ps1 -Test
```

第一条命令生成 `发布\代码合并.exe`。第二条会重新构建并运行测试，覆盖编码、排除规则、勾选样式、跨进程持久化和 2,500 个文件的目录。界面测试需要 Windows 桌面会话。

| 文件 | 用途 |
| --- | --- |
| [Window.xaml](src/Window.xaml) | WPF 界面和列表样式 |
| [App.cs](src/App.cs) | 扫描、预览与导出交互 |
| [Core.cs](src/Core.cs) | 文件树、规则匹配、编码和合并 |
| [ProjectSettings.cs](src/ProjectSettings.cs) | 按项目保存勾选和排除规则 |
| [Tests.cs](tests/Tests.cs) | 功能和界面测试 |
