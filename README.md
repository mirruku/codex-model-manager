# Codex 模型管理

Codex 模型管理是一款面向 Windows 的 Codex 配置工具，用于以可视化方式维护自定义模型、服务商和推理能力配置。应用直接读写 Codex 的 `config.toml` 与模型目录 JSON，在完成修改的同时保留配置中的其他内容。

![主界面](docs/screenshot.png)

![设置面板](docs/settings.png)

## 功能特性

- **模型管理**：新增、编辑、重命名和删除模型；配置模型名、显示名、推理开关、可用推理强度、默认强度、上下文窗口及图片输入。
- **服务商管理**：维护服务商名称、Base URL、API Key 或环境变量认证。
- **当前模型**：将选定模型设为当前模型，并同步 Codex 的模型、服务商、推理强度与上下文窗口设置。
- **配置操作**：打开 `config.toml`、从磁盘重新载入配置；存在未保存修改时进行确认。
- **设置**：主题颜色、界面圆角、保存行为以及 Codex 配置目录。
- **配置安全**：仅修改应用管理的字段，写入前校验，支持失败回滚与旧文件备份。

## 系统要求

- Windows 10 或 Windows 11（x64）
- .NET Framework 4.8（Windows 10/11 自带）
- Microsoft Edge WebView2 Runtime（Windows 11 和已安装新版 Edge 的 Windows 10 默认提供）
- 使用生成的配置需要支持自定义服务商与模型目录的 Codex 客户端或 CLI

## 运行

发布目录为 `release\CodexModelManager`，整个目录约 2.1 MB。运行时需要保留目录内的全部文件。

```text
release\CodexModelManager\Codex Model Manager.exe
```

也可以双击项目根目录的 `启动.cmd`。

默认读取环境变量 `CODEX_HOME` 指定的目录；未设置时读取 `%USERPROFILE%\.codex`。可通过命令行指定其他目录：

```text
Codex Model Manager.exe --codex-home=D:\path\to\.codex
```

保存配置后，重新启动 Codex 客户端或 CLI 即可使用新配置。

## 使用说明

### 模型

左侧列表展示模型目录中的全部模型。选中模型后，可在右侧编辑以下内容：

- 模型名（模型目录中的 `slug`）
- 显示名
- 是否启用推理
- 可用的推理强度及默认强度
- 上下文大小（tokens）
- 是否支持图片输入

点击“添加模型”创建新模型，点击“保存”提交修改。模型至少需要保留一个；删除前会要求确认。

### 服务商与协议

服务商配置包含名称、Base URL 和认证信息。认证方式支持两种：

- **API Key**：写入 `experimental_bearer_token`
- **环境变量**：写入 `env_key`

已保存的 API Key 仅以掩码形式显示。保存时保持输入框为空不会覆盖现有密钥；切换到另一种认证方式时会同步更新对应的配置键。

新建服务商时会自动写入 OpenAI Responses 协议：

```toml
wire_api = "responses"
```

Codex 当前仅支持 OpenAI Responses API。Chat Completions（`wire_api = "chat"`）已被新版 Codex 移除；Anthropic Messages 等其他协议需要先通过外部网关转换为 Responses API，本应用不提供协议转换功能。已有服务商的 `wire_api` 值会按原样保留。

### 当前模型

“当前模型”标记表示该模型是 Codex 配置中的活动模型。对于非当前模型，可以使用“设为当前”将其切换为活动模型。切换时会更新：

- `model`
- `model_provider`
- `model_context_window`
- `model_reasoning_effort`

若在设置中开启“保存后设为当前模型”，每次保存都会同时将模型设为当前模型。

## 设置

侧栏底部的设置面板包含以下选项：

