// Generates crisp multi-resolution ICO assets (app.ico, tray-light.ico, tray-dark.ico)
// for HA Ctrl 2.0 using pure Node.js (zero native image dependencies).
import { deflateSync } from 'node:zlib'
import { mkdirSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const outDir = join(root, 'src', 'HaCtrl', 'Assets')
mkdirSync(outDir, { recursive: true })

const CRC_TABLE = (() => {
  const table = new Uint32Array(256)
  for (let n = 0; n < 256; n++) {
    let c = n
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1
    table[n] = c >>> 0
  }
  return table
})()

function crc32(buffer) {
  let crc = 0xffffffff
  for (const byte of buffer) crc = CRC_TABLE[(crc ^ byte) & 0xff] ^ (crc >>> 8)
  return (crc ^ 0xffffffff) >>> 0
}

function pngChunk(type, data) {
  const length = Buffer.alloc(4)
  length.writeUInt32BE(data.length, 0)
  const typeBuffer = Buffer.from(type, 'ascii')
  const crc = Buffer.alloc(4)
  crc.writeUInt32BE(crc32(Buffer.concat([typeBuffer, data])), 0)
  return Buffer.concat([length, typeBuffer, data, crc])
}

function encodePng(width, height, rgba) {
  const header = Buffer.alloc(13)
  header.writeUInt32BE(width, 0)
  header.writeUInt32BE(height, 4)
  header[8] = 8
  header[9] = 6
  const stride = width * 4
  const raw = Buffer.alloc((stride + 1) * height)
  for (let y = 0; y < height; y++) {
    raw[y * (stride + 1)] = 0
    rgba.copy(raw, y * (stride + 1) + 1, y * stride, y * stride + stride)
  }
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    pngChunk('IHDR', header),
    pngChunk('IDAT', deflateSync(raw, { level: 9 })),
    pngChunk('IEND', Buffer.alloc(0))
  ])
}

function encodeDibFrame(size, rgba) {
  const header = Buffer.alloc(40)
  header.writeUInt32LE(40, 0)
  header.writeInt32LE(size, 4)
  header.writeInt32LE(size * 2, 8) // XOR + AND mask height
  header.writeUInt16LE(1, 12)
  header.writeUInt16LE(32, 14)
  header.writeUInt32LE(size * size * 4, 20)

  const pixels = Buffer.alloc(size * size * 4)
  for (let y = 0; y < size; y++) {
    const srcRow = size - 1 - y
    for (let x = 0; x < size; x++) {
      const s = (srcRow * size + x) * 4
      const d = (y * size + x) * 4
      pixels[d] = rgba[s + 2]     // B
      pixels[d + 1] = rgba[s + 1] // G
      pixels[d + 2] = rgba[s]     // R
      pixels[d + 3] = rgba[s + 3] // A
    }
  }

  const andStride = ((size + 31) >> 5) * 4
  const andMask = Buffer.alloc(andStride * size)
  return Buffer.concat([header, pixels, andMask])
}

function encodeIco(frames) {
  const header = Buffer.alloc(6)
  header.writeUInt16LE(0, 0)
  header.writeUInt16LE(1, 2) // type: icon
  header.writeUInt16LE(frames.length, 4)

  const entries = []
  const payloads = []
  let offset = 6 + frames.length * 16

  for (const frame of frames) {
    const payload = frame.size >= 256
      ? encodePng(frame.size, frame.size, frame.rgba)
      : encodeDibFrame(frame.size, frame.rgba)

    const entry = Buffer.alloc(16)
    entry[0] = frame.size >= 256 ? 0 : frame.size
    entry[1] = frame.size >= 256 ? 0 : frame.size
    entry.writeUInt16LE(1, 4)
    entry.writeUInt16LE(32, 6)
    entry.writeUInt32LE(payload.length, 8)
    entry.writeUInt32LE(offset, 12)

    entries.push(entry)
    payloads.push(payload)
    offset += payload.length
  }

  return Buffer.concat([header, ...entries, ...payloads])
}

function inRoundedRect(x, y, left, top, right, bottom, radius) {
  if (x < left || x > right || y < top || y > bottom) return false
  const cx = Math.min(Math.max(x, left + radius), right - radius)
  const cy = Math.min(Math.max(y, top + radius), bottom - radius)
  const dx = x - cx
  const dy = y - cy
  return dx * dx + dy * dy <= radius * radius
}

function inTriangle(px, py, ax, ay, bx, by, cx, cy) {
  const d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by)
  const d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy)
  const d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay)
  const hasNeg = d1 < 0 || d2 < 0 || d3 < 0
  const hasPos = d1 > 0 || d2 > 0 || d3 > 0
  return !(hasNeg && hasPos)
}

function inSegmentCapsule(px, py, ax, ay, bx, by, radius) {
  const vx = bx - ax
  const vy = by - ay
  const lenSq = vx * vx + vy * vy
  if (lenSq === 0) return (px - ax) * (px - ax) + (py - ay) * (py - ay) <= radius * radius
  const t = Math.min(1, Math.max(0, ((px - ax) * vx + (py - ay) * vy) / lenSq))
  const cx = ax + t * vx
  const cy = ay + t * vy
  const dx = px - cx
  const dy = py - cy
  return dx * dx + dy * dy <= radius * radius
}

