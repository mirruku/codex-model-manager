import { spawnSync } from 'node:child_process'
import { copyFileSync, cpSync, rmSync } from 'node:fs'
import path from 'node:path'

const output = path.resolve('release/CodexModelManager')
rmSync(output, { recursive: true, force: true })

const result = spawnSync(
  'dotnet',
  [
    'publish',
    'desktop/CodexModelManager.csproj',
    '-c',
    'Release',
    '-o',
    output,
    '--nologo',
    '-p:EnableSourceControlManagerQueries=false',
  ],
  { stdio: 'inherit' },
)

if (result.error) {
  console.error(result.error.message)
  process.exit(1)
}
if (result.status === 0) {
  copyFileSync(path.resolve('THIRD-PARTY-NOTICES.md'), path.join(output, 'THIRD-PARTY-NOTICES.md'))
  cpSync(path.resolve('third-party'), path.join(output, 'third-party'), { recursive: true })
}
process.exit(result.status ?? 0)