| 设置项 | 说明 |
| --- | --- |
| 主题颜色 | 默认 `#5B8DEF`；支持预设颜色、系统取色器、HEX 输入和恢复默认。按钮文字与强调文字的颜色会根据所选颜色自动调整对比度。 |
| 界面圆角 | 小、中、大三档，默认“中”。输入框、按钮、卡片与弹窗使用统一的圆角档位。 |
| 保存后设为当前模型 | 开启后，保存任意模型都会同时将其设为当前模型；默认关闭。 |
| Codex 配置目录 | 显示当前配置目录，并可直接打开该目录。 |

界面偏好保存在本机，重启后继续生效，不会写入 Codex 配置文件。

## 配置写回规则

| 界面字段 | 写入位置 |
| --- | --- |
| 模型名 | `models[].slug`；当前模型同时写入顶层 `model` |
| 显示名 | `models[].display_name` |
| 推理、推理强度 | `models[].supported_reasoning_levels`、`default_reasoning_level` |
| 默认强度 | 当前模型同时写入 `model_reasoning_effort` |
| 上下文大小 | `models[].context_window`、`max_context_window`；当前模型同时写入 `model_context_window` |
| 图片输入 | `models[].input_modalities`、`supports_image_detail_original` |
| 服务商名称 | `[model_providers.<id>].name` |
| Base URL | `[model_providers.<id>].base_url` |
| 协议 | 新建服务商时写入 `[model_providers.<id>].wire_api = "responses"` |
| API Key | `[model_providers.<id>].experimental_bearer_token` |
| 环境变量 | `[model_providers.<id>].env_key` |

模型能力写入 `model_catalog_json` 指向的模型目录文件；未配置该项时，使用并创建 `.codex\models.json`。设置当前模型时还会同步 `model_provider`；自定义服务商会写入 `preferred_auth_method = "apikey"` 与 `forced_login_method = "api"`。

## 配置安全

- 仅修改上表涉及的配置键。`config.toml` 中其他配置段、注释、顺序和换行风格保持不变；模型目录中未在界面展示的字段也会原样保留。
- 写入前使用 Tomlyn 重新解析并校验配置，先写入临时文件再替换目标文件；多文件写入失败时尝试回滚。
- 覆盖前将旧文件备份至 `.codex\model-manager-backup\*.bak`。
- Codex 只记录一个当前服务商，模型与服务商的对应关系保存在 `.codex\.codex-model-manager.json`。在界面中切换模型时会同步当前服务商；删除该文件后，应用会根据当前配置重新推断对应关系。
- 新建模型时，如果模型目录中已有条目，会沿用现有模型的 `base_instructions` 与 `model_messages` 字段；空目录则写入内置的基础编码指令。

## 技术架构

- **界面**：TypeScript、React、Vite 和手写 CSS；图标为 SVG 组件。
- **桌面外壳**：.NET Framework 4.8 WinForms，通过 Microsoft Edge WebView2 加载界面。
- **后端**：C#，负责 TOML/JSON 读写与配置校验，使用 Tomlyn 和 Newtonsoft.Json。
- **通信**：界面与 C# 后端通过 WebView2 的 `postMessage` 消息通道通信。
- **运行时**：发布版不依赖 Node.js；Node.js 仅用于前端构建。

## 从源码构建

构建环境需要 Node.js（`^20.19.0` 或 `>=22.12.0`）和 .NET SDK 9。测试与发布命令如下：

```powershell
npm install
npm test
npm run build
npm run package:win
```

- `npm test`：运行 C# 后端测试
- `npm run build`：TypeScript 类型检查并构建前端界面
- `npm run package:win`：构建并重新生成 `release\CodexModelManager`
- `npm start`：构建前端后直接从源码启动桌面应用

## 项目结构

```text
src/                       TypeScript/React 界面
src/core/                  共享类型与推理强度排序
desktop/                   WinForms/WebView2 桌面外壳与 C# 后端
desktop/Backend/           TOML、JSON 与模型配置读写
tests/ConfigStoreTests/    C# 后端测试
scripts/package.mjs        发布脚本
build/icon.ico             应用图标
docs/                      README 截图
```

## 许可证

本项目采用 MIT License 开源，详见 [LICENSE](LICENSE)。
