/**
 * Paper page-turn sound, synthesised with Web Audio (no audio file to download or license):
 * a soft lift of the page, then the swish as it falls, through a rising band-pass.
 */
let ctx: AudioContext | null = null
let buffer: AudioBuffer | null = null

const KEY = 'ath.reader.sound'

export const pageSoundOn = () => { try { return localStorage.getItem(KEY) !== 'off' } catch { return true } }

function build(c: AudioContext) {
  const dur = 0.34
  const b = c.createBuffer(1, Math.floor(c.sampleRate * dur), c.sampleRate)
  const d = b.getChannelData(0)
  let brown = 0
  for (let i = 0; i < d.length; i++) {
    const s = i / c.sampleRate
    const lift = Math.exp(-(((s - 0.05) / 0.03) ** 2)) * 0.3
    const swish = Math.exp(-(((s - 0.16) / 0.055) ** 2))
    const tail = s > 0.16 ? Math.exp(-(s - 0.16) / 0.06) * 0.25 : 0
    const white = Math.random() * 2 - 1
    brown = (brown + 0.04 * white) / 1.04
    d[i] = (white * 0.7 + brown * 3) * (lift + swish + tail)
  }
  return b
}

export function playPageTurn(volume = 0.45) {
  if (!pageSoundOn()) return
  try {
    ctx ??= new AudioContext()
    if (ctx.state === 'suspended') void ctx.resume()
    buffer ??= build(ctx)
    const now = ctx.currentTime
    const src = ctx.createBufferSource()
    src.buffer = buffer
    src.playbackRate.value = 0.92 + Math.random() * 0.16
    const hp = ctx.createBiquadFilter()
    hp.type = 'highpass'; hp.frequency.value = 350
    const bp = ctx.createBiquadFilter()
    bp.type = 'bandpass'; bp.Q.value = 0.7
    bp.frequency.setValueAtTime(1400, now)
    bp.frequency.exponentialRampToValueAtTime(5200, now + 0.3)
    const gain = ctx.createGain()
    gain.gain.value = volume
    src.connect(hp).connect(bp).connect(gain).connect(ctx.destination)
    src.start(now)
  } catch { /* audio not available */ }
}
