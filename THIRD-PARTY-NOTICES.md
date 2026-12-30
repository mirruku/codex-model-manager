# 第三方开源许可声明

本应用（Codex 模型管理）在以下开源项目的基础上构建。感谢各项目的作者与贡献者。

本应用自身的代码采用 MIT License，详见根目录的 [LICENSE](LICENSE)。以下第三方组件仍适用各自的许可证，其版权归原作者所有。

## 随应用分发的组件

| 项目 | 版本 | 许可证 | 用途 |
| --- | --- | --- | --- |
| React | 19.3.1 | MIT | 前端界面 |
| React DOM | 19.3.1 | MIT | 前端界面 |
| scheduler | 0.28.0 | MIT | React DOM 的传递依赖 |
| Manrope（@fontsource/manrope） | 5.3.2 | SIL OFL 1.1 | 界面字体 |
| Newtonsoft.Json | 13.0.4 | MIT | C# 后端 JSON 读写 |
| Tomlyn | 0.19.0 | BSD-2-Clause | C# 后端 TOML 解析与校验 |
| Microsoft.Web.WebView2 | 1.0.4402.50 | BSD-3-Clause | 桌面外壳 |
| Lucide Icons | — | ISC | 界面图标（SettingsIcon 参考 Lucide） |

版权声明：

- React / React DOM / scheduler：Copyright (c) Meta Platforms, Inc. and affiliates.
- Manrope：Copyright 2019 The Manrope Project Authors
- Newtonsoft.Json：Copyright (c) 2007 James Newton-King
- Tomlyn：Copyright (c) 2019-2026, Alexandre Mutel
- Microsoft.Web.WebView2：Copyright (C) Microsoft Corporation. All rights reserved.
- Lucide Icons：Copyright (c) 2026 Lucide Icons and Contributors

## 开发与构建工具

| 项目 | 版本 | 许可证 | 用途 |
| --- | --- | --- | --- |
| Vite | 8.4.3 | MIT | 前端构建 |
| @vitejs/plugin-react | 6.3.1 | MIT | 前端构建 |
| TypeScript | 7.0.2 | Apache-2.0 | 类型检查与构建 |
| @types/react / @types/react-dom / @types/node | 19.3.4 / 19.3.0 / 22.20.5 | MIT | TypeScript 类型声明 |
| Microsoft.NETFramework.ReferenceAssemblies | 1.0.3 | MIT | 构建 .NET Framework 4.8 目标 |

构建工具链的传递依赖及其许可证见 `package-lock.json` 与各包的 `LICENSE` 文件。这些工具不会进入最终发布包。

## 许可证全文

### MIT License

适用项目：React、React DOM、scheduler、Newtonsoft.Json、Vite、@vitejs/plugin-react、@types/*、Microsoft.NETFramework.ReferenceAssemblies。

```text
MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### BSD 2-Clause License

适用项目：Tomlyn。

```text
Copyright (c) 2019-2026, Alexandre Mutel
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### BSD 3-Clause License（Microsoft.Web.WebView2）

完整文本见 [third-party/webview2/LICENSE.txt](third-party/webview2/LICENSE.txt)，第三方声明见 [third-party/webview2/NOTICE.txt](third-party/webview2/NOTICE.txt)。

### SIL Open Font License 1.1（Manrope）

完整文本见 [third-party/manrope/OFL.txt](third-party/manrope/OFL.txt)。

### ISC License（Lucide Icons）

```text
ISC License

Copyright (c) 2026 Lucide Icons and Contributors

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

### Apache License 2.0（TypeScript）

完整文本见 [third-party/typescript/LICENSE.txt](third-party/typescript/LICENSE.txt)。