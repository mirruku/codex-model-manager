import { spawnSync } from 'node:child_process'
import { rmSync } from 'node:fs'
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
  ],
  { stdio: 'inherit' },
)

if (result.error) {
  console.error(result.error.message)
  process.exit(1)
}
process.exit(result.status ?? 0)
