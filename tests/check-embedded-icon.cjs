// From Daybranch: node tests/check-embedded-icon.cjs [path/to/Tick.exe]
'use strict'
const fs = require('node:fs')

function resources(exe) {
  const pe = exe.readUInt32LE(0x3c)
  if (exe.readUInt16LE(0) !== 0x5a4d || exe.readUInt32LE(pe) !== 0x4550) throw Error('不是 Windows PE 文件')
  const count = exe.readUInt16LE(pe + 6)
  const table = pe + 24 + exe.readUInt16LE(pe + 20)
  for (let i = 0; i < count; i++) {
    const p = table + 40 * i
    if (exe.toString('ascii', p, p + 8).replace(/\0+$/, '') !== '.rsrc') continue
    const size = exe.readUInt32LE(p + 16), start = exe.readUInt32LE(p + 20)
    if (start + size > exe.length) throw Error('程序资源段不完整')
    return exe.subarray(start, start + size)
  }
  throw Error('找不到程序资源段 .rsrc')
}

try {
  const data = resources(fs.readFileSync(process.argv[2] || 'build/native/Tick.exe'))
  const ico = fs.readFileSync('src/icon.ico')
  const count = ico.readUInt16LE(4)
  if (ico.readUInt32LE(0) !== 0x10000 || !count) throw Error('无效的 src/icon.ico')
  for (let i = 0; i < count; i++) {
    const p = 6 + i * 16
    const size = ico.readUInt32LE(p + 8), start = ico.readUInt32LE(p + 12)
    const valid = size > 0 && start >= 6 + 16 * count && start + size <= ico.length
    const match = valid && data.includes(ico.subarray(start, start + size))
    console.log(match ? 'PASS' : 'FAIL', (ico[p] || 256) + '×' + (ico[p + 1] || 256))
    if (!match) process.exitCode = 1
  }
} catch (error) {
  console.error('FAIL', error.message)
  process.exitCode = 1
}