function inHouseGlyph(x, y) {
  // Smooth macOS SF-Symbols-style house silhouette without a tiny chimney bump:
  // capsule roof slopes give a rounded apex and soft eave tips, filled by the gable + rounded body.
  const leftSlope = inSegmentCapsule(x, y, 0.50, 0.14, 0.10, 0.47, 0.055)
  const rightSlope = inSegmentCapsule(x, y, 0.50, 0.14, 0.90, 0.47, 0.055)
  const gable = inTriangle(x, y, 0.50, 0.14, 0.15, 0.47, 0.85, 0.47)
  const body = inRoundedRect(x, y, 0.18, 0.42, 0.82, 0.90, 0.065)
  if (!leftSlope && !rightSlope && !gable && !body) return false

  // Clean arched doorway cutout
  const doorBase = x >= 0.40 && x <= 0.60 && y >= 0.65 && y <= 0.90
  const dx = x - 0.50
  const dy = y - 0.65
  const doorArch = dx * dx + dy * dy <= 0.10 * 0.10
  return !(doorBase || doorArch)
}

function renderAppIcon(size) {
  const SAMPLES = size <= 64 ? 16 : 8
  const rgba = Buffer.alloc(size * size * 4)
  const pad = 0.04
  const inner = 1 - pad * 2

  for (let py = 0; py < size; py++) {
    for (let px = 0; px < size; px++) {
      let bgCov = 0
      let houseCov = 0
      for (let sy = 0; sy < SAMPLES; sy++) {
        for (let sx = 0; sx < SAMPLES; sx++) {
          const x = (px + (sx + 0.5) / SAMPLES) / size
          const y = (py + (sy + 0.5) / SAMPLES) / size
          if (!inRoundedRect(x, y, pad, pad, 1 - pad, 1 - pad, 0.23 * inner)) continue
          bgCov++
          const ux = (x - pad) / inner
          const uy = (y - pad) / inner
          const hx = (ux - 0.15) / 0.70
          const hy = (uy - 0.14) / 0.70
          if (hx >= 0 && hx <= 1 && hy >= 0 && hy <= 1 && inHouseGlyph(hx, hy)) houseCov++
        }
      }
      const total = SAMPLES * SAMPLES
      const alpha = bgCov / total
      if (alpha === 0) continue

      const gy = py / size
      const gx = px / size
      let r = Math.round(52 - 36 * gy + 8 * gx)
      let g = Math.round(162 - 68 * gy)
      let b = 255

      const h = houseCov / total
      if (h > 0) {
        r = Math.round(r * (1 - h) + 255 * h)
        g = Math.round(g * (1 - h) + 255 * h)
        b = Math.round(b * (1 - h) + 255 * h)
      }

      const idx = (py * size + px) * 4
      rgba[idx] = Math.min(255, Math.max(0, r))
      rgba[idx + 1] = Math.min(255, Math.max(0, g))
      rgba[idx + 2] = Math.min(255, Math.max(0, b))
      rgba[idx + 3] = Math.round(alpha * 255)
    }
  }
  return rgba
}

function renderTrayIcon(size, color) {
  const SAMPLES = size <= 64 ? 16 : 8
  const rgba = Buffer.alloc(size * size * 4)
  const pad = 0.04
  const inner = 1 - pad * 2

  for (let py = 0; py < size; py++) {
    for (let px = 0; px < size; px++) {
      let cov = 0
      for (let sy = 0; sy < SAMPLES; sy++) {
        for (let sx = 0; sx < SAMPLES; sx++) {
          const x = (px + (sx + 0.5) / SAMPLES) / size
          const y = (py + (sy + 0.5) / SAMPLES) / size
          const ux = (x - pad) / inner
          const uy = (y - pad) / inner
          if (ux >= 0 && ux <= 1 && uy >= 0 && uy <= 1 && inHouseGlyph(ux, uy)) cov++
        }
      }
      const alpha = cov / (SAMPLES * SAMPLES)
      if (alpha === 0) continue
      const idx = (py * size + px) * 4
      rgba[idx] = color[0]
      rgba[idx + 1] = color[1]
      rgba[idx + 2] = color[2]
      rgba[idx + 3] = Math.round(alpha * 255)
    }
  }
  return rgba
}

writeFileSync(
  join(outDir, 'app.ico'),
  encodeIco([16, 20, 24, 32, 40, 48, 64, 256].map((size) => ({ size, rgba: renderAppIcon(size) })))
)
writeFileSync(
  join(outDir, 'tray-light.ico'),
  encodeIco([16, 20, 24, 32, 40, 48, 64].map((size) => ({ size, rgba: renderTrayIcon(size, [255, 255, 255]) })))
)
writeFileSync(
  join(outDir, 'tray-dark.ico'),
  encodeIco([16, 20, 24, 32, 40, 48, 64].map((size) => ({ size, rgba: renderTrayIcon(size, [28, 28, 30]) })))
)

console.log('Generated app.ico, tray-light.ico, tray-dark.ico')
