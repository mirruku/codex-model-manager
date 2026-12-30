import manropeOfl from '../third-party/manrope/OFL.txt?raw'
import webview2License from '../third-party/webview2/LICENSE.txt?raw'
import webview2Notice from '../third-party/webview2/NOTICE.txt?raw'
import typescriptLicense from '../third-party/typescript/LICENSE.txt?raw'

export interface ThirdPartyComponent {
  name: string
  version: string
  license: string
  copyright: string
  usage: string
  runtime: boolean
}

export interface ThirdPartyLicense {
  id: string
  title: string
  text: string
}

export const PROJECT_URL = 'https://github.com/mirruku/codex-model-manager'

export const THIRD_PARTY_COMPONENTS: ThirdPartyComponent[] = [
  {
    name: 'React',
    version: '19.3.1',
    license: 'MIT',
    copyright: 'Copyright (c) Meta Platforms, Inc. and affiliates.',
    usage: '前端界面',
    runtime: true,
  },
  {
    name: 'React DOM',
    version: '19.3.1',
    license: 'MIT',
    copyright: 'Copyright (c) Meta Platforms, Inc. and affiliates.',
    usage: '前端界面',
    runtime: true,
  },
  {
    name: 'scheduler',
    version: '0.28.0',
    license: 'MIT',
    copyright: 'Copyright (c) Meta Platforms, Inc. and affiliates.',
    usage: 'React DOM 的传递依赖',
    runtime: true,
  },
  {
    name: 'Manrope（@fontsource/manrope）',
    version: '5.3.2',
    license: 'OFL-1.1',
    copyright: 'Copyright 2019 The Manrope Project Authors',
    usage: '界面字体',
    runtime: true,
  },
  {
    name: 'Newtonsoft.Json',
    version: '13.0.4',
    license: 'MIT',
    copyright: 'Copyright (c) 2007 James Newton-King',
    usage: 'C# 后端 JSON 读写',
    runtime: true,
  },
  {
    name: 'Tomlyn',
    version: '0.19.0',
    license: 'BSD-2-Clause',
    copyright: 'Copyright (c) 2019-2026, Alexandre Mutel',
    usage: 'C# 后端 TOML 解析与校验',
    runtime: true,
  },
  {
    name: 'Microsoft.Web.WebView2',
    version: '1.0.4402.50',
    license: 'BSD-3-Clause',
    copyright: 'Copyright (C) Microsoft Corporation. All rights reserved.',
    usage: '桌面外壳',
    runtime: true,
  },
  {
    name: 'Lucide Icons',
    version: '—',
    license: 'ISC',
    copyright: 'Copyright (c) 2026 Lucide Icons and Contributors',
    usage: '界面图标（SettingsIcon 参考 Lucide）',
    runtime: true,
  },
  {
    name: 'Vite',
    version: '8.4.3',
    license: 'MIT',
    copyright: 'Copyright (c) 2019-present, VoidZero Inc. and Vite contributors',
    usage: '前端构建',
    runtime: false,
  },
  {
    name: '@vitejs/plugin-react',
    version: '6.3.1',
    license: 'MIT',
    copyright: 'Copyright (c) 2019-present, Yuxi (Evan) You and Vite contributors',
    usage: '前端构建',
    runtime: false,
  },
  {
    name: 'TypeScript',
    version: '7.0.2',
    license: 'Apache-2.0',
    copyright: 'Copyright (c) Microsoft Corporation.',
    usage: '类型检查与构建',
    runtime: false,
  },
  {
    name: '@types/react、@types/react-dom、@types/node',
    version: '19.3.4、19.3.0、22.20.5',
    license: 'MIT',
    copyright: 'Copyright (c) Microsoft Corporation.',
    usage: 'TypeScript 类型声明',
    runtime: false,
  },
  {
    name: 'Microsoft.NETFramework.ReferenceAssemblies',
    version: '1.0.3',
    license: 'MIT',
    copyright: 'Copyright (c) Microsoft Corporation.',
    usage: '构建 .NET Framework 4.8 目标',
    runtime: false,
  },
]

export const THIRD_PARTY_LICENSES: ThirdPartyLicense[] = [
  {
    id: 'MIT',
    title: 'MIT License',
    text: `MIT License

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
SOFTWARE.`,
  },
  {
    id: 'BSD-2-Clause',
    title: 'BSD 2-Clause License',
    text: `Copyright (c) 2019-2026, Alexandre Mutel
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
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.`,
  },
  {
    id: 'BSD-3-Clause',
    title: 'BSD 3-Clause License（Microsoft.Web.WebView2）',
    text: webview2License,
  },
  {
    id: 'OFL-1.1',
    title: 'SIL Open Font License 1.1（Manrope）',
    text: manropeOfl,
  },
  {
    id: 'ISC',
    title: 'ISC License（Lucide Icons）',
    text: `ISC License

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
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.`,
  },
  {
    id: 'Apache-2.0',
    title: 'Apache License 2.0（TypeScript）',
    text: typescriptLicense,
  },
  {
    id: 'WebView2-NOTICE',
    title: 'Microsoft.Web.WebView2 NOTICE',
    text: webview2Notice,
  },
]